using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine;

namespace TurretAttachments
{
    // In KSP 1.12.5 a deck part regaining its Rigidbody recursively collects
    // even grandchildren behind independent physical parts. Rebuilding those
    // joints against the deck bypasses an otherwise intact turret bearing.
    public static class PromotionGuard
    {
        private static Type instruction;
        private static bool reported;

        internal static void Install()
        {
            var h = AimBridge.FindType("HarmonyLib.Harmony");
            if (h == null) return;
            var factory = typeof(PromotionGuard).GetMethod(nameof(Factory));
            var promote = typeof(Part).GetMethod(nameof(Part.PromoteToPhysicalPart), Type.EmptyTypes);
            object instance = null;
            try
            {
                var hm = h.Assembly.GetType("HarmonyLib.HarmonyMethod", true);
                instruction = h.Assembly.GetType("HarmonyLib.CodeInstruction", true);
                var patch = h.GetMethod("Patch", new[] { typeof(MethodBase), hm, hm, hm, hm });
                instance = Activator.CreateInstance(h, "ksp.turretattachments.promotion");
                var adapter = hm.GetConstructor(new[] { typeof(MethodInfo) }).Invoke(new object[] { factory });
                patch.Invoke(instance, new[] { promote, null, null, adapter, null });
                Debug.Log("[TurretAttachments] Physical mount protection enabled");
            }
            catch (Exception e)
            {
                if (instance != null)
                {
                    try { h.GetMethod("Unpatch", new[] { typeof(MethodBase), typeof(MethodInfo) })
                        ?.Invoke(instance, new object[] { promote, factory }); }
                    catch (Exception u) { Debug.LogWarning("[TurretAttachments] " + u.GetBaseException().Message); }
                }
                Debug.LogWarning("[TurretAttachments] No physical mount protection: " + e.GetBaseException().Message);
            }
        }

        public static MethodInfo Factory(MethodBase original) =>
            typeof(PromotionGuard).GetMethod(nameof(Rewrite)).MakeGenericMethod(instruction);

        public static IEnumerable<T> Rewrite<T>(IEnumerable<T> instructions)
        {
            var operand = typeof(T).GetField("operand");
            var opcode = typeof(T).GetField("opcode");
            var collect = typeof(Part).GetMethod(nameof(Part.FindNonPhysicslessChildren),
                new[] { typeof(List<Part>).MakeByRefType() });
            var list = new List<T>(instructions);
            int site = -1;
            for (int i = 0; i < list.Count; i++)
            {
                if (!(operand.GetValue(list[i]) is MethodInfo method) || !method.Equals(collect)) continue;
                var op = (OpCode)opcode.GetValue(list[i]);
                if (op != OpCodes.Call && op != OpCodes.Callvirt) continue;
                if (site >= 0) throw new InvalidOperationException("Ambiguous physical child list");
                site = i;
            }
            if (site < 0) throw new InvalidOperationException("Missing physical child list");
            opcode.SetValue(list[site], OpCodes.Call);
            operand.SetValue(list[site], typeof(PromotionGuard).GetMethod(nameof(Collect)));
            return list;
        }

        // Only the temporary rebuild list inside PromoteToPhysicalPart is
        // filtered. Leave Part.children, the stock helper and other callers alone.
        public static void Collect(Part deck, ref List<Part> result)
        {
            int first = result?.Count ?? 0;
            deck.FindNonPhysicslessChildren(ref result);
            if (!HighLogic.LoadedSceneIsFlight || !deck.vessel) return;
            int keep = first;
            for (int i = first; i < result.Count; i++)
            {
                var p = result[i];
                if (!Protected(deck, p)) result[keep++] = p;
            }
            if (keep == result.Count) return;
            result.RemoveRange(keep, result.Count - keep);
            if (!reported)
            {
                reported = true;
                Debug.Log("[TurretAttachments] Preserved mounted joints during part promotion");
            }
        }

        private static bool Protected(Part deck, Part p)
        {
            if (!p || !p.rb || !p.attachJoint || p.attachJoint.Child != p || p.vessel != deck.vessel) return false;
            for (var branch = p; branch && branch.parent && branch.parent != deck; branch = branch.parent)
            {
                var turret = branch.parent;
                if (turret.vessel != deck.vessel) return false;
                if (!turret.rb || turret.physicalSignificance != Part.PhysicalSignificance.FULL ||
                    !turret.FindModuleImplementing<TurretAttachmentHost>() || Turret.Robotic(turret) ||
                    Turret.Excluded(turret, branch)) continue;
                // Keep the whole branch only if its existing root joint is on
                // the physical turret. A joint needing repair stays with KSP.
                var edge = branch.attachJoint;
                if (edge && edge.Child == branch && edge.Joint && edge.Joint.connectedBody == turret.rb) return true;
            }
            return false;
        }
    }
}
