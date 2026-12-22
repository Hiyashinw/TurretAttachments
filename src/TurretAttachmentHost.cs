using System.Collections.Generic;
using UnityEngine;

namespace TurretAttachments
{
    public sealed class TurretAttachmentHost : PartModule, IJointLockState
    {
        private readonly List<MountRecord> pending = new List<MountRecord>();
        internal readonly List<Mount> Children = new List<Mount>();
        internal List<Turret> Axes { get; private set; }
        private bool ready, dirty;
        private int childCount;
        private int nextCheck;
        private static readonly List<TurretAttachmentHost> Active = new List<TurretAttachmentHost>();

        [KSPEvent(guiActive = true, guiActiveEditor = true, guiName = Loc.Title)]
        public void Configure()
        {
            if (!ready) return;
            Refresh();
            MountPanel.Toggle(this);
        }

        // KSP autostruts and KJR both consult this interface when crossing a pivot.
        // Protect the boundary even before the first physics tick or a mode change.
        public bool IsJointUnlocked()
        {
            if (!part || part.children == null) return false;
            for (int i = 0; i < part.children.Count; i++)
                if (!Turret.Excluded(part, part.children[i])) return true;
            return false;
        }

        public override void OnLoad(ConfigNode node)
        {
            base.OnLoad(node);
            pending.Clear();
            foreach (var n in node.GetNodes("TA_MOUNT"))
            {
                var r = MountRecord.Read(n);
                if (r != null) pending.Add(r);
            }
            if (ready) { Release(); dirty = true; }
        }

        public override void OnCopy(PartModule source)
        {
            base.OnCopy(source);
            if (!(source is TurretAttachmentHost src) || src == this) return;
            pending.Clear();
            foreach (var mount in src.Children) pending.Add(mount.Data.Copy());
            foreach (var saved in src.pending) pending.Add(saved.Copy());
            if (ready) { Release(); dirty = true; }
        }

        public override void OnSave(ConfigNode node)
        {
            base.OnSave(node);
            if (ready && part && HighLogic.LoadedSceneIsEditor) Refresh();
            foreach (var mount in Children)
            {
                if (!mount.Child || mount.Child.parent != part) continue;
                mount.Data.Identify(mount.Child, part.children.IndexOf(mount.Child));
                mount.Data.Write(node);
            }
            if (!ready || Children.Count == 0)
                foreach (var r in pending) r.Write(node);
        }

        public override void OnStart(StartState state)
        {
            base.OnStart(state);
            if (!HighLogic.LoadedSceneIsEditor && !HighLogic.LoadedSceneIsFlight) return;
            var ev = Events[nameof(Configure)];
            if (ev != null && !Loc.HasTag(Loc.Title)) ev.guiName = Loc.Get(Loc.Title);
            if (Turret.Robotic(part)) return;
            Surface.AllowParent(part);
            Axes = Turret.Find(part);
            if (Axes.Count == 0) return;
            ready = true;
            dirty = true;
            if (!Active.Contains(this)) Active.Add(this);
        }

        public override void OnStartFinished(StartState state)
        {
            base.OnStartFinished(state);
            if (ready) Refresh();
        }

        private void OnDestroy()
        {
            Active.Remove(this);
            if (MountPanel.Owner == this) MountPanel.Close();
            Release();
            ready = false;
        }

        private void Release()
        {
            foreach (var m in Children) m.Dispose();
            Children.Clear();
        }

        private MountRecord TakeRecord(Part child, int slot)
        {
            int best = -1, score = 0;
            for (int i = 0; i < pending.Count; i++)
            {
                int q = pending[i].Score(child, slot);
                if (q > score) { best = i; score = q; }
            }
            if (best < 0) return new MountRecord();
            var r = pending[best];
            pending.RemoveAt(best);
            if (score == 1) r.Bound = false;
            return r;
        }

        internal void Refresh()
        {
            if (!ready || !part || part.children == null) return;
            dirty = false;
            childCount = part.children.Count;
            for (int i = Children.Count - 1; i >= 0; i--)
            {
                var m = Children[i];
                if (!Turret.Excluded(part, m.Child) && part.children.Contains(m.Child) &&
                    (!HighLogic.LoadedSceneIsFlight || m.Child.vessel == vessel)) continue;
                m.Dispose();
                Children.RemoveAt(i);
            }
            for (int i = 0; i < childCount; i++)
            {
                var c = part.children[i];
                if (Turret.Excluded(part, c) || (HighLogic.LoadedSceneIsFlight && c.vessel != vessel)) continue;
                var binding = FindChild(c);
                if (binding == null)
                {
                    Surface.RecoverSurfaceNode(part, c);
                    var r = TakeRecord(c, i);
                    r.Identify(c, i);
                    binding = new Mount(this, c, r);
                    Children.Add(binding);
                }
                if (HighLogic.LoadedSceneIsEditor) binding.EditorSync();
                else binding.MarkDirty();
            }
            if (childCount > 0) pending.Clear();
        }

        private Mount FindChild(Part p)
        {
            foreach (var m in Children) if (m.Child == p) return m;
            return null;
        }

        internal static void Edited()
        {
            foreach (var h in Active) if (h) h.dirty = true;
        }

        internal static Mount MovingParent(Part p)
        {
            for (var c = p; c && c.parent; c = c.parent)
            {
                var host = c.parent.FindModuleImplementing<TurretAttachmentHost>();
                if (!host || !host.ready) continue;
                var mount = host.FindChild(c);
                if (mount != null && mount.IsMoving) return mount;
            }
            return null;
        }

        internal static void Tick(bool flight)
        {
            for (int i = Active.Count - 1; i >= 0; --i)
            {
                var h = Active[i];
                if (!h || !h.part || !h.ready) { Active.RemoveAt(i); continue; }
                if (!h.isActiveAndEnabled ||
                    (flight && (!h.vessel || !h.vessel.loaded || h.vessel.packed || h.part.packed)))
                {
                    if (flight) foreach (var m in h.Children) m.Suspend();
                    continue;
                }
                if (h.dirty || h.childCount != h.part.children.Count || Time.frameCount >= h.nextCheck)
                {
                    h.nextCheck = Time.frameCount + (flight ? 90 : 24);
                    h.Refresh();
                }
                foreach (var m in h.Children)
                {
                    if (!m.Child || m.Child.parent != h.part) { h.dirty = true; continue; }
                    if (flight) m.Advance();
                    else m.EditorSync();
                }
            }
        }

        internal void Changed(Mount m, Follow mode, int axis, bool symmetry)
        {
            m.Select(mode, axis);
            if (!HighLogic.LoadedSceneIsEditor || !EditorLogic.fetch) return;
            if (symmetry)
            {
                foreach (var p in m.Child.symmetryCounterparts)
                {
                    if (!p || !p.parent) continue;
                    var host = p.parent.FindModuleImplementing<TurretAttachmentHost>();
                    if (!host || !host.ready) continue;
                    host.Refresh();
                    var other = host.FindChild(p);
                    if (other != null && other != m) other.Select(mode, axis);
                }
            }
            EditorLogic.fetch.SetBackup();
        }
    }
}
