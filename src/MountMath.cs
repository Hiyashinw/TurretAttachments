using UnityEngine;

namespace TurretAttachments
{
    // Poses are in part-local metres or in KSP's root-part (orgPos/orgRot) frame.
    // No world-space offsets are kept across a floating origin shift.
    internal readonly struct Frame
    {
        internal readonly Vector3 P;
        internal readonly Quaternion R;
        internal Frame(Vector3 p, Quaternion q) { P = p; R = q.normalized; }
        internal static Frame Org(Part p) => new Frame(p.orgPos, p.orgRot);
        internal static Frame Relative(Transform a, Transform b) =>
            new Frame(a.InverseTransformPoint(b.position), Quaternion.Inverse(a.rotation) * b.rotation);
        internal Frame In(Frame parent)
        {
            var inv = Quaternion.Inverse(parent.R);
            return new Frame(inv * (P - parent.P), inv * R);
        }
        internal Frame At(Frame child) => new Frame(P + R * child.P, R * child.R);
        internal Vector3 Point(Vector3 point) => P + R * point;
        internal bool Near(Frame other) => (P - other.P).sqrMagnitude < 1e-12f &&
            Quaternion.Angle(R, other.R) < 0.001f;

        // Single-tick discontinuities (a reset to standby or a replaced pivot),
        // measured at the turret axis, never at the end of a long mounting arm.
        internal bool JumpedFrom(Frame previous) =>
            Quaternion.Angle(previous.R, R) > 45f || (previous.P - P).sqrMagnitude > 4f;

        // Avoid applying a full saved traverse in one physics step on reload.
        internal Frame Step(Frame target, float dt, out bool reached)
        {
            float f = Mathf.Min(1f, Mathf.Min(240f * dt / Mathf.Max(0.0001f, Quaternion.Angle(R, target.R)),
                25f * dt / Mathf.Max(0.0001f, (target.P - P).magnitude)));
            reached = f >= 1f;
            return reached ? target : new Frame(Vector3.Lerp(P, target.P, f), Quaternion.Slerp(R, target.R, f));
        }

        internal static Quaternion JointBasis(Vector3 axis, Vector3 secondary)
        {
            // KSP can pass two parallel vectors (e.g. +Y and +Y on an inverted
            // H70 surface joint). Use Unity's perpendicular in that case too.
            // An arbitrary fallback can flip both transverse drive axes.
            Vector3.OrthoNormalize(ref axis, ref secondary);
            return Quaternion.LookRotation(Vector3.Cross(axis, secondary), secondary);
        }
        internal static Quaternion JointTarget(Quaternion basis, Quaternion initial, Quaternion desired) =>
            Quaternion.Inverse(basis) * (Quaternion.Inverse(desired) * initial) * basis;

        // Differentiate the actual drive target in joint space. Use the short
        // arc even when equivalent quaternion representations change sign.
        internal static Vector3 JointRate(Quaternion before, Quaternion after, float dt)
        {
            var delta = after * Quaternion.Inverse(before);
            var v = new Vector3(delta.x, delta.y, delta.z);
            float sine = v.magnitude;
            if (dt <= 0f || sine < 1e-6f) return Vector3.zero;
            float angle = 2f * Mathf.Atan2(sine, Mathf.Abs(delta.w));
            return v * (angle * (delta.w < 0f ? -1f : 1f) / (sine * dt));
        }
    }

    internal enum Follow { Automatic, Yaw, Full, Fixed }
}
