# TurretAttachments 0.1.2

**English** | [简体中文](README.zh-CN.md)

For **Kerbal Space Program 1.12.5**. Version 0.1.2 fixes inverted rotation on upside-down mounted attachments at runway launch (when KSP passes collinear primary and secondary axes to a mount joint, axes are now orthogonalized following Unity's rule), switches follow/IVA manual aiming to relative mouse input, adds built-in **English (`en-us`) and Simplified Chinese (`zh-cn`)** localization following KSP's language setting, and preserves v0.1.1 physical mount protection and existing `TA_MOUNT` craft data.

## Usage

1. Exit KSP and back up your craft files and any older plugin version. Copy `GameData/TurretAttachments` from the release zip (including `Plugins/TurretAttachments.dll`, `Localization/en-us.cfg`, `Localization/zh-cn.cfg`, and `LICENSE`) into your game's `GameData` folder.
2. In the VAB/SPH, place a turret first, then attach seats, cockpits, fuel tanks, VLS pods, sub-turrets, or decorations directly onto it. Stack-only parts dragged onto a turret collider temporarily allow surface attachment, preferring an existing attach node or picking an open bottom/low node. Use stock rotate and offset gizmos to fine-tune placement.
3. Attach downstream parts under that mounted child. KSP's parent-child hierarchy decides which parts move together; merely offsetting a hull-attached part visually next to a turret keeps it attached to the hull. Stock `NoAttach` surfaces and purely visual meshes without colliders cannot be picked directly — attach nearby on a selectable surface and offset into place.
4. Right-click the **turret part** and select **Turret Attachments** (**炮塔挂载设置** in Chinese). Each row controls one direct child mount and its subtree. Hover a row to highlight the part. Toggle **Sync symmetry** in the editor, click **Group N** on multi-axis turrets to change axis groups, and right-click outside or press `Esc` to close.
5. Adjust BDA rest angles in the editor to preview follow motion. Modes can also be changed live in flight while keeping the current pose; switching to **Fixed** holds the current pose relative to the turret base. Craft save writes each mount's mode and offset into the turret's `TA_MOUNT` node.

| Mode | Behavior |
| --- | --- |
| **Auto** | Default. Infers the moving axis from the hit collider and transform hierarchy, falling back to nearby meshes on single-collider parts. Complex models can be set manually. |
| **Yaw Only** | Follows horizontal traverse only; unaffected by barrel pitch. |
| **Yaw + Pitch** | Follows the actual pitch hierarchy including parent yaw. Falls back to yaw if no pitch transform exists. |
| **Fixed** | Follows the turret's fixed base. Motion from any parent mechanism above the hull still propagates. |

### Camera & Manual Aiming

- External camera automatically follows when the active control point sits on a moving subtree (via stock **Control From Here** or camera focus). When another cockpit controls the vessel, click **Follow** on a mount row to track that subtree; click **Unpin** to restore auto selection, or **Pause auto-follow** to temporarily return to the stock camera.
- Stock IVA switching, seating, and freelook remain unchanged. Only cockpits with an internal model and crew seat have stock IVA; external command seats do not generate an IVA. The plugin does not steal vessel control.
- Moving the mouse with a manual weapon selected in mounted follow view or IVA enters relative aiming. The OS cursor is temporarily locked to center and the reticle tracks relative mouse deltas regardless of prior desktop cursor position. Camera movement only changes projection while holding world aim direction. Multiple weapons share one direction per frame.
- Hold **Alt** to interact with UI. Right-drag freelook pauses aiming input. **Alt + Middle-Click** recenters the reticle to the cursor. The plugin releases its cursor lock when deselecting the weapon, hiding UI, exiting follow view, switching to map, pausing, or losing window focus. Missile turrets missing BDA's native reticle get a cyan fallback marker. Stock BDA ballistic prediction, auto-aim, and linked aiming remain unchanged.
- Compensation only runs in the active vessel's mounted view and resets after leaving manual aiming, resizing the window, or switching cockpits/vessels. World-direction aiming still exhibits near-range parallax when the vessel translates and does not provide target tracking.

## Dependencies & Compatibility

- **Required:** Kerbal Space Program **1.12.5**.
- **Direct assembly references:** KSP, Unity, and .NET Framework 4.8 only. BDArmory `ModuleTurret` (and subclasses) is discovered via reflection — no hard link to BDArmory, RBO-Servo, ModuleManager, or Harmony. Without matching turrets, manual-aim hooks are not registered.
- **Recommended soft dependency — `0Harmony` (Harmony 2):** Both hook groups install independently. Without `0Harmony`, existing valid joints can still be driven, but deck promotion protection, automatic external camera rotation, and manual aim ray/cursor compensation are disabled, and stock IVA has no anti-feedback guarantee.
  - `[TurretAttachments] Manual camera ray / cursor hooks: 3` confirms all three manual-aim sites are registered.
  - `Physical mount protection enabled` confirms the promotion guard is registered; `Preserved mounted joints during part promotion` logs the first preserved rebuild.
- **Physical mount protection:** `Part.PromoteToPhysicalPart` gathers physical descendants and rebuilds joints. The guard only skips branches with already-live turret mount joints in that temporary rebuild list; the turret itself, sibling parts, and the part tree stay unchanged. Un-drivable mounts suspend follow camera.
- **Joints & mod coexistence:** Preserves stock joints and break force/torque thresholds, moves only the stock `PartJoint` leading to the mount, updates `orgPos`/`orgRot` across the subtree (for save, pack, and IVA), and implements `IJointLockState` so stock auto-strut and KJR respect the active boundary. Avoid bridging moving mounts to the hull with manual struts or forced reinforcement. Heavy loads, long lever arms, or very fast turrets may lag or break.
- **RBO-Servo & excluded parts:** Leaves RBO-Servo springs, solvers, support joints, and Harmony patches untouched. Stock robotics, servos, hinges, `ModuleCustomTurret` using them, struts, launch clamps, and `MissileLauncher` managed directly by `MissileTurret` are excluded as normal driven mounts. RBO-Servo can drive the base below a turret while TurretAttachments handles ordinary attachments above it.
- **Localization:** Uses KSP's native `Localization/en-us.cfg` and `Localization/zh-cn.cfg` (follows game language, falling back to English for other locales, with built-in safe fallbacks if the cfg files are missing).

## Verified Flight Scenarios

### 0.1.2

Isolated stock Kerbin copy of KSP 1.12.5, driving turrets via `ModuleTurret.AimInDirection` with scripted mouse deltas (no real player mouse input):

- Launched T-90A on the runway keeping real surface nodes on inverted H70 pods. Old behavior erred by ~40° at +20° barrel pitch. The new build passed 15/15 checks across 5 yaw, pitch, combined, and return sequences on both H70 pods and the turret radar. Earlier repeated launches showed whole-vehicle bouncing and turret detachment; the final run retained all 15 parts (including the test launcher) with unmodified break thresholds.
- Verified external follow view and IVA on a crewed Mk1 cockpit. With input pinned to the right edge of the screen, 12 × 4 px deltas moved the reticle ~48 px cumulatively in both views. During a ~15° camera turn, 489 external and 495 IVA idle samples held aim direction. Weapon selection, manual aim, and native reticle release were also verified against BDA.

### 0.1.1

Isolated stock Kerbin ocean copy of KSP 1.12.5, controlling two triple 381 mm main turrets on a 118-part ship with four twin 37 mm AA mounts (keeping KSPPerformanceMod decoration optimization, KJR, and RBO-Servo):

- Swept through 40°, −35°, 90°, and 0°. All 16 settle checks passed (old build failed all 16). All 11,764 mount samples stayed attached with ~2.04 mm max position drift.
- Switched the four AA mounts to Fixed, Yaw+Pitch, Yaw Only, and Auto: 12/12 checks passed across two reversals and return, while one mount also kept a 25° independent yaw aim angle. Non-turret sibling parts remained in the rebuild list.
- Scripted test without manual mouse/IVA, non-RSS, with KSPPerformanceMod Hover/Waves/Center disabled. Post-measurement shutdown saw one BDA explosion FX nullref and FAR's exit-save prompt.

## Static Verification & Building

Compiled and checked against local KSP 1.12.5, BDArmory 1.13.1, 0Harmony 2.2.1, RBO-Servo 0.2.0, and KJR 3.7.2 metadata/IL without executing KSP or the plugin:

- `artifacts/static.json` records the DLL hash, direct references, and per-item static checks (including localization tag parity and no hardcoded Chinese UI strings outside `Loc.cs`).
- `artifacts/inventory.json` records the local ModuleManager cache and model hierarchy: 310 configs (305 unique part names, 19 multi-axis, 257 originally disallowing surface attach; 329/330 axis groups resolved both transforms, including the RBO-CP VickersMG repair model; the remaining entry is the duplicate missing-model `bahaCIMS`).

Requires PowerShell 7, .NET SDK, and the .NET Framework 4.8 targeting pack. Building alone needs no third-party mod DLLs. `-StaticChecks` additionally needs Python 3, `Mono.Cecil.dll` (`-Cecil`), and optionally `-MuDirectory` pointing to `io_object_mu` for `.mu` scanning:

```powershell
.\build.ps1 -KspRoot '<path-to-KSP>' -Package
.\build.ps1 -StaticChecks -Package -MuDirectory '<path-to-io_object_mu>'
```

Outputs stay under `GameData/`, `artifacts/`, and `dist/` with no automatic install or game launch.

## Still Pending Testing

1. Independent yaw platform, pitching barrel, and fixed base mounts with two-level downstream assemblies (auto-detect, rest angles, offset, symmetry, undo, save/load).
2. Positive/negative sweeps on seats, crewed cockpits, massless decorative tanks, and VLS pods (deformation, breakage, launch separation, vessel switching), plus stock servo beneath a turret compared with RBO-Servo coexistence.
3. Real-mouse testing across sensitivities, free/locked external cameras, Alt UI interaction, freelook, map toggle, timewarp recovery, and non-zero-angle quicksave/load.
4. Confirm zero camera bias and zero leftover input locks on scene exit, and re-verify in a full RSS environment.

## Uninstalling

Exit KSP and remove `GameData/TurretAttachments`. Keep backups of pre-mod crafts and saves; parts lacking native surface-attach rules may need to be reassembled after removal.

## License

Licensed under the [MIT License](LICENSE) (`GameData/TurretAttachments/LICENSE` in the player zip). Copyright (c) 2026 Hiyashinw.
