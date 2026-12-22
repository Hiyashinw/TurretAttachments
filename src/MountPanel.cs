using System;
using System.Reflection;
using UnityEngine;

namespace TurretAttachments
{
    internal static class MountPanel
    {
        private const string LockId = "TurretAttachments.MountPanel";
        internal static TurretAttachmentHost Owner { get; private set; }
        private static readonly string[] Names = { "自动", "仅水平", "水平＋俯仰", "固定" };
        private static Rect window = new Rect(70, 115, 510, 400);
        private static Vector2 scroll;
        private static Part highlighted;
        private static bool locked, symmetry;
        private static GUIStyle title, note, active;
        internal static bool Hovered => Owner && window.Contains(new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y));

        internal static void Toggle(TurretAttachmentHost host)
        {
            bool closing = Owner == host;
            Close();
            if (closing) return;
            Owner = host;
            scroll = Vector2.zero;
            symmetry = false;
        }

        private static void Highlight(Part p)
        {
            if (highlighted == p) return;
            if (highlighted) highlighted.SetHighlight(false, false);
            highlighted = null;
            if (p && !p.HighlightActive)
            {
                p.SetHighlight(true, false);
                highlighted = p;
            }
        }

        internal static void Close()
        {
            if (locked) InputLockManager.RemoveControlLock(LockId);
            locked = false;
            Highlight(null);
            BdaRect.Hide();
            Owner = null;
            title = note = active = null;
        }

        internal static void Draw()
        {
            if (!Owner || !Owner.part || (HighLogic.LoadedSceneIsFlight &&
                (MapView.MapIsEnabled || Owner.vessel != FlightGlobals.ActiveVessel || PauseMenu.isOpen)))
            {
                if (!ReferenceEquals(Owner, null) || locked) Close();
                return;
            }
            window.width = Mathf.Min(516, Screen.width - 10);
            window.height = Mathf.Min(Screen.height - 12, Mathf.Clamp(181 + 84 * Owner.Children.Count, 282, 514));
            window.x = Mathf.Clamp(window.x, 0, Screen.width - window.width);
            window.y = Mathf.Clamp(window.y, 0, Screen.height - window.height);
            var e = Event.current;
            if ((e.type == EventType.MouseDown && e.button == 1 && !Hovered) ||
                (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape))
            {
                e.Use();
                Close();
                return;
            }
            if (Hovered != locked)
            {
                locked = !locked;
                if (locked) InputLockManager.SetControlLock(HighLogic.LoadedSceneIsEditor ?
                    ControlTypes.EDITOR_LOCK | ControlTypes.CAMERACONTROLS : ControlTypes.CAMERACONTROLS, LockId);
                else InputLockManager.RemoveControlLock(LockId);
            }
            var skin = GUI.skin;
            try
            {
                GUI.skin = HighLogic.Skin;
                if (title == null)
                {
                    title = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, clipping = TextClipping.Clip, wordWrap = false };
                    note = new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.MiddleLeft, wordWrap = true };
                    note.normal.textColor = new Color(0.74f, 0.85f, 0.92f);
                    active = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold };
                    active.normal.textColor = new Color(0.45f, 1f, 0.66f);
                    active.normal.background = GUI.skin.button.onNormal.background ?? GUI.skin.button.normal.background;
                }
                window = GUI.Window(0x54614131, window, Contents, "炮塔挂载设置");
                if (Owner && HighLogic.LoadedSceneIsFlight) BdaRect.Show(window);
            }
            finally { GUI.skin = skin; }
        }

        private static void Contents(int id)
        {
            float w = window.width, h = window.height;
            bool flight = HighLogic.LoadedSceneIsFlight;
            if (GUI.Button(new Rect(w - 60, 5, 52, 24), "关闭")) { Close(); return; }
            GUI.Label(new Rect(16, 31, w - 188, 26), Owner.part.partInfo.title, title);
            if (!flight) symmetry = GUI.Toggle(new Rect(w - 160, 32, 149, 24), symmetry, "同步对称挂件");
            else if (GUI.Button(new Rect(w - 158, 31, 144, 26), TurretView.Suspended ? "启用自动跟拍" : "暂停外视角跟拍"))
                TurretView.ToggleAutomatic();
            GUI.Label(new Rect(16, 57, w - 30, 26), "每行控制一个直接挂件及其子树。悬停可高亮挂件。", note);
            Rect viewport = new Rect(12, 87, w - 24, h - 149);
            float content = viewport.width - 21;
            Part hover = null;
            scroll = GUI.BeginScrollView(viewport, scroll, new Rect(0, 0, content, Mathf.Max(viewport.height, 84 * Owner.Children.Count)));
            if (Owner.Children.Count == 0)
                GUI.Label(new Rect(9, 9, content - 18, 84), flight ? "没有可调节的直接挂件。" :
                    "把组件贴在炮塔本体上，再把其他零件接到它下面。原版伺服器与发射架已接管的导弹不会出现在这里。", note);
            for (int i = 0; i < Owner.Children.Count; ++i)
            {
                var m = Owner.Children[i];
                if (!m.Child) continue;
                var d = m.Data;
                float top = 84 * i;
                var row = new Rect(0, top, content, 80);
                if (row.Contains(Event.current.mousePosition) && viewport.Contains(Event.current.mousePosition - scroll + viewport.position)) hover = m.Child;
                GUI.Box(row, GUIContent.none);
                bool multiple = Owner.Axes.Count > 1;
                float right = content - 8;
                if (flight && AimBridge.Ready && m.IsMoving)
                {
                    bool pinned = TurretView.Pinned == m.Child;
                    right -= 76;
                    if (GUI.Button(new Rect(right, top + 6, 74, 27), pinned ? "取消跟拍" : "跟拍"))
                        TurretView.Pin(pinned ? null : m.Child);
                }
                if (multiple)
                {
                    right -= 85;
                    if (GUI.Button(new Rect(right, top + 6, 82, 27), "转轴组 " + (d.Axis + 1)))
                        Owner.Changed(m, d.Effective, (d.Axis + 1) % Owner.Axes.Count, symmetry);
                }
                string label = (i + 1) + "   " + (m.Child.partInfo?.title ?? m.Child.name);
                if (m.Status.Length > 0) label = m.Status + "  ·  " + label;
                GUI.Label(new Rect(10, top + 6, right - 12, 28), label, title);
                float width = (content - 16) / 4f;
                for (int j = 0; j < 4; j++)
                {
                    bool chosen = (int)d.Mode == j;
                    string text = j == 0 ? "自动 · " + (d.Detected == Follow.Full ? "双轴" : Names[(int)d.Detected]) : Names[j];
                    if (GUI.Button(new Rect(8 + j * width, top + 39, width - 3, 32), text, chosen ? active : GUI.skin.button) && !chosen)
                        Owner.Changed(m, (Follow)j, d.Axis, symmetry);
                }
            }
            GUI.EndScrollView();
            if (Event.current.type == EventType.Repaint) Highlight(Hovered ? hover : null);
            string hint = !flight ? "贴转台通常仅跟水平，贴炮管随俯仰，贴底座保持固定。右键窗口外关闭。" :
                !AimBridge.Ready ? "未接通 BDA 手动瞄准补偿，外视角自动旋转已停用。" :
                "跟拍瞄准时按住 Alt 操作界面，右键环视。Alt＋中键让准星回到鼠标位置。";
            GUI.Label(new Rect(17, h - 55, w - 34, 44), hint, note);
            if (Event.current.button == 0) GUI.DragWindow(new Rect(0, 0, w - 65, 29));
        }
    }

    // Register the panel with BDA's public GUI exclusion list so a button click
    // isn't interpreted as a fire command. Keep one reusable slot per list.
    internal static class BdaRect
    {
        private static int index = -1;
        private static object registry;
        private static FieldInfo list;
        private static PropertyInfo scale;
        private static MethodInfo register, update, visible;
        private static Rect previous;
        private static bool shown, disabled;
        internal static void Show(Rect rect)
        {
            if (disabled) return;
            try
            {
                if (list == null)
                {
                    var t = Type.GetType("BDArmory.Utils.GUIUtils, BDArmory", false);
                    register = t?.GetMethod("RegisterGUIRect");
                    update = t?.GetMethod("UpdateGUIRect");
                    visible = t?.GetMethod("SetGUIRectVisible");
                    list = t?.GetField("extraGUIRects");
                    scale = Type.GetType("BDArmory.Settings.BDArmorySettings, BDArmory", false)?.GetProperty("UI_SCALE_ACTUAL");
                    if (list == null || register == null || update == null || visible == null) { disabled = true; return; }
                }
                if (scale?.GetValue(null) is float factor && factor > 0f) rect.size /= factor;
                if (index < 0 || registry != list.GetValue(null))
                {
                    index = (int)register.Invoke(null, new object[] { rect });
                    registry = list.GetValue(null);
                    shown = false;
                }
                if (!shown || rect != previous)
                {
                    update.Invoke(null, new object[] { rect, index });
                    previous = rect;
                }
                if (!shown) visible.Invoke(null, new object[] { index, true });
                shown = true;
            }
            catch (Exception e) { disabled = true; Debug.LogWarning("[TurretAttachments] GUI registration: " + e.Message); }
        }
        internal static void Hide()
        {
            if (shown && registry == list?.GetValue(null))
            {
                try { visible.Invoke(null, new object[] { index, false }); }
                catch (Exception e) { Debug.LogWarning("[TurretAttachments] GUI release: " + e.Message); }
            }
            shown = false;
        }
    }
}
