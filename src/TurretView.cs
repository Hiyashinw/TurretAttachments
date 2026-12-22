using UnityEngine;

namespace TurretAttachments
{
    // Restore the unmodified pivot before the stock camera reads it for its next
    // calculation. This also runs before InternalCamera.Update on entry into IVA.
    [DefaultExecutionOrder(-11000)]
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public sealed class ViewRestore : MonoBehaviour
    {
        private void Update() => TurretView.RestorePivot();
    }

    internal static class TurretView
    {
        private static Transform pivot, pivotParent;
        private static Vector3 priorPosition;
        private static Quaternion priorRotation;
        private static Quaternion startLocal;
        private static Transform basis;
        private static Part focus;
        private static Vessel vessel;
        private static Mount tracked;
        private static CameraManager.CameraMode mode;
        internal static Part Pinned { get; private set; }
        internal static bool Suspended { get; private set; }
        internal static bool Following => focus && tracked != null;

        internal static void RestorePivot()
        {
            if (pivot && pivot.parent == pivotParent)
            {
                pivot.localPosition = priorPosition;
                pivot.localRotation = priorRotation;
            }
            pivot = pivotParent = null;
        }

        private static void Drop()
        {
            RestorePivot();
            basis = null;
            tracked = null;
            focus = null;
            Aim.Clear();
        }

        internal static void Reset()
        {
            Drop();
            Pinned = null;
            Suspended = false;
            vessel = null;
        }

        internal static void Pin(Part p)
        {
            Drop();
            Pinned = p;
            Suspended = false;
        }

        internal static void ToggleAutomatic()
        {
            Drop();
            Pinned = null;
            Suspended = !Suspended;
        }

        internal static bool Active(Camera camera)
        {
            return HighLogic.LoadedSceneIsFlight && !MapView.MapIsEnabled && !PauseMenu.isOpen &&
                vessel && vessel == FlightGlobals.ActiveVessel && vessel.loaded && !vessel.packed &&
                focus && focus.vessel == vessel && tracked != null && tracked.Child && tracked.Host &&
                tracked.Child.parent == tracked.Host.part && tracked.IsMoving &&
                CameraManager.Instance && CameraManager.Instance.currentCameraMode == mode &&
                FlightCamera.fetch && camera && FlightCamera.fetch.mainCamera == camera;
        }

        private static Part Resolve(CameraManager cm, FlightCamera fc)
        {
            switch (cm.currentCameraMode)
            {
                case CameraManager.CameraMode.IVA:
                    var kerbal = cm.IVACameraActiveKerbal;
                    return kerbal ? kerbal.InPart : null;
                case CameraManager.CameraMode.Internal:
                    var c = InternalCamera.Instance;
                    var model = c ? c.GetComponentInParent<InternalModel>() : null;
                    return model ? model.part : null;
                case CameraManager.CameraMode.Flight:
                    if (!AimBridge.Ready || !fc.updateActive || Suspended) return null;
                    if (Pinned)
                    {
                        if (Pinned.vessel == vessel && TurretAttachmentHost.MovingParent(Pinned) != null) return Pinned;
                        Pinned = null;
                    }
                    // Respect focus on an unrelated part, another vessel or a custom camera.
                    if (fc.targetMode == FlightCamera.TargetMode.Part) return fc.partTarget;
                    if (fc.targetMode != FlightCamera.TargetMode.Vessel || fc.vesselTarget != vessel) return null;
                    return vessel.GetReferenceTransformPart();
                default:
                    return null;
            }
        }

        internal static void AfterCamera()
        {
            var current = FlightGlobals.ActiveVessel;
            if (current != vessel) { Reset(); vessel = current; }
            var cm = CameraManager.Instance;
            var fc = FlightCamera.fetch;
            if (!current || !current.loaded || current.packed || !cm || !fc || MapView.MapIsEnabled)
            {
                Drop();
                return;
            }
            var part = Resolve(cm, fc);
            var mount = part && part.vessel == current ? TurretAttachmentHost.MovingParent(part) : null;
            if (mount == null) { Drop(); return; }
            // In stock LOCKED mode the reference transform can already be on the
            // turret. Subtract that reference motion so we never rotate twice.
            bool external = cm.currentCameraMode == CameraManager.CameraMode.Flight;
            Transform frame = external && fc.mode == FlightCamera.Modes.LOCKED
                ? current.ReferenceTransform : current.transform;
            if (!frame) { Drop(); return; }
            if (focus != part || tracked != mount || frame != basis || cm.currentCameraMode != mode)
            {
                Drop();
                focus = part;
                tracked = mount;
                mode = cm.currentCameraMode;
                basis = frame;
                startLocal = Quaternion.Inverse(frame.rotation) * focus.transform.rotation;
            }

            if (Input.GetMouseButtonDown(2) && (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)))
                Aim.Clear();
            // InternalModel already consumes the subtree's orgPos and orgRot.
            // Keep stock eye transforms, head tracking, seat changes and zoom.
            if (!external) return;
            pivot = fc.GetPivot();
            if (!pivot) return;
            pivotParent = pivot.parent;
            priorPosition = pivot.localPosition;
            priorRotation = pivot.localRotation;
            var turn = focus.transform.rotation * Quaternion.Inverse(frame.rotation * startLocal);
            pivot.SetPositionAndRotation(focus.transform.TransformPoint(focus.CoMOffset), turn * pivot.rotation);
        }
    }
}
