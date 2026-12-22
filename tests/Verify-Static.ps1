# Inspect managed metadata and IL. Neither KSP nor the plugin is loaded or executed.
[CmdletBinding()]
param(
    [string]$KspRoot = 'D:\SteamLibrary\steamapps\common\Kerbal Space Program',
    [string]$Cecil = 'E:\KSP-ModTools\ILSpy\Mono.Cecil.dll'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$game = Join-Path $KspRoot 'GameData'
$managed = Join-Path $KspRoot 'KSP_x64_Data\Managed'
$dll = Join-Path $root 'src\bin\Release\net48\TurretAttachments.dll'
Add-Type -Path $Cecil
$checked = [System.Collections.Generic.List[string]]::new()
$readers = [System.Collections.Generic.List[System.IDisposable]]::new()
function Read-StaticModule([string]$file) {
    $mod = [Mono.Cecil.ModuleDefinition]::ReadModule($file)
    $readers.Add($mod)
    return $mod
}
function Assert-Inspection([bool]$ok, [string]$label) {
    if (!$ok) { throw "Static check failed - $label" }
    $checked.Add($label)
}
function Get-MethodIL($mod,[string]$type,[string]$name) {
    $def = $mod.GetType($type)
    if ($null -eq $def) {throw "No type $type"}
    $methods = @($def.Methods | Where-Object Name -EQ $name)
    if (!$methods.Count) {throw "No method $type.$name"}
    return (($methods | ForEach-Object { $_.Body.Instructions | ForEach-Object ToString }) -join [Environment]::NewLine)
}
function Confirm-IL($code, [string[]]$parts, [string]$label) {
    foreach ($item in $parts) { Assert-Inspection ($code.Contains($item)) "$label - $item" }
}
try {
    $plugin = Read-StaticModule $dll
    $ksp = Read-StaticModule "$managed\Assembly-CSharp.dll"
    $bda = Read-StaticModule "$game\BDArmory\Plugins\BDArmory.dll"
    $harmony = Read-StaticModule "$game\000_Harmony\0Harmony.dll"
    $servo = Read-StaticModule "$game\RBO-Servo\Plugins\RBO.Servo.dll"
    $kjr = Read-StaticModule "$game\KerbalJointReinforcement\Plugin\KerbalJointReinforcement.dll"
    $refs = @($plugin.AssemblyReferences | ForEach-Object Name)
    Assert-Inspection ((Get-Content -LiteralPath "$KspRoot\readme.txt" -TotalCount 20) -contains 'Version 1.12.5') 'KSP 1.12.5 reference'
    Assert-Inspection ($plugin.Name -ceq 'TurretAttachments.dll') 'Standalone identity'
    Assert-Inspection ($refs -contains 'Assembly-CSharp') 'KSP linked'
    Assert-Inspection (@($refs | Where-Object { $_ -notmatch '^(mscorlib|Assembly-CSharp|UnityEngine(\..+Module)?)$' }).Count -eq 0) 'No third-party assembly dependencies'
    $all = ($plugin.GetTypes() | ForEach-Object { $_.Methods | Where-Object HasBody | ForEach-Object {
        $_.Body.Instructions | ForEach-Object ToString
    }}) -join [Environment]::NewLine
    foreach ($forbidden in @('System.IO.File','System.IO.Directory','System.Net.','System.Diagnostics.Process',
        '::set_isKinematic(', 'Rigidbody::set_', 'Rigidbody::MovePosition', 'Rigidbody::MoveRotation',
        'Transform::SetParent(', 'Transform::set_parent(', '::set_connectedBody(',
        '::set_breakForce(', '::set_breakTorque(', '::AddComponent<UnityEngine.ConfigurableJoint>',
        '::DestroyJoint(', '::PromoteToPhysicalPart(', '::set_autoStrutMode', 'Cursor::set_visible(',
        '::SetReferenceTransform(', '::SetCameraMode(', '::set_solverIterations(', '::set_solverVelocityIterations(',
        '::UnpatchAll(', 'OnModifyServo', 'OnServoMotorDisengaged', 'PostStartInitJoint', 'rbo.servo')) {
        Assert-Inspection (!$all.Contains($forbidden)) "No mutation or conflicting hook - $forbidden"
    }
    $entry = 'TurretAttachments.TurretAttachmentHost'
    $ta = $plugin.GetType($entry)
    Assert-Inspection ($ta.BaseType.FullName -eq 'PartModule') 'Host is a KSP PartModule'
    Assert-Inspection ($ta.Interfaces.InterfaceType.FullName -contains 'IJointLockState') 'Pivot interface implemented'
    Assert-Inspection (@($plugin.Types | Where-Object { $_.BaseType.FullName -eq 'PartModule' }).Count -eq 1) 'One host type'
    Assert-Inspection (@($plugin.Types | Where-Object { $_.CustomAttributes.AttributeType.Name -contains 'KSPAddon' }).Count -eq 5) 'Menu, editor and flight callbacks declared'
    Assert-Inspection ($ta.Methods.Where({$_.Name -eq 'Configure'}).CustomAttributes.AttributeType.Name -contains 'KSPEvent') 'Part menu entry'
    Confirm-IL (Get-MethodIL $plugin TurretAttachments.Loc Get) @('KSP.Localization.Localizer::TryGetStringByTag','KSP.Localization.Localizer::get_CurrentLanguage') 'Localization lookup with language fallback'
    Confirm-IL (Get-MethodIL $plugin TurretAttachments.Loc Format) @('KSP.Localization.Localizer::Format') 'Localization token formatting'
    $enKeys = @([regex]::Matches((Get-Content -LiteralPath "$root\Localization\en-us.cfg" -Raw -Encoding UTF8), '^\s*(#LOC_TA_[A-Za-z0-9_]+)\s*=', [System.Text.RegularExpressions.RegexOptions]::Multiline) | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
    $zhKeys = @([regex]::Matches((Get-Content -LiteralPath "$root\Localization\zh-cn.cfg" -Raw -Encoding UTF8), '^\s*(#LOC_TA_[A-Za-z0-9_]+)\s*=', [System.Text.RegularExpressions.RegexOptions]::Multiline) | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
    Assert-Inspection ($enKeys.Count -ge 20 -and !(Compare-Object $enKeys $zhKeys)) 'Matching en-us and zh-cn localization keys'
    foreach ($uiFile in @('Mount.cs','MountPanel.cs','TurretAttachmentHost.cs')) {
        Assert-Inspection ((Get-Content -LiteralPath "$root\src\$uiFile" -Raw -Encoding UTF8) -notmatch '[\u4e00-\u9fff]') "No hardcoded Chinese UI strings - $uiFile"
    }
    Assert-Inspection ((Get-MethodIL $ksp Part HasFreePivot).Contains('IJointLockState::IsJointUnlocked')) 'KSP detects pivot'
    Assert-Inspection ((Get-MethodIL $kjr KerbalJointReinforcement.KJRJointUtils IsJointAdjustmentValid).Contains('IJointLockState::IsJointUnlocked')) 'KJR recognizes same pivot'
    Confirm-IL (Get-MethodIL $ksp InternalModel OnUpdate) @('Part::orgPos','Part::orgRot','InternalSpace::WorldToInternal') 'IVA consumes neutral pose'
    Confirm-IL (Get-MethodIL $ksp InternalCamera Update) @('FlightCamera::fetch','InternalSpace::InternalToWorld') 'Stock eye path'
    Confirm-IL (Get-MethodIL $ksp EditorLogic checkAttach) @('AttachRules::srfAttach','AttachRules::allowSrfAttach','AttachNode::srfAttachMeshName') 'Editor accepts hit metadata'
    Confirm-IL (Get-MethodIL $ksp ShipConstruct SaveShip) @('Part::srfAttachNode','PartModule::Save') 'Craft persistence'
    Confirm-IL (Get-MethodIL $plugin TurretAttachments.TurretSetup Awake) @('Turret::HasAxes','Turret::Robotic','Part::AddModule','Surface::AllowParent') 'Prefab enrollment'
    Confirm-IL (Get-MethodIL $plugin TurretAttachments.Turret Excluded) @('MissileTurret','MissileLauncher','Turret::Robotic','CModuleStrut') 'Reserved endpoints'
    Confirm-IL (Get-MethodIL $plugin TurretAttachments.Surface Update) @('Surface::OverTurret','Surface::Restore','Surface::Node') 'Selected stack payload only'
    Confirm-IL (Get-MethodIL $plugin TurretAttachments.Surface OverTurret) @('EditorLogicBase::srfAttachCursorOffset','TurretAttachmentHost','NoAttach','ShipConstruct::Contains') 'Placement scope'
    Confirm-IL (Get-MethodIL $plugin TurretAttachments.Turret Detect) @('srfAttachMeshName','Turret::Classify','GetComponentsInChildren<UnityEngine.MeshFilter>') 'Placement detection'
    Confirm-IL (Get-MethodIL $plugin TurretAttachments.Mount EditorSync) @('::attPos0','::attRotation0','::set_localRotation','::set_localPosition') 'Editor offset preservation'
    Confirm-IL (Get-MethodIL $plugin $entry OnCopy) @('MountRecord::Copy') 'Symmetry clone'
    Confirm-IL (Get-MethodIL $plugin $entry OnLoad) @('TA_MOUNT','MountRecord::Read') 'Read mount records'
    Confirm-IL (Get-MethodIL $plugin $entry OnSave) @('MountRecord::Identify','MountRecord::Write') 'Write mount records'
    foreach ($field in @('persistent','flight','craft','slot','mode','detected','axis','offset','rotation')) {
        $quoted = '"' + $field + '"'
        Assert-Inspection ((Get-MethodIL $plugin TurretAttachments.MountRecord Read).Contains($quoted) -and
            (Get-MethodIL $plugin TurretAttachments.MountRecord Write).Contains($quoted)) "Schema round trip fields - $field"
    }
    Confirm-IL (Get-MethodIL $plugin $entry Tick) @('Vessel::loaded','Vessel::packed','Part::packed','Part::parent','Mount::Advance') 'Packed and detached guards'
    Confirm-IL (Get-MethodIL $plugin TurretAttachments.Mount Advance) @('Boundary::Ready','Boundary::Apply','Frame::Step','::physicalSignificance','::orgRot','::orgPos','::MoveDescendants') 'Follow under physics'
    $tick = Get-MethodIL $plugin TurretAttachments.Mount Advance
    Confirm-IL $tick @('Mount::tracking','Frame::JumpedFrom','Mount::lastAxis') 'Continuous tracking separate from reacquisition'
    Confirm-IL (Get-MethodIL $plugin $entry Tick) @('Mount::Suspend') 'Suspend tracking before unpack'
    Confirm-IL (Get-MethodIL $plugin TurretAttachments.Bearing Apply) @('Frame::JointRate','::set_targetAngularVelocity') 'Joint follows axis velocity'
    Confirm-IL (Get-MethodIL $plugin TurretAttachments.Frame JointRate) @('Quaternion::Inverse','Mathf::Atan2','Mathf::Abs') 'Shortest arc in drive coordinates'
    Confirm-IL (Get-MethodIL $plugin TurretAttachments.Bearing Restore) @('Bearing::originalRate','::set_targetAngularVelocity') 'Restore previous joint velocity target'
    Assert-Inspection ($tick.IndexOf('Mount::driving') -ge 0 -and $tick.IndexOf('Mount::driving') -lt $tick.IndexOf('Boundary::Ready') -and
        $tick.LastIndexOf('Mount::driving') -gt $tick.IndexOf('Boundary::Apply')) 'Reset active drive before validating and set only after applying'
    Confirm-IL (Get-MethodIL $plugin TurretAttachments.Mount get_IsMoving) @('Mount::driving','Mount::get_Axis') 'Camera requires a live mount'
    Confirm-IL (Get-MethodIL $plugin TurretAttachments.Mount MoveDescendants) @('Part::parent','Part::vessel','Part::orgPos','Part::orgRot','Mount::MoveDescendants') 'Subtree recursion'
    Confirm-IL (Get-MethodIL $plugin TurretAttachments.Boundary Collect) @('PartJoint::joints','::get_connectedBody','::physicalSignificance','Turret::Robotic','::get_configuredInWorldSpace','::Collect') 'First physical boundary'
    $setters = @()
    foreach ($key in 'Apply','Restore') {
        $il = Get-MethodIL $plugin TurretAttachments.Bearing $key
        $props = @([regex]::Matches($il, 'Joint::set_([a-zA-Z]+)\(') | ForEach-Object {$_.Groups[1].Value} | Sort-Object -Unique)
        if ($key -eq 'Apply') { $setters = $props }
        else { Assert-Inspection ($props.Count -ge 11 -and !(Compare-Object $props $setters)) 'Every modified joint property has a restore path' }
    }
    Confirm-IL (Get-MethodIL $plugin TurretAttachments.TurretView Resolve) @('::get_IVACameraActiveKerbal','Kerbal::InPart','::GetReferenceTransformPart','::partTarget','::get_Ready') 'Camera focus selection'
    Confirm-IL (Get-MethodIL $plugin TurretAttachments.TurretView AfterCamera) @('::get_ReferenceTransform','::GetPivot','::SetPositionAndRotation','::Clear') 'No incremental seat angle'
    Confirm-IL (Get-MethodIL $plugin TurretAttachments.TurretView RestorePivot) @('::get_parent','::set_localPosition','::set_localRotation') 'Restore camera pivot'
    Confirm-IL (Get-MethodIL $plugin TurretAttachments.AimBridge ManualRay) @('::get_ActiveVessel','TurretView::Active','::ViewportPointToRay','Aim::Sample') 'Manual aim gate'
    Confirm-IL (Get-MethodIL $plugin TurretAttachments.Frame JointBasis) @('Vector3::OrthoNormalize','Vector3::Cross','Quaternion::LookRotation') 'Use Unity joint axes including collinear secondary vectors'
    $aimType = 'TurretAttachments.Aim'
    $sample = Get-MethodIL $plugin $aimType Sample
    Confirm-IL $sample @('::get_Recent','::width','::height','::get_nearClipPlane','::get_position','Ray::.ctor') 'Seed on entry or resize, rebase eye on every ray'
    Assert-Inspection (([regex]::Matches($sample, 'stsfld UnityEngine.Vector3 TurretAttachments.Aim::direction')).Count -eq 1 -and $sample -notmatch 'get_mousePosition|GetAxis|PointToRay') 'No per-weapon mouse integration'
    Confirm-IL (Get-MethodIL $plugin $aimType Project) @('::WorldToScreenPoint','::InverseTransformDirection','::Clamp') 'Forward projection and rear edge'
    Confirm-IL (Get-MethodIL $plugin $aimType AfterCamera) @('TurretView::Active','get_isFocused','CameraMouseLook::get_MouseLocked','::get_FreePointer','::Release','::get_lockState','::set_lockState','::MouseDelta','::Move(','::get_LauncherOverGui') 'Relative input in mounted manual view'
    Confirm-IL (Get-MethodIL $plugin $aimType MouseDelta) @('Input::GetAxisRaw','"Mouse X"','"Mouse Y"') 'Local relative axes'
    $move=$plugin.GetType($aimType).Methods.Where({$_.Name -eq 'Move'})[0].Body.Instructions
    Confirm-IL (Get-MethodIL $plugin $aimType Move) @('::inputFrame','::get_frameCount','::Project','::Clamp','::ScreenPointToRay') 'Once per frame from the displayed reticle'
    $delta=@($move | Where-Object {$_.Operand.Name -eq 'get_sqrMagnitude'})
    $writes=@($move | Where-Object {$_.OpCode.Name -eq 'stsfld' -and $_.Operand.Name -eq 'direction'})
    Assert-Inspection ($delta.Count -eq 1 -and $writes.Count -eq 1 -and $delta[0].Offset -lt $writes[0].Offset) 'Single guarded motion write'
    $branch=$delta[0].Next.Next
    Assert-Inspection ($branch.OpCode.Name -like 'bgt.un*' -and $branch.Next.OpCode.Name -eq 'ret' -and $branch.Previous.Operand -eq 0) 'Zero motion returns without writing direction'
    $release=Get-MethodIL $plugin $aimType Release
    Confirm-IL $release @('::captured','CameraMouseLook::get_MouseLocked','Cursor::get_lockState','::previousLock','Cursor::set_lockState') 'Only restore an owned mouse lock'
    $calls=@($plugin.GetTypes() | ForEach-Object {$_.Methods} | Where-Object {$_.HasBody -and $_.Body.Instructions.Operand.FullName -contains 'System.Void UnityEngine.Cursor::set_lockState(UnityEngine.CursorLockMode)'})
    Assert-Inspection ($calls.Count -eq 2 -and !@($calls | Where-Object {$_.DeclaringType.FullName -ne $aimType -or $_.Name -notin 'Release','AfterCamera'}).Count) 'Only scoped acquire/release write cursor lock state'
    foreach($method in 'Hide','OnApplicationFocus'){Confirm-IL (Get-MethodIL $plugin TurretAttachments.TurretFlight $method) @('Aim::Release') "Release on $method"}
    Confirm-IL (Get-MethodIL $plugin $aimType Clear) @('Aim::Release') 'Release on tracking reset'
    $late=Get-MethodIL $plugin TurretAttachments.TurretFlight LateUpdate
    Assert-Inspection ($late.IndexOf('TurretView::AfterCamera') -ge 0 -and $late.IndexOf('TurretView::AfterCamera') -lt $late.IndexOf('Aim::AfterCamera')) 'Read relative input after the final camera pose'
    Confirm-IL (Get-MethodIL $plugin TurretAttachments.Aim DrawMissingCursor) @('::launcherFrame','::nativeFrame','::Project','::DrawTexture') 'Missile marker fallback'
    Confirm-IL (Get-MethodIL $plugin TurretAttachments.Surface RecoverSurfaceNode) @('Part::attachMode','Part::parent','AttachNode::attachedPart','AttachNode::srfAttachMeshName') 'Surface snapshot recovery'
    Confirm-IL (Get-MethodIL $plugin TurretAttachments.Bearing Attached) @('Part::vessel','Part::parent','Part::attachJoint','::get_connectedBody') 'Detached joints are not driven'
    # KSP 1.12.5 recurses through physical children when a deck part is
    # promoted. The only change is to that one temporary list before teardown.
    $promote = Get-MethodIL $ksp Part PromoteToPhysicalPart
    $collect = 'System.Void Part::FindNonPhysicslessChildren(System.Collections.Generic.List`1<Part>&)'
    Assert-Inspection ([regex]::Matches($promote,[regex]::Escape($collect)).Count -eq 1) 'Unique promotion list call'
    Assert-Inspection ($promote.IndexOf($collect) -lt $promote.IndexOf('PartJoint::DestroyJoint(') -and
        $promote.IndexOf('PartJoint::DestroyJoint(') -lt $promote.IndexOf('PartJoint::Create(')) 'Collect before rewire'
    Assert-Inspection ((Get-MethodIL $ksp Part FindNonPhysicslessChildren).Contains($collect)) 'Recursive physical child collection'
    $guardType = 'TurretAttachments.PromotionGuard'
    Confirm-IL (Get-MethodIL $plugin TurretAttachments.TurretSetup Awake) @('PromotionGuard::Install','AimBridge::Install') 'Both independent hooks'
    Confirm-IL (Get-MethodIL $plugin $guardType Install) @('ksp.turretattachments.promotion','"PromoteToPhysicalPart"','"Unpatch"') 'Scoped promotion hook'
    Confirm-IL (Get-MethodIL $plugin $guardType Rewrite) @('"FindNonPhysicslessChildren"','"Collect"','::MakeByRefType') 'Match list by reference'
    Confirm-IL (Get-MethodIL $plugin $guardType Collect) @($collect,'HighLogic::LoadedSceneIsFlight','PromotionGuard::Protected','::RemoveRange') 'Filter temporary rebuild list only'
    Confirm-IL (Get-MethodIL $plugin $guardType Protected) @('Part::vessel','Part::parent','Part::physicalSignificance','Part::FindModuleImplementing<TurretAttachments.TurretAttachmentHost>','Turret::Robotic','Turret::Excluded','PartJoint::get_Child','::get_connectedBody','Part::rb') 'Preserve only live mounted branches'
    $guardIL = ($plugin.GetType($guardType).Methods | ForEach-Object { $_.Body.Instructions | ForEach-Object ToString }) -join " "
    Assert-Inspection ($guardIL -notmatch 'Part::children|PartJoint::Create\(|stfld |KspPerformance\.|BDArmory\.') 'No part tree writes, extra joints or external plugin calls from promotion guard'
    Confirm-IL (Get-MethodIL $plugin TurretAttachments.MountPanel Close) @('RemoveControlLock','::Hide','::Highlight') 'Close releases UI state'
    Confirm-IL (Get-MethodIL $plugin TurretAttachments.TurretFlight OnDisable) @('::onHideUI','::onShowUI','::onVesselWasModified','TurretView::Reset') 'Event and camera teardown'
    foreach ($method in 'RegisterGUIRect','UpdateGUIRect','SetGUIRectVisible') {
        Assert-Inspection ($bda.GetType('BDArmory.Utils.GUIUtils').Methods.Name -ccontains $method) "BDA mouse exclusion - $method"
    }
    $turret = $bda.GetType('BDArmory.WeaponMounts.ModuleTurret')
    foreach ($field in 'yawTransform','pitchTransform') {
        Assert-Inspection (@($turret.Fields | Where-Object {$_.Name -ceq $field -and $_.FieldType.FullName -eq 'UnityEngine.Transform'}).Count -eq 1) "BDA $field"
        Assert-Inspection ($turret.Fields.Name -contains ($field+'Name')) "BDA fallback $field"
    }
    $rays = 'UnityEngine.Ray UnityEngine.Camera::ViewportPointToRay(UnityEngine.Vector3)'
    $mouse = 'UnityEngine.Vector3 UnityEngine.Input::get_mousePosition()'
    foreach ($site in 'BDArmory.Weapons.ModuleWeapon/Aim','BDArmory.WeaponMounts.MissileTurret/MouseAim','BDArmory.UI.BDArmorySetup/OnGUI') {
        $name,$method = $site.Split('/')
        $type = $bda.GetType($name)
        $matchesSite = @($type.Methods | Where-Object { $_.Name -ceq $method -and $_.HasThis -and $_.Parameters.Count -eq 0 })
        Assert-Inspection ($matchesSite.Count -eq 1 -and $all.Contains($name)) "Reflection entry $site"
        $call = if ($method -eq 'OnGUI') { $mouse } else { $rays }
        $matched = @($matchesSite[0].Body.Instructions | Where-Object { $_.OpCode.Name -in @('call','callvirt') -and $_.Operand.FullName -ceq $call })
        Assert-Inspection ($matched.Count -eq 1) "Unique replacement site $site"
        if ($method -ne 'OnGUI') {
            $base = $type
            while ($base -and $base.BaseType.FullName -ne 'PartModule') { $base = $bda.GetType($base.BaseType.FullName) }
            Assert-Inspection ($null -ne $base) "ldarg.0 assignable to PartModule - $site"
            $path = Get-MethodIL $bda $name $method
            Assert-Inspection ($path.Contains($mouse) -and $path.Contains('FlightCamera::mainCamera')) "Mouse and flight camera path $site"
        }
    }
    $bridge = $plugin.GetType('TurretAttachments.AimBridge')
    Assert-Inspection ($bridge.Methods.FullName -contains 'UnityEngine.Ray TurretAttachments.AimBridge::ManualRay(UnityEngine.Camera,UnityEngine.Vector3,PartModule)') 'Ray call stack compatible'
    Assert-Inspection ($bridge.Methods.FullName -contains 'UnityEngine.Vector3 TurretAttachments.AimBridge::CursorPosition()') 'GUI call stack compatible'
    $h = $harmony.GetType('HarmonyLib.Harmony')
    Assert-Inspection ($h.Methods.FullName -contains 'System.Reflection.MethodInfo HarmonyLib.Harmony::Patch(System.Reflection.MethodBase,HarmonyLib.HarmonyMethod,HarmonyLib.HarmonyMethod,HarmonyLib.HarmonyMethod,HarmonyLib.HarmonyMethod)') 'Harmony reflective patch signature'
    Assert-Inspection ($h.Methods.FullName -contains 'System.Void HarmonyLib.Harmony::Unpatch(System.Reflection.MethodBase,System.Reflection.MethodInfo)') 'Harmony per-patch removal'
    Assert-Inspection ($harmony.GetType('HarmonyLib.CodeInstruction').Fields.Name -contains 'opcode' -and $harmony.GetType('HarmonyLib.CodeInstruction').Fields.Name -contains 'operand') 'CodeInstruction fields'
    Confirm-IL (Get-MethodIL $harmony HarmonyLib.Patch GetMethod) @('System.Reflection.MethodInfo','System.Reflection.MethodBase','::Invoke') 'Harmony method factory support'
    Confirm-IL (Get-MethodIL $servo RBO.Servo.Bootstrap Awake) @('OnModifyServo','OnPartUnpack','PostStartInitJoint') 'RBO-Servo targets'
    $src = Get-Content -LiteralPath "$root\src\AimBridge.cs" -Raw
    Assert-Inspection ($src -notmatch 'ModuleCustomTurret|BaseServo|Robotic|RBO\.Servo') 'No servo targets in adapter'
    Assert-Inspection ($all.Contains('ksp.turretattachments.manualview')) 'Separate Harmony owner'
    $report = [ordered]@{ kind='static-metadata-and-il-only'; inGameValidated=$false;
        assembly=$plugin.Assembly.FullName; dllSHA256=(Get-FileHash -LiteralPath $dll).Hash;
        references=$refs; bda=$bda.Assembly.FullName; harmony=$harmony.Assembly.FullName;
        servo=$servo.Assembly.FullName; kjr=$kjr.Assembly.FullName; checks=$checked.Count; passed=$checked }
    New-Item -ItemType Directory -Force -Path "$root\artifacts" | Out-Null
    $report | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath "$root\artifacts\static.json" -Encoding utf8
    Write-Output "Static metadata and IL checks passed: $($checked.Count)"
}
finally { foreach ($reader in $readers) { $reader.Dispose() } }


