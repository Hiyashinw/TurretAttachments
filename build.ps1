# Requires the .NET SDK and the .NET Framework 4.8 targeting pack.
# All build products go under this project. No install step or game launch.
[CmdletBinding()]
param(
    [string]$KspRoot = 'D:\SteamLibrary\steamapps\common\Kerbal Space Program',
    [switch]$StaticChecks,
    [switch]$Package,
    [string]$Cecil = 'E:\KSP-ModTools\ILSpy\Mono.Cecil.dll',
    [string]$MuDirectory
)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath($PSScriptRoot)
$ksp = (Resolve-Path -LiteralPath $KspRoot).Path.TrimEnd('\')
if ($root.Equals($ksp, [StringComparison]::OrdinalIgnoreCase) -or
    $root.StartsWith("$ksp\", [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Build from outside the game directory.'
}
$project = Join-Path $root 'src\TurretAttachments.csproj'
if (!(Test-Path -LiteralPath "$ksp\KSP_x64_Data\Managed\Assembly-CSharp.dll")) { throw 'Missing KSP managed assemblies.' }
dotnet build $project -c Release "-p:KspRoot=$ksp" -p:NuGetAudit=false --nologo
if ($LASTEXITCODE) { throw 'Compilation failed.' }
if ($StaticChecks) {
    & "$root\tests\Verify-Static.ps1" -KspRoot $ksp -Cecil $Cecil
    $arguments = @('-B', "$root\tests\inventory.py", $ksp, '--output', "$root\artifacts\inventory.json")
    if ($MuDirectory) { $arguments += @('--mu', $MuDirectory) }
    python @arguments
    if ($LASTEXITCODE) { throw 'Static inventory failed.' }
}
$binary = "$root\src\bin\Release\net48\TurretAttachments.dll"
$target = "$root\GameData\TurretAttachments\Plugins"
New-Item -ItemType Directory -Path $target -Force | Out-Null
Copy-Item -LiteralPath $binary -Destination $target -Force
Copy-Item -LiteralPath "$root\LICENSE" -Destination "$root\GameData\TurretAttachments\LICENSE" -Force
$locTarget = "$root\GameData\TurretAttachments\Localization"
New-Item -ItemType Directory -Path $locTarget -Force | Out-Null
$locFiles = @('en-us.cfg','zh-cn.cfg')
foreach ($lf in $locFiles) {
    Copy-Item -LiteralPath "$root\Localization\$lf" -Destination "$locTarget\$lf" -Force
    if ((Get-FileHash -LiteralPath "$root\Localization\$lf").Hash -ne (Get-FileHash -LiteralPath "$locTarget\$lf").Hash) { throw "Localization staging mismatch - $lf" }
}
$built = (Get-FileHash -LiteralPath $binary).Hash
if ($built -ne (Get-FileHash -LiteralPath "$target\TurretAttachments.dll").Hash) { throw 'Staging mismatch.' }
if ((Get-FileHash -LiteralPath "$root\LICENSE").Hash -ne (Get-FileHash -LiteralPath "$root\GameData\TurretAttachments\LICENSE").Hash) { throw 'License staging mismatch.' }
Write-Output "Staged project copy - SHA256 $built"
if (!$Package) { return }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Path $dist -Force | Out-Null
$base = 'TurretAttachments-' + ([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup.Version
function Write-CheckedArchive([string]$file, [string[]]$paths) {
    if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file -Force }
    $zip = [System.IO.Compression.ZipFile]::Open($file,[System.IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($path in $paths) {
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $zip, (Join-Path $root $path), $path.Replace('\','/'), [System.IO.Compression.CompressionLevel]::Optimal
            ) | Out-Null
        }
    } finally { $zip.Dispose() }
    $zip = [System.IO.Compression.ZipFile]::OpenRead($file)
    try {
        if ($zip.Entries.Count -ne $paths.Length) { throw 'Unexpected archive file count.' }
        foreach ($path in $paths) {
            $entry = $zip.GetEntry($path.Replace('\','/'))
            if (!$entry) { throw "Missing $path" }
            $stream = $entry.Open()
            try {
                $a = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash
                $b = (Get-FileHash -LiteralPath (Join-Path $root $path) -Algorithm SHA256).Hash
                if ($a -ne $b) { throw "Failed archive verification - $path" }
            } finally { $stream.Dispose() }
        }
    } finally { $zip.Dispose() }
    Write-Output "Verified $file ($($paths.Count) files)"
}
$source = @('LICENSE','README.md','README.zh-CN.md','docs/showcase.jpg','build.ps1','Localization/en-us.cfg','Localization/zh-cn.cfg','src/TurretAttachments.csproj','tests/Verify-Static.ps1','tests/inventory.py')
$source += 'tests/verify_tracking.py'
$source += @(Get-ChildItem -LiteralPath "$root\src" -Filter '*.cs' -File | Sort-Object Name | ForEach-Object { 'src/' + $_.Name })
if ($StaticChecks -or ((Test-Path -LiteralPath "$root\artifacts\static.json") -and (Test-Path -LiteralPath "$root\artifacts\inventory.json"))) {
    $source += @('artifacts/static.json','artifacts/inventory.json')
}
Write-CheckedArchive "$dist\$base-KSP1.12.5.zip" @(
    'GameData/TurretAttachments/Plugins/TurretAttachments.dll',
    'GameData/TurretAttachments/Localization/en-us.cfg',
    'GameData/TurretAttachments/Localization/zh-cn.cfg',
    'GameData/TurretAttachments/LICENSE',
    'README.md',
    'README.zh-CN.md',
    'docs/showcase.jpg'
)
Write-CheckedArchive "$dist\$base-source.zip" $source
Get-FileHash -LiteralPath "$dist\$base-KSP1.12.5.zip","$dist\$base-source.zip" | ForEach-Object {
    $_.Hash + '  ' + (Split-Path $_.Path -Leaf)
} | Set-Content -LiteralPath "$dist\SHA256SUMS.txt" -Encoding ascii
