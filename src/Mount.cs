using System.Collections.Generic;
using UnityEngine;

namespace TurretAttachments
{
    internal sealed class Mount
    {
        internal readonly TurretAttachmentHost Host;
        internal readonly Part Child;
        internal readonly MountRecord Data;
        private readonly Boundary boundary = new Boundary();
        private readonly Dictionary<Part, Member> members = new Dictionary<Part, Member>();
        private readonly List<Part> remove = new List<Part>();
        private Frame commanded, lastEditorPose, lastAxis;
        private bool preview;
        private bool initialized, holding, driving, trim, tracking;
        internal string Status { get; private set; } = "";
        private Part Base => Host.part;
        private Transform Axis => Data.Axis < Host.Axes.Count ? Host.Axes[Data.Axis].Resolve(Data.Effective) : null;
        internal bool IsMoving => Data.Effective != Follow.Fixed && Axis &&
            (!HighLogic.LoadedSceneIsFlight || driving);

        private struct Member
        {
            internal Frame Relative;
            internal Vector3 LastP;
            internal Quaternion LastR;
        }

        internal Mount(TurretAttachmentHost host, Part child, MountRecord data)
        {
            Host = host;
            Child = child;
            Data = data;
            if (Data.Axis >= Host.Axes.Count) { Data.Axis = 0; Data.Bound = false; }
            if (!Data.Bound) Detect();
        }

        private void Detect()
        {
            Turret.Detect(Base, Child, Host.Axes, out int index, out Follow kind);
            Data.Detected = kind;
            if (Data.Mode == Follow.Automatic) Data.Axis = index;
        }

        private Frame JointFrame()
        {
            var t = Axis;
            return t ? Frame.Relative(Base.transform, t) : new Frame(Vector3.zero, Quaternion.identity);
        }

        internal void EditorSync(bool force = false)
        {
            if (!Child || !Base || Child.parent != Base || Child.transform.parent != Base.transform)
            {
                preview = false;
                return;
            }
            var local = new Frame(Child.transform.localPosition, Child.transform.localRotation);
            if (force || !preview || !local.Near(lastEditorPose) || EditorLogic.SelectedPart == Child)
            {
                // The player moved, rotated, or just attached this part. Preserve edits.
                if (Data.Mode == Follow.Automatic) Detect();
                lastAxis = JointFrame();
                Data.Offset = local.In(lastAxis);
                lastEditorPose = local;
                Data.Bound = preview = true;
                Status = Data.Effective != Follow.Fixed && !Axis ? Loc.Get(Loc.StatusMissingAxis) : "";
                return;
            }
            if (!Axis) return;
            var now = JointFrame();
            if (now.Near(lastAxis)) return;
            // Standby-angle preview. In the editor KSP already parents the tree,
            // so only its root moves. Carry the gizmo reset position with it.
            var pose = now.At(Data.Offset);
            var turn = pose.R * Quaternion.Inverse(local.R);
            Child.attPos0 = pose.P + turn * (Child.attPos0 - local.P);
            Child.attPos = pose.P - Child.attPos0;
            Child.attRotation0 = turn * Child.attRotation0;
            Child.transform.localPosition = pose.P;
            Child.transform.localRotation = pose.R;
            lastEditorPose = pose;
            lastAxis = now;
        }

        internal void Select(Follow mode, int index)
        {
            if (mode == Follow.Automatic) { Data.Mode = mode; Detect(); }
            else
            {
                Data.Mode = mode;
                Data.Axis = Mathf.Clamp(index, 0, Host.Axes.Count - 1);
            }
            if (HighLogic.LoadedSceneIsEditor) { EditorSync(true); return; }
            // Re-anchor at the current pose. A live change must not impulse the load.
            if (!initialized) commanded = Frame.Org(Child).In(Frame.Org(Base));
            lastAxis = JointFrame();
            Data.Offset = commanded.In(lastAxis);
            Data.Bound = true;
            tracking = driving && Axis;
            holding = initialized && (boundary.Count > 0 || Child.physicalSignificance == Part.PhysicalSignificance.NONE);
            MarkDirty();
        }

        internal void MarkDirty()
        {
            boundary.MarkDirty();
            trim = true;
        }

        internal void Suspend() => tracking = driving = false;

        internal void Advance()
        {
            // Preserve the last command across joint rebuilds, but never use a
            // previously initialized, disconnected mount as a camera reference.
            bool continuous = driving && tracking;
            driving = false;
            if (!Base || !Child || Child.parent != Base || Child.vessel != Base.vessel ||
                Child.State == PartStates.DEAD || Child.packed || Base.packed) return;
            if (!Axis && !holding)
            {
                Status = Data.Effective == Follow.Fixed ? "" : Loc.Get(Loc.StatusMissingAxis);
                return;
            }
            var parentFrame = Frame.Org(Base);
            if (!initialized)
            {
                commanded = Frame.Org(Child).In(parentFrame);
                if (!Data.Bound)
                {
                    Data.Offset = commanded.In(JointFrame());
                    Data.Bound = true;
                }
            }
            if (!boundary.Ready(Base, Child, commanded))
            {
                Status = Loc.Get(Loc.StatusWaitingJoint);
                return;
            }
            initialized = true;
            holding = true;
            var next = commanded;
            tracking = false;
            if (Axis)
            {
                var axis = JointFrame();
                var target = axis.At(Data.Offset);
                // A steady traverse has already been rate-limited by BDA. Rate
                // limiting the child again makes long arms cut inside the arc.
                // Check the pivot itself so all mounts see the same discontinuity.
                tracking = continuous && !axis.JumpedFrom(lastAxis);
                next = tracking ? target : commanded.Step(target, Time.fixedDeltaTime, out tracking);
                lastAxis = axis;
            }
            boundary.Apply(next);
            driving = true;
            var old = Frame.Org(Child);
            commanded = next;
            var desired = parentFrame.At(next);
            if (Child.physicalSignificance == Part.PhysicalSignificance.NONE && !Child.rb)
            {
                // Physical descendants are driven by their own PartJoint. Never teleport
                // a rigidbody, reparent a Part, or write to a shared parent Rigidbody.
                Child.transform.SetPositionAndRotation(Base.transform.TransformPoint(next.P), Base.transform.rotation * next.R);
            }
            if (trim)
            {
                remove.Clear();
                foreach (var key in members.Keys)
                    if (!key || key.vessel != Base.vessel || !Below(key, Child)) remove.Add(key);
                foreach (var key in remove) members.Remove(key);
                trim = false;
            }
            if (!old.Near(desired))
            {
                // KSP uses these coordinates to reconstruct a packed ship, save the
                // vessel and position InternalModel. Do not rotate the IVA camera again.
                MoveDescendants(Child, old, desired);
                Child.orgPos = desired.P;
                Child.orgRot = desired.R;
            }
            Status = Data.Effective != Follow.Fixed && !Axis ? Loc.Get(Loc.StatusMissingAxis) : "";
        }

        private static bool Below(Part p, Part ancestor)
        {
            for (; p; p = p.parent) if (p == ancestor) return true;
            return false;
        }

        private void MoveDescendants(Part parent, Frame from, Frame to)
        {
            for (int i = 0; i < parent.children.Count; ++i)
            {
                var p = parent.children[i];
                if (!p || p.parent != parent || p.vessel != Base.vessel || p.State == PartStates.DEAD) continue;
                // Re-sample a nested mechanism's independent changes but never
                // accumulate a round-trip transform error on every rotation step.
                if (!members.TryGetValue(p, out Member member) ||
                    !member.LastP.Equals(p.orgPos) || !member.LastR.Equals(p.orgRot))
                    member.Relative = Frame.Org(p).In(from);
                Frame moved = to.At(member.Relative);
                p.orgPos = member.LastP = moved.P;
                p.orgRot = member.LastR = moved.R;
                members[p] = member;
                MoveDescendants(p, from, to);
            }
        }

        internal void Dispose()
        {
            boundary.Release();
            members.Clear();
            initialized = driving = false;
        }
    }

    [KSPAddon(KSPAddon.Startup.Flight, false)]
    [DefaultExecutionOrder(10500)]
    public sealed class TurretFlight : MonoBehaviour
    {
        private bool hidden;
        private void OnEnable()
        {
            GameEvents.onVesselWasModified.Add(Modified);
            GameEvents.onHideUI.Add(Hide);
            GameEvents.onShowUI.Add(Show);
        }
        private void Hide() { hidden = true; Aim.Release(); MountPanel.Close(); }
        private void Show() => hidden = false;
        private void Modified(Vessel v) => TurretAttachmentHost.Edited();
        private void FixedUpdate()
        {
            if (FlightGlobals.ready && !PauseMenu.isOpen) TurretAttachmentHost.Tick(true);
        }
        private void LateUpdate()
        {
            TurretView.AfterCamera();
            if (!hidden) Aim.AfterCamera();
        }
        private void OnApplicationFocus(bool focused)
        {
            if (!focused) Aim.Release();
        }
        private void OnGUI()
        {
            if (hidden) return;
            Aim.DrawMissingCursor();
            MountPanel.Draw();
        }
        private void OnDisable()
        {
            GameEvents.onHideUI.Remove(Hide);
            GameEvents.onShowUI.Remove(Show);
            GameEvents.onVesselWasModified.Remove(Modified);
            TurretView.Reset();
            MountPanel.Close();
        }
    }

    [KSPAddon(KSPAddon.Startup.EditorAny, false)]
    public sealed class TurretEditor : MonoBehaviour
    {
        private void OnEnable() => GameEvents.onEditorShipModified.Add(Modified);
        private void Modified(ShipConstruct ship) => TurretAttachmentHost.Edited();
        private void LateUpdate() => TurretAttachmentHost.Tick(false);
        private void OnGUI() => MountPanel.Draw();
        private void OnDisable()
        {
            GameEvents.onEditorShipModified.Remove(Modified);
            MountPanel.Close();
        }
    }
}
