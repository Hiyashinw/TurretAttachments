using System;
using UnityEngine;

namespace TurretAttachments
{
    // Only the turret has a PartModule. Each direct child is keyed independently.
    // The offset is expressed in the selected moving frame, not in world space.
    internal sealed class MountRecord
    {
        internal Follow Mode, Detected;
        internal int Axis, Slot;
        internal string Name;
        internal uint Persistent, Craft, Flight;
        internal Frame Offset;
        internal bool Bound;
        internal Follow Effective => Mode == Follow.Automatic ? Detected : Mode;

        internal void Identify(Part child, int slot)
        {
            Name = child.partInfo?.name ?? child.name;
            Persistent = child.persistentId;
            Craft = child.craftID;
            Flight = child.flightID;
            Slot = slot;
        }

        internal int Score(Part child, int slot)
        {
            if (Name != (child.partInfo?.name ?? child.name)) return 0;
            if (Persistent != 0 && Persistent == child.persistentId) return 4;
            if (Flight != 0 && Flight == child.flightID) return 3;
            if (Craft != 0 && Craft == child.craftID) return 2;
            // Editor copies and symmetry counterparts can receive fresh ids.
            return Slot == slot && Flight == 0 ? 1 : 0;
        }

        internal MountRecord Copy() => (MountRecord)MemberwiseClone();

        internal void Write(ConfigNode parent)
        {
            var n = parent.AddNode("TA_MOUNT");
            n.AddValue("part", Name);
            n.AddValue("persistent", Persistent);
            n.AddValue("craft", Craft);
            n.AddValue("flight", Flight);
            n.AddValue("slot", Slot);
            n.AddValue("mode", (int)Mode);
            n.AddValue("detected", (int)Detected);
            n.AddValue("axis", Axis);
            if (Bound)
            {
                n.AddValue("offset", Offset.P);
                n.AddValue("rotation", Offset.R);
            }
        }

        internal static MountRecord Read(ConfigNode n)
        {
            var r = new MountRecord { Name = n.GetValue("part") };
            if (string.IsNullOrEmpty(r.Name)) return null;
            n.TryGetValue("persistent", ref r.Persistent);
            n.TryGetValue("craft", ref r.Craft);
            n.TryGetValue("flight", ref r.Flight);
            n.TryGetValue("slot", ref r.Slot);
            int mode = 0, detected = 0;
            n.TryGetValue("mode", ref mode);
            n.TryGetValue("detected", ref detected);
            n.TryGetValue("axis", ref r.Axis);
            if (mode < 0 || mode > 3 || detected < 1 || detected > 3 || r.Axis < 0) return null;
            r.Mode = (Follow)mode;
            r.Detected = (Follow)detected;
            var pos = Vector3.zero;
            var q = Quaternion.identity;
            if (n.TryGetValue("offset", ref pos) && n.TryGetValue("rotation", ref q)
                && pos.sqrMagnitude < 1e8f && Mathf.Abs(Quaternion.Dot(q, q) - 1f) < 0.01f)
            {
                r.Offset = new Frame(pos, q);
                r.Bound = true;
            }
            return r;
        }
    }
}
