using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine;

namespace TurretAttachments
{
    // No assembly reference to Harmony or BDArmory. These are the only call
    // sites modified. Never patch Camera, Unity Input, servos, UI hit tests,
    // weapon ballistics, AI, slaving or MouseAimFlight.
    public static class AimBridge
    {
        private const string Owner = "ksp.turretattachments.manualview";
        private const string Gun = "BDArmory.Weapons.ModuleWeapon";
        private const string Launcher = "BDArmory.WeaponMounts.MissileTurret";
        private const string Hud = "BDArmory.UI.BDArmorySetup";
        private static Type instruction;
        private static Func<bool> onGui;
        internal static bool Ready { get; private set; }
        internal static bool LauncherOverGui => onGui == null || onGui();

        internal static Type FindType(string name)
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                if (!a.IsDynamic && a.GetType(name, false) is Type t) return t;
            return null;
        }

        internal static void Install()
        {
            if (Ready) return;
            var targets = new List<MethodInfo>();
            object harmony = null;
            MethodInfo unpatch = null;
            var factory = typeof(AimBridge).GetMethod(nameof(Factory));
            try
            {
                var h = FindType("HarmonyLib.Harmony");
                if (h == null) throw new InvalidOperationException("0Harmony not loaded");
                var hm = h.Assembly.GetType("HarmonyLib.HarmonyMethod", true);
                instruction = h.Assembly.GetType("HarmonyLib.CodeInstruction", true);
                harmony = Activator.CreateInstance(h, Owner);
                var patch = h.GetMethod("Patch", new[] { typeof(MethodBase), hm, hm, hm, hm });
                unpatch = h.GetMethod("Unpatch", new[] { typeof(MethodBase), typeof(MethodInfo) });
                if (patch == null || unpatch == null) throw new MissingMethodException("Harmony.Patch");
                object adapter = hm.GetConstructor(new[] { typeof(MethodInfo) }).Invoke(new object[] { factory });
                foreach (string name in new[] { Gun, Launcher, Hud })
                {
                    var t = FindType(name);
                    if (t == null && name == Launcher) continue;
                    if (t == null || (name != Hud && !typeof(PartModule).IsAssignableFrom(t)))
                        throw new TypeLoadException(name);
                    string key = name == Gun ? "Aim" : name == Launcher ? "MouseAim" : "OnGUI";
                    var method = t.GetMethod(key, BindingFlags.Instance | BindingFlags.DeclaredOnly |
                        BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                    if (method == null) throw new MissingMethodException(name, key);
                    targets.Add(method);
                    patch.Invoke(harmony, new[] { method, null, null, adapter, null });
                }
                var hover = FindType("BDArmory.Utils.GUIUtils")?.GetMethod("CheckMouseIsOnGui",
                    BindingFlags.Static | BindingFlags.Public, null, Type.EmptyTypes, null);
                if (hover?.ReturnType == typeof(bool))
                    onGui = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), hover, false);
                Ready = true;
                Debug.Log("[TurretAttachments] Manual camera ray / cursor hooks: " + targets.Count);
            }
            catch (Exception e)
            {
                foreach (var method in targets)
                {
                    try { unpatch?.Invoke(harmony, new object[] { method, factory }); }
                    catch (Exception u) { Debug.LogWarning("[TurretAttachments] " + u.GetBaseException().Message); }
                }
                Debug.LogWarning("[TurretAttachments] No manual aim compensation; automatic external rotation disabled. " +
                    e.GetBaseException().Message);
            }
        }

        // Harmony serializes patch metadata by token. A non-generic patch factory
        // keeps the closed CodeInstruction type correct if another mod repatches.
        public static MethodInfo Factory(MethodBase original) =>
            typeof(AimBridge).GetMethod(nameof(Rewrite)).MakeGenericMethod(instruction);

        public static IEnumerable<T> Rewrite<T>(IEnumerable<T> instructions, MethodBase original)
        {
            bool cursor = original.DeclaringType.FullName == Hud;
            var operand = typeof(T).GetField("operand");
            var opcode = typeof(T).GetField("opcode");
            var expected = cursor ? typeof(Input).GetProperty("mousePosition").GetGetMethod() :
                typeof(Camera).GetMethod("ViewportPointToRay", new[] { typeof(Vector3) });
            var replacement = typeof(AimBridge).GetMethod(cursor ? nameof(CursorPosition) : nameof(ManualRay));
            var list = new List<T>(instructions);
            int site = -1;
            for (int i = 0; i < list.Count; ++i)
            {
                if (!(operand.GetValue(list[i]) is MethodInfo call) || !call.Equals(expected)) continue;
                var op = (OpCode)opcode.GetValue(list[i]);
                if (op != OpCodes.Call && op != OpCodes.Callvirt) continue;
                if (site >= 0) throw new InvalidOperationException("Ambiguous mouse input in " + original);
                site = i;
            }
            if (site < 0) throw new InvalidOperationException("No compatible mouse input in " + original);
            if (cursor)
            {
                opcode.SetValue(list[site], OpCodes.Call);
                operand.SetValue(list[site], replacement);
            }
            else
            {
                // Stack: Camera, Vector3 -> Camera, Vector3, this -> Ray.
                // Preserve labels on the original instruction.
                opcode.SetValue(list[site], OpCodes.Ldarg_0);
                operand.SetValue(list[site], null);
                list.Insert(site + 1, (T)Activator.CreateInstance(typeof(T), OpCodes.Call, replacement));
            }
            return list;
        }

        public static Ray ManualRay(Camera camera, Vector3 viewport, PartModule weapon)
        {
            Ray normal = camera.ViewportPointToRay(viewport);
            if (!Ready || !weapon || weapon.vessel != FlightGlobals.ActiveVessel ||
                !TurretView.Active(camera)) return normal;
            if (weapon.moduleName == "MissileTurret") Aim.MarkLauncher();
            return Aim.Sample(camera, normal);
        }

        public static Vector3 CursorPosition()
        {
            var fc = FlightCamera.fetch;
            if (!Ready || !fc || !TurretView.Active(fc.mainCamera) || !Aim.Recent) return Input.mousePosition;
            Aim.MarkNativeCursor();
            return Aim.FreePointer ? Input.mousePosition : Aim.Project(fc.mainCamera);
        }
    }

    internal static class Aim
    {
        private static bool valid;
        private static Vector3 direction;
        private static int sampleFrame;
        private static int inputFrame;
        private static bool captured;
        private static CursorLockMode previousLock;
        private static int width, height;
        private static int launcherFrame = -100, nativeFrame = -100;
        private static float sampleTime;
        internal static bool Recent => valid &&
            (Time.frameCount - sampleFrame <= 8 || Time.unscaledTime - sampleTime < 0.35f);
        internal static void Clear()
        {
            Release();
            valid = false;
            launcherFrame = nativeFrame = -100;
        }
        internal static void MarkLauncher() => launcherFrame = Time.frameCount;
        internal static void MarkNativeCursor()
        {
            if (Event.current != null && Event.current.type == EventType.Repaint)
                nativeFrame = Time.frameCount;
        }

        internal static bool FreePointer => Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);

        // Only release a lock we acquired. In particular, IVA and flight
        // mouse-look can take ownership independently while we are aiming.
        internal static void Release()
        {
            if (!captured) return;
            captured = false;
            if (!CameraMouseLook.MouseLocked && Cursor.lockState == CursorLockMode.Locked)
                Cursor.lockState = previousLock;
        }

        // One input sample after the final camera pose, even if many guns ran
        // in FixedUpdate or a rendered frame had no physics tick at all.
        internal static void AfterCamera()
        {
            var fc = FlightCamera.fetch;
            if (!Recent || !fc || !TurretView.Active(fc.mainCamera) || !Application.isFocused ||
                CameraMouseLook.MouseLocked || Input.GetMouseButton(1) || FreePointer ||
                Input.GetKey(KeyCode.Escape) || MountPanel.Owner ||
                (Time.frameCount - nativeFrame > 1 &&
                    (Time.frameCount - launcherFrame > 6 || AimBridge.LauncherOverGui)))
            {
                Release();
                return;
            }
            if (captured && Cursor.lockState != CursorLockMode.Locked)
            {
                captured = false;
                return;
            }
            // KSP's legacy mouse axes produce relative motion, independent
            // of the desktop cursor coordinates and the window boundaries.
            var delta = MouseDelta();
            if (!captured)
            {
                if (Cursor.lockState == CursorLockMode.Locked || delta.sqrMagnitude <= 0f) return;
                previousLock = Cursor.lockState;
                Cursor.lockState = CursorLockMode.Locked;
                captured = Cursor.lockState == CursorLockMode.Locked;
            }
            Move(fc.mainCamera, delta);
        }

        private static Vector2 MouseDelta() =>
            new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 10f;

        internal static void Move(Camera camera, Vector2 delta)
        {
            if (!Recent || inputFrame == Time.frameCount) return;
            inputFrame = Time.frameCount;
            if (delta.sqrMagnitude <= 0f) return;
            // Start each movement at the reticle the player can actually see.
            // Keep no hidden overshoot that the next reversal must undo.
            var p = Project(camera);
            p.x = Mathf.Clamp(p.x + delta.x, 14f, Screen.width - 14f);
            p.y = Mathf.Clamp(p.y + delta.y, 14f, Screen.height - 14f);
            direction = camera.ScreenPointToRay(p).direction.normalized;
        }

        // BDA draws its own cursor for guns but not for all missile mounts.
        internal static void DrawMissingCursor()
        {
            if (Event.current.type != EventType.Repaint || !Recent || Time.frameCount - launcherFrame > 6 ||
                Time.frameCount - nativeFrame <= 1 || MountPanel.Hovered || FreePointer || !FlightCamera.fetch ||
                !TurretView.Active(FlightCamera.fetch.mainCamera)) return;
            var p = Project(FlightCamera.fetch.mainCamera);
            float x = Mathf.Round(p.x), y = Screen.height - Mathf.Round(p.y);
            var previous = GUI.color;
            GUI.color = new Color(0.45f, 1f, 0.85f, 0.95f);
            var pixel = Texture2D.whiteTexture;
            GUI.DrawTexture(new Rect(x - 11, y - 1, 7, 2), pixel);
            GUI.DrawTexture(new Rect(x + 4, y - 1, 7, 2), pixel);
            GUI.DrawTexture(new Rect(x - 1, y - 11, 2, 7), pixel);
            GUI.DrawTexture(new Rect(x - 1, y + 4, 2, 7), pixel);
            GUI.color = previous;
        }

        // Aim is a world direction, never an absolute screen pixel or a world
        // point near the origin. Multiple weapons in the same tick see one ray.
        internal static Ray Sample(Camera camera, Ray raw)
        {
            if (!Recent || width != Screen.width || height != Screen.height)
            {
                direction = raw.direction.normalized;
                width = Screen.width;
                height = Screen.height;
                valid = true;
                inputFrame = Time.frameCount;
            }
            sampleFrame = Time.frameCount;
            sampleTime = Time.unscaledTime;
            // Rebase only the origin when the seat moves or KSP shifts the world.
            float depth = Vector3.Dot(direction, camera.transform.forward);
            return new Ray(camera.transform.position + direction * (camera.nearClipPlane / Mathf.Max(0.1f, depth)), direction);
        }

        internal static Vector3 Project(Camera camera)
        {
            var pixel = camera.WorldToScreenPoint(camera.transform.position + direction * 1000f);
            // Do not mirror a point behind the camera onto the opposite side.
            if (pixel.z <= 0)
            {
                var local = camera.transform.InverseTransformDirection(direction);
                var edge = new Vector2(local.x, local.y);
                if (edge.sqrMagnitude < 1e-8f) edge = Vector2.down;
                edge = edge.normalized * Mathf.Max(Screen.width, Screen.height);
                pixel.x = Screen.width * 0.5f + edge.x;
                pixel.y = Screen.height * 0.5f + edge.y;
            }
            return new Vector3(Mathf.Clamp(pixel.x, 14f, Screen.width - 14f),
                Mathf.Clamp(pixel.y, 14f, Screen.height - 14f), 0f);
        }
    }
}
