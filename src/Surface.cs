using UnityEngine;

namespace TurretAttachments
{
    // Leave every non-turret prefab and every non-turret destination alone.
    [DefaultExecutionOrder(-9000)]
    [KSPAddon(KSPAddon.Startup.EditorAny, false)]
    public sealed class Surface : MonoBehaviour
    {
        private Part temporary;
        private AttachRules oldRules, editedRules;
        private AttachNode oldNode, synthetic;

        internal static void AllowParent(Part p)
        {
            if (p.srfAttachNode == null) p.srfAttachNode = Node(p);
            p.attachRules.allowSrfAttach = true;
        }

        private static AttachNode Node(Part p)
        {
            // Choose a free lower stack socket for a pod which has no node_attach.
            AttachNode best = null;
            for (int n = 0; n < p.attachNodes.Count; ++n)
            {
                var node = p.attachNodes[n];
                if (node == null || node.attachedPart || node.nodeType != AttachNode.NodeType.Stack) continue;
                if (best == null || node.position.y < best.position.y) best = node;
                if (node.id == "bottom") { best = node; break; }
            }
            Vector3 pos = best?.position ?? Vector3.zero;
            var dir = best?.orientation ?? Vector3.down;
            if (dir.sqrMagnitude < 1e-6f) dir = Vector3.down;
            var second = Mathf.Abs(dir.normalized.x) < 0.95f ? Vector3.right : Vector3.forward;
            return new AttachNode {
                id = "srfAttach", owner = p, nodeType = AttachNode.NodeType.Surface,
                position = pos, originalPosition = pos, orientation = dir, originalOrientation = dir,
                size = best?.size ?? 1, secondaryAxis = second, originalSecondaryAxis = second
            };
        }

        internal static void RecoverSurfaceNode(Part host, Part child)
        {
            if (child.attachMode != AttachModes.SRF_ATTACH || child.parent != host || child.attachRules.srfAttach) return;
            var n = child.srfAttachNode;
            if (n != null && !string.IsNullOrEmpty(n.id)) return;
            // ProtoPartSnapshot keeps the mesh and the link but not a synthetic
            // node's position. Fill missing metadata only on this mounted part.
            var surface = Node(child);
            surface.attachedPart = host;
            if (n != null)
            {
                surface.srfAttachMeshName = n.srfAttachMeshName;
                surface.attachedPartId = n.attachedPartId;
                if (HighLogic.LoadedSceneIsEditor && n.orientation.sqrMagnitude > 1e-6f)
                {
                    surface.originalPosition = surface.position = n.position;
                    surface.originalOrientation = surface.orientation = n.orientation;
                }
            }
            child.srfAttachNode = surface;
        }

        private static bool OverTurret(EditorLogic e, Part selected)
        {
            if (!e || !e.editorCamera || e.ship == null || !e.allowSrfAttachment) return false;
            var ray = e.editorCamera.ScreenPointToRay(Input.mousePosition - e.srfAttachCursorOffset);
            if (!Physics.Raycast(ray, out RaycastHit hit, 1000f, LayerUtil.DefaultEquivalent) ||
                hit.collider.CompareTag("NoAttach")) return false;
            var target = hit.collider.GetComponentInParent<Part>();
            return target && target != selected && target.Modules.Contains(nameof(TurretAttachmentHost))
                && e.ship.Contains(target);
        }

        private void Update()
        {
            var p = EditorLogic.SelectedPart;
            if (!p || !p.attachRules.stack || (p != temporary && p.attachRules.srfAttach) ||
                !OverTurret(EditorLogic.fetch, p) || Turret.Robotic(p))
            {
                Restore();
                return;
            }
            if (p == temporary) return;
            Restore();
            temporary = p;
            oldRules = p.attachRules;
            oldNode = p.srfAttachNode;
            if (oldNode == null || string.IsNullOrEmpty(oldNode.id) || oldNode.orientation.sqrMagnitude < 1e-6f)
                p.srfAttachNode = synthetic = Node(p);
            p.attachRules = editedRules = new AttachRules {
                stack = oldRules.stack, srfAttach = true, allowStack = oldRules.allowStack,
                allowSrfAttach = oldRules.allowSrfAttach, allowCollision = oldRules.allowCollision,
                allowDock = oldRules.allowDock, allowRotate = oldRules.allowRotate, allowRoot = oldRules.allowRoot
            };
        }

        private void Restore()
        {
            if (temporary)
            {
                if (temporary.attachRules == editedRules) temporary.attachRules = oldRules;
                // KSP owns an attached node from now on, including its srfN save record.
                if (synthetic != null && temporary.srfAttachNode == synthetic && !synthetic.attachedPart &&
                    !(temporary.parent && temporary.attachMode == AttachModes.SRF_ATTACH))
                    temporary.srfAttachNode = oldNode;
            }
            temporary = null;
            synthetic = oldNode = null;
            oldRules = editedRules = null;
        }
        private void OnDisable() => Restore();
    }
}
