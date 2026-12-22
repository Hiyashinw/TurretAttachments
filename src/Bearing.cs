using System.Collections.Generic;
using UnityEngine;

namespace TurretAttachments
{
    // Drive the existing PartJoint at the boundary, never a servo's moving head,
    // never an extra joint (KJR, RBO-Servo, struts) on the same GameObject.
    internal sealed class Bearing
    {
        internal readonly ConfigurableJoint Joint;
        private readonly Part bodyPart;
        private readonly PartJoint owner;
        private readonly Rigidbody parent;
        private readonly Frame initial;
        private readonly Quaternion basis, reference;
        private readonly Vector3 originalAnchor;
        private readonly bool auto;
        private readonly ConfigurableJointMotion x, y, z, ax, ay, az;
        private readonly RotationDriveMode driveMode;
        private readonly JointDrive slerp, servo;
        private readonly Quaternion rotation;
        private readonly Vector3 originalRate;
        private Quaternion previousTarget = Quaternion.identity;

        internal Bearing(Part p, ConfigurableJoint j, Frame current)
        {
            Joint = j;
            bodyPart = p;
            owner = p.attachJoint;
            parent = j.connectedBody;
            initial = current;
            basis = Frame.JointBasis(j.axis, j.secondaryAxis);
            reference = Quaternion.Inverse(parent.rotation) * p.rb.rotation;
            originalAnchor = j.connectedAnchor;
            auto = j.autoConfigureConnectedAnchor;
            x = j.xMotion; y = j.yMotion; z = j.zMotion;
            ax = j.angularXMotion; ay = j.angularYMotion; az = j.angularZMotion;
            driveMode = j.rotationDriveMode;
            slerp = j.slerpDrive;
            rotation = j.targetRotation;
            originalRate = j.targetAngularVelocity;
            float inertia = Mathf.Clamp(p.rb.inertiaTensor.magnitude +
                p.rb.mass * (p.rb.centerOfMass - j.anchor).sqrMagnitude, 0.04f, 10000f);
            servo = new JointDrive {
                positionSpring = Mathf.Max(18000f, inertia * 16000f),
                positionDamper = Mathf.Max(80f, inertia * 250f),
                maximumForce = Mathf.Max(1200f, inertia * 2000f)
            };
        }

        internal bool Attached(Part host, Part child)
        {
            if (!Joint || !bodyPart || !owner || !parent || bodyPart.attachJoint != owner ||
                Joint.connectedBody != parent || parent != host.rb || bodyPart.vessel != host.vessel ||
                !owner.joints.Contains(Joint)) return false;
            for (var p = bodyPart; p && p != host; p = p.parent)
                if (p == child) return child.parent == host;
            return false;
        }

        internal void Apply(Frame pose)
        {
            // If KSP reapplied rigid-attachment settings after launch, reopen only
            // this joint's angular axes. Its break thresholds remain stock/KJR.
            var j = Joint;
            if (j.autoConfigureConnectedAnchor) j.autoConfigureConnectedAnchor = false;
            if (j.xMotion != ConfigurableJointMotion.Locked || j.yMotion != ConfigurableJointMotion.Locked ||
                j.zMotion != ConfigurableJointMotion.Locked)
                j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Locked;
            if (j.angularXMotion != ConfigurableJointMotion.Free || j.angularYMotion != ConfigurableJointMotion.Free ||
                j.angularZMotion != ConfigurableJointMotion.Free)
                j.angularXMotion = j.angularYMotion = j.angularZMotion = ConfigurableJointMotion.Free;
            if (j.rotationDriveMode != RotationDriveMode.Slerp) j.rotationDriveMode = RotationDriveMode.Slerp;
            var drive = j.slerpDrive;
            if (drive.positionSpring != servo.positionSpring || drive.positionDamper != servo.positionDamper ||
                drive.maximumForce != servo.maximumForce) j.slerpDrive = servo;
            var turn = pose.R * Quaternion.Inverse(initial.R);
            var anchor = pose.P + turn * (originalAnchor - initial.P);
            var target = Frame.JointTarget(basis, reference, turn * reference);
            // Match the damping target to the moving axis instead of braking
            // toward zero while the turret is still traversing.
            var rate = Frame.JointRate(previousTarget, target, Time.fixedDeltaTime);
            previousTarget = target;
            if (!j.targetAngularVelocity.Equals(rate)) j.targetAngularVelocity = rate;
            if ((j.connectedAnchor - anchor).sqrMagnitude > 1e-12f) j.connectedAnchor = anchor;
            if (!j.targetRotation.Equals(target)) j.targetRotation = target;
        }

        internal void Restore()
        {
            if (!Joint || !owner || !bodyPart || !parent || Joint.connectedBody != parent ||
                bodyPart.attachJoint != owner || !owner.joints.Contains(Joint)) return;
            Joint.targetRotation = rotation;
            Joint.targetAngularVelocity = originalRate;
            Joint.connectedAnchor = originalAnchor;
            Joint.autoConfigureConnectedAnchor = auto;
            Joint.slerpDrive = slerp;
            Joint.rotationDriveMode = driveMode;
            Joint.angularXMotion = ax; Joint.angularYMotion = ay; Joint.angularZMotion = az;
            Joint.xMotion = x; Joint.yMotion = y; Joint.zMotion = z;
        }
    }

    internal sealed class Boundary
    {
        private readonly List<Bearing> drives = new List<Bearing>();
        private readonly List<Part> physical = new List<Part>();
        private readonly List<ConfigurableJoint> joints = new List<ConfigurableJoint>();
        private bool dirty = true;
        internal int Count => drives.Count;
        internal void MarkDirty() => dirty = true;

        // A physicsless decoration has no PartJoint. Its first physical descendants
        // can each be linked directly to the turret Rigidbody through that decoration.
        private bool Collect(Part p, Part host)
        {
            if (!p || p.vessel != host.vessel || p.packed || p.State == PartStates.DEAD) return false;
            if (p.physicalSignificance == Part.PhysicalSignificance.NONE)
            {
                for (int i = 0; i < p.children.Count; ++i)
                {
                    var c = p.children[i];
                    if (c && c.parent == p && c.vessel == host.vessel && !Collect(c, host)) return false;
                }
                return true;
            }
            if (!host.rb || !p.rb || p.rb == host.rb || Turret.Robotic(p) || !p.attachJoint ||
                p.attachJoint.Child != p || p.attachJoint.joints == null || p.attachJoint.joints.Count == 0)
                return false;
            foreach (var j in p.attachJoint.joints)
            {
                if (!j || j.configuredInWorldSpace || j.connectedBody != host.rb ||
                    j.GetComponent<Rigidbody>() != p.rb || j.axis.sqrMagnitude < 1e-6f) return false;
                joints.Add(j);
                physical.Add(p);
            }
            return true;
        }

        internal bool Ready(Part host, Part root, Frame current)
        {
            for (int k = drives.Count - 1; k >= 0; k--)
            {
                if (drives[k].Attached(host, root)) continue;
                drives[k].Restore();
                drives.RemoveAt(k);
                dirty = true;
            }
            if (!dirty) return true;
            physical.Clear();
            joints.Clear();
            if (!Collect(root, host)) return false;
            for (int n = 0; n < joints.Count; ++n)
            {
                bool seen = false;
                foreach (var drive in drives)
                    if (drive.Joint == joints[n]) { seen = true; break; }
                if (!seen) drives.Add(new Bearing(physical[n], joints[n], current));
            }
            dirty = false;
            return true;
        }

        internal void Apply(Frame next)
        {
            foreach (var drive in drives) drive.Apply(next);
        }

        internal void Release()
        {
            foreach (var drive in drives) drive.Restore();
            drives.Clear();
            joints.Clear();
            physical.Clear();
            dirty = true;
        }
    }
}
