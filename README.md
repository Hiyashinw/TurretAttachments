# TurretAttachments

**English** | [简体中文](README.zh-CN.md)

Attach seats, cockpits, fuel tanks, VLS pods, radars, secondary turrets, and decorative parts directly onto **BDArmory** turrets in **Kerbal Space Program 1.12.5**.

![TurretAttachments showcase](docs/showcase.png)

*Example build: an armored turret carrying an electro-optical pod, radome, search radar mast, smoke launchers, and a side-mounted missile launcher firing directly off the moving turret.*

## Features

- **Surface-attach stack-only parts to turrets:** Dragging stack-only parts onto a turret collider temporarily allows surface attachment, choosing an existing attach node or an open bottom/low node.
- **Four follow modes per mount:** Configure each direct child branch independently as **Auto**, **Yaw Only**, **Yaw + Pitch**, or **Fixed**.
- **Editor tools & persistence:** Hover rows to highlight parts, toggle **Sync symmetry**, switch axis groups on multi-axis turrets, and preview follow motion with BDA rest angles. Settings persist in the turret's `TA_MOUNT` node and can be changed live in flight.
- **Follow camera & stock IVA:** External camera automatically tracks the moving subtree when the active control point sits inside it, or pin any mount row manually. Stock IVA remains untouched.
- **Relative mouse manual aiming:** Prevents cursor edge-clamping in follow and IVA views, holds world aim direction while the camera turns, and draws a cyan fallback reticle when a missile turret lacks BDA's native marker.
- **Physical mount protection:** Preserves live turret mount joints across deck `Part.PromoteToPhysicalPart` rebuilds (with `0Harmony`) and advertises active boundaries via `IJointLockState`.
- **Bilingual UI:** Supports **English (`en-us`)** and **Simplified Chinese (`zh-cn`)**, following KSP's language setting automatically.

## Dependencies

- **Required:** Kerbal Space Program **1.12.5**.
- **Target mod:** **BDArmory** (`ModuleTurret` and subclasses, discovered via reflection with no hard DLL reference; tested against `1.13.1`).
- **Strongly recommended (soft dependency):** **Harmony 2 (`0Harmony`)** already loaded in `GameData` (tested against `2.2.1`). Required for physical mount protection, automatic external camera rotation, and manual aim ray/cursor compensation. Without it, existing valid joints are still driven, while those three features remain disabled.
- **Not required:** **ModuleManager** is not required. Direct assembly references are KSP, Unity, and .NET Framework 4.8 only.
- **Tested alongside:** **Kerbal Joint Reinforcement (KJR)** (`3.7.2`) and **RBO-Servo** (`0.2.0`).

## Installation

1. Exit KSP and back up your craft files and saves.
2. Copy `GameData/TurretAttachments` from the release archive into your KSP `GameData` folder (keep `Plugins/TurretAttachments.dll`, `Localization/en-us.cfg`, `Localization/zh-cn.cfg`, and `LICENSE` together).
3. Launch KSP. To upgrade an existing installation, replace the `GameData/TurretAttachments` folder while the game is closed.

## Usage

### Building in the VAB/SPH

1. Place a BDArmory turret first, then attach seats, cockpits, fuel tanks, VLS pods, radars, or decorations directly onto its collider. Use the stock rotate and offset gizmos to fine-tune placement.
2. Build downstream assemblies beneath that mounted part. KSP's parent-child hierarchy determines what rotates together — simply offsetting a hull-attached part visually next to a turret keeps it attached to the hull.
3. Stock `NoAttach` surfaces and purely visual meshes without colliders cannot be picked directly; attach to a nearby selectable turret surface and offset into position.
4. Right-click the **turret part** and click **Turret Attachments**. Each row controls one direct child mount and its subtree:
   - Hover a row to highlight the mounted part.
   - Toggle **Sync symmetry** in the editor to apply changes to symmetry counterparts.
   - On multi-axis turrets, click **Group N** to switch axis groups manually.
   - Right-click outside the window or press `Esc` to close.
5. Adjust BDA rest angles in the editor to preview follow motion. In flight, switching modes preserves the current pose; **Fixed** holds the current orientation relative to the turret base.

### Follow Modes

| Mode | Behavior |
| --- | --- |
| **Auto** | Default. Infers the moving axis from the hit collider and transform hierarchy, falling back to nearby meshes on single-collider parts. |
| **Yaw Only** | Follows horizontal traverse only; unaffected by barrel pitch. |
| **Yaw + Pitch** | Follows the pitch hierarchy including parent yaw. Falls back to yaw if no pitch transform exists. |
| **Fixed** | Follows the turret's fixed base. Motion from any parent mechanism below the turret still propagates. |

### Camera & Manual Aiming

- External camera automatically follows when the active control point lies inside a moving subtree (via stock **Control From Here** or camera focus). When another cockpit controls the vessel, click **Follow** on a mount row to track that branch, **Unpin** to restore auto selection, or **Pause auto-follow** to return temporarily to the stock camera.
- Stock IVA switching, seating, and freelook remain unchanged. Only cockpits with an internal model and crew seat provide IVA; external command seats do not create one.
- Moving the mouse with a manual weapon selected in follow or IVA view enters relative aiming: the cursor locks temporarily to center and the reticle tracks relative mouse deltas regardless of desktop cursor position. Camera motion only changes projection, and multiple weapons share one aim direction per frame.
- Hold **Alt** to interact with UI. Right-drag freelook pauses aiming input. **Alt + Middle-Click** recenters the reticle to the cursor.
- The cursor lock is released automatically when deselecting the weapon, hiding UI, exiting follow view, switching to map, pausing, or losing window focus.
- BDA ballistic prediction, auto-aim, and linked aiming continue to work normally.

## Compatibility & Technical Notes

- **Joints & hierarchy:** Preserves stock `PartJoint` connections and break force/torque thresholds. Only the stock joint leading to the mount is driven, while downstream parts follow through their existing joints. Massless decorative parts follow via root transform and their first physical child layer. `orgPos`/`orgRot` are updated across the subtree for saving, packing, and IVA.
- **Physical mount protection:** Hooks `Part.PromoteToPhysicalPart` via `0Harmony` to skip branches with already-live turret mount joints in the temporary rebuild list, leaving the turret itself, sibling parts, and the part tree untouched. Avoid bridging moving mounts to the hull with manual struts or forced reinforcement.
- **RBO-Servo & excluded parts:** Leaves RBO-Servo springs, solvers, support joints, and Harmony patches untouched. Stock robotics, servos, hinges, `ModuleCustomTurret` using them, struts, launch clamps, and `MissileLauncher` parts directly managed by `MissileTurret` are excluded as normal driven mounts. RBO-Servo can drive the base below a turret while TurretAttachments handles attachments above it.
- **Log markers:**
  - `[TurretAttachments] Manual camera ray / cursor hooks: 3` confirms all three manual-aim hook sites registered.
  - `Physical mount protection enabled` confirms the promotion guard registered; `Preserved mounted joints during part promotion` logs the first preserved rebuild.
- **Limitations:**
  - Automatic detection depends on each model's transform hierarchy; parts with a single large collider or missing pitch transform may need manual selection.
  - Heavy payloads, long lever arms, or very fast turrets can lag or break under stock joint limits.
  - World-direction aiming keeps near-range parallax when the vessel translates and does not provide target tracking.
  - Compensation resets after leaving manual aiming, resizing the window, or switching cockpits/vessels.
  - Status **Waiting for independent stock joint** means the subtree is temporarily left un-driven to avoid interfering with another mechanism.
  - `TA_MOUNT` saves each mount's mode and axis offset. Removing the mod leaves non-surface-attach parts without driven motion, and such parts may need to be reassembled.
- **Localization:** Uses `GameData/TurretAttachments/Localization/en-us.cfg` and `zh-cn.cfg`, falling back to English for other locales. Built-in fallback strings prevent raw `#LOC_TA_*` tags if the language files are missing.

## Building from Source

Requires PowerShell 7, the .NET SDK, and the .NET Framework 4.8 targeting pack. Building alone requires no third-party mod DLLs.

```powershell
.\build.ps1 -KspRoot '<path-to-KSP>' -Package
```

Passing `-StaticChecks` runs metadata/IL verification (requires Python 3 and `Mono.Cecil.dll` via `-Cecil`, plus optional `-MuDirectory` pointing to `io_object_mu` for `.mu` model hierarchy scanning) and writes `artifacts/static.json` and `artifacts/inventory.json`. All outputs stay inside `GameData/`, `artifacts/`, and `dist/` with no automatic game installation or launch.

## Uninstalling

Exit KSP and remove `GameData/TurretAttachments`. Keep backups of pre-mod crafts and saves.

## License

Licensed under the [MIT License](LICENSE) (`GameData/TurretAttachments/LICENSE` in the release archive). Copyright (c) 2026 Hiyashinw.
