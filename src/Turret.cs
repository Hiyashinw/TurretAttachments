using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

[assembly: KSPAssembly("TurretAttachments", 0, 1)]

namespace TurretAttachments
{
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public sealed class TurretSetup : MonoBehaviour
    {
        private void Awake()
        {
            int installed = 0;
            foreach (var ap in PartLoader.LoadedPartsList)
            {
                Part p = ap?.partPrefab;
                if (!p || p.Modules == null || p.Modules.Contains(nameof(TurretAttachmentHost))) continue;
                try
                {
                    if (!Turret.HasAxes(p) || Turret.Robotic(p)) continue;
                    // Appended only to turret prefabs, after KSP has loaded its parts. No
                    // ModuleManager patch, no module on every fuel tank or command pod.
                    var mod = p.AddModule(nameof(TurretAttachmentHost), true);
                    if (!mod) continue;
                    var node = new ConfigNode("MODULE");
                    node.AddValue("name", nameof(TurretAttachmentHost));
                    mod.Load(node);
                    Surface.AllowParent(p);
                    installed++;
                }
                catch (Exception e) { Debug.LogWarning("[TurretAttachments] " + ap.name + " " + e); }
            }
            Debug.Log("[TurretAttachments] Turret prefabs: " + installed);
            if (installed > 0)
            {
                PromotionGuard.Install();
                AimBridge.Install();
            }
        }
    }

    internal sealed class Turret
    {
        internal readonly Transform Yaw, Pitch;
        internal readonly int Id;
        private const BindingFlags Fields = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        private static object Read(PartModule m, string name) => m.GetType().GetField(name, Fields)?.GetValue(m);
        private static Transform Axis(Part p, PartModule m, string key)
        {
            var t = Read(m, key) as Transform;
            if (!t && Read(m, key + "Name") is string name && name.Length > 0)
                t = p.FindModelTransform(name);
            return t && t != p.transform && t.IsChildOf(p.transform) && t.GetComponentInParent<Part>() == p ? t : null;
        }

        private Turret(Part p, PartModule module)
        {
            Yaw = Axis(p, module, "yawTransform");
            Pitch = Axis(p, module, "pitchTransform");
            Id = Read(module, "turretID") is int id ? id : 0;
        }

        // A BDA ModuleCustomTurret on a Breaking Ground actuator has a different
        // owner. Match only the actual ModuleTurret hierarchy, including subclasses.
        internal static bool Matches(PartModule m)
        {
            if (!m) return false;
            for (Type t = m.GetType(); t != null && t != typeof(PartModule); t = t.BaseType)
                if (t.FullName == "BDArmory.WeaponMounts.ModuleTurret" ||
                    (t.Name == "ModuleTurret" && t.Assembly.GetName().Name == "BDArmory")) return true;
            return false;
        }
        internal static bool HasAxes(Part p)
        {
            for (int i = 0; i < p.Modules.Count; ++i) if (Matches(p.Modules[i])) return true;
            return false;
        }
        internal static bool Robotic(Part p) => p.servoRb || p.isRobotic() ||
            p.Modules.Contains("ModuleCustomTurret") || p.Modules.Contains("ModuleRoboticServoHinge") ||
            p.Modules.Contains("ModuleRoboticRotationServo");
        internal static bool Excluded(Part host, Part root) =>
            !root || root.parent != host || Robotic(root) || root.Modules.Contains("CModuleStrut") ||
            root.Modules.Contains("CModuleFuelLine") || root.Modules.Contains("LaunchClamp") ||
            (host.Modules.Contains("MissileTurret") && root.Modules.Contains("MissileLauncher"));

        internal static List<Turret> Find(Part p)
        {
            var result = new List<Turret>();
            for (int i = 0; i < p.Modules.Count; i++)
                if (Matches(p.Modules[i])) result.Add(new Turret(p, p.Modules[i]));
            return result;
        }

        internal Transform Resolve(Follow mode)
        {
            if (mode == Follow.Full) return Pitch ? Pitch : Yaw;
            return mode == Follow.Yaw ? Yaw : null;
        }

        internal static bool Classify(Transform hit, List<Turret> axes, out int index, out Follow mode)
        {
            index = 0;
            mode = Follow.Fixed;
            // Nearest ancestor first, even when several emitters share the same yaw axis.
            for (Transform t = hit; t && !t.GetComponent<Part>(); t = t.parent)
            {
                for (int i = 0; i < axes.Count; ++i)
                {
                    if (t == axes[i].Pitch) { index = i; mode = Follow.Full; return true; }
                    if (t == axes[i].Yaw) { index = i; mode = Follow.Yaw; return true; }
                }
            }
            return false;
        }

        internal static void Detect(Part host, Part child, List<Turret> axes, out int index, out Follow mode)
        {
            index = 0;
            mode = Follow.Fixed;
            if (axes.Count == 0) return;
            var node = child.srfAttachNode;
            bool surface = child.attachMode == AttachModes.SRF_ATTACH && node != null;
            var attach = surface ? node : child.FindAttachNodeByPart(host);
            Vector3 point = attach == null ? child.transform.position : child.transform.TransformPoint(attach.position);
            string mesh = surface ? node.srfAttachMeshName : null;
            bool movingCollider = false;
            Collider best = null;
            float score = float.PositiveInfinity;
            foreach (var c in host.GetComponentsInChildren<Collider>(true))
            {
                if (!c || c.isTrigger || c.GetComponentInParent<Part>() != host ||
                    c.gameObject == host.surfaceAttachGO || !c.gameObject.activeInHierarchy) continue;
                if (Classify(c.transform, axes, out _, out _)) movingCollider = true;
                float distance = c.bounds.SqrDistance(point);
                if (c is BoxCollider || c is SphereCollider || c is CapsuleCollider || (c is MeshCollider mc && mc.convex))
                    distance = (c.ClosestPoint(point) - point).sqrMagnitude;
                // KSP records the actual editor hit. Distance separates repeated collider names.
                if (!string.IsNullOrEmpty(mesh) && c.name != mesh) distance += 1e6f;
                if (distance < score) { score = distance; best = c; }
            }
            if (best && Classify(best.transform, axes, out index, out mode)) return;
            if (best && movingCollider && best.name == mesh) return; // separate static base
            // Some packs have a single fixed collider for the entire animated model.
            // Compare mesh bounds in their own local frames, excluding other parts and FX.
            score = float.PositiveInfinity;
            foreach (var r in host.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!r || !r.sharedMesh || !r.gameObject.activeInHierarchy || r.GetComponentInParent<Part>() != host) continue;
                var closest = r.sharedMesh.bounds.ClosestPoint(r.transform.InverseTransformPoint(point));
                float d = (r.transform.TransformPoint(closest) - point).sqrMagnitude;
                bool moves = Classify(r.transform, axes, out int candidate, out Follow kind);
                if (d < score || (moves && mode == Follow.Fixed && d <= score + 0.0001f))
                {
                    score = d; index = candidate; mode = kind;
                }
            }
            if (float.IsInfinity(score)) mode = axes[0].Yaw ? Follow.Yaw : Follow.Full;
        }
    }
}
