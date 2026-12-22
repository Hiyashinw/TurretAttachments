using System;
using System.Collections.Generic;
using KSP.Localization;

namespace TurretAttachments
{
    internal static class Loc
    {
        internal const string Title = "#LOC_TA_Title";
        internal const string Close = "#LOC_TA_Close";
        internal const string SyncSymmetry = "#LOC_TA_SyncSymmetry";
        internal const string EnableFollow = "#LOC_TA_EnableFollow";
        internal const string PauseFollow = "#LOC_TA_PauseFollow";
        internal const string Subtitle = "#LOC_TA_Subtitle";
        internal const string EmptyFlight = "#LOC_TA_EmptyFlight";
        internal const string EmptyEditor = "#LOC_TA_EmptyEditor";
        internal const string Follow = "#LOC_TA_Follow";
        internal const string Unfollow = "#LOC_TA_Unfollow";
        internal const string AxisGroup = "#LOC_TA_AxisGroup";
        internal const string ModeAuto = "#LOC_TA_ModeAuto";
        internal const string ModeAutoFormat = "#LOC_TA_ModeAutoFormat";
        internal const string ModeYaw = "#LOC_TA_ModeYaw";
        internal const string ModeFull = "#LOC_TA_ModeFull";
        internal const string ModeFullShort = "#LOC_TA_ModeFullShort";
        internal const string ModeFixed = "#LOC_TA_ModeFixed";
        internal const string StatusMissingAxis = "#LOC_TA_StatusMissingAxis";
        internal const string StatusWaitingJoint = "#LOC_TA_StatusWaitingJoint";
        internal const string HintEditor = "#LOC_TA_HintEditor";
        internal const string HintNoBridge = "#LOC_TA_HintNoBridge";
        internal const string HintFlight = "#LOC_TA_HintFlight";

        private static readonly Dictionary<string, string> En = new Dictionary<string, string>
        {
            { Title, "Turret Attachments" },
            { Close, "Close" },
            { SyncSymmetry, "Sync symmetry" },
            { EnableFollow, "Enable auto-follow" },
            { PauseFollow, "Pause auto-follow" },
            { Subtitle, "Each row controls one direct child mount and its subtree. Hover to highlight." },
            { EmptyFlight, "No adjustable direct attachments." },
            { EmptyEditor, "Attach parts directly to the turret, then build subtrees beneath them. Stock robotics and launcher-managed missiles are excluded." },
            { Follow, "Follow" },
            { Unfollow, "Unpin" },
            { AxisGroup, "Group <<1>>" },
            { ModeAuto, "Auto" },
            { ModeAutoFormat, "Auto · <<1>>" },
            { ModeYaw, "Yaw Only" },
            { ModeFull, "Yaw + Pitch" },
            { ModeFullShort, "2-Axis" },
            { ModeFixed, "Fixed" },
            { StatusMissingAxis, "Missing target axis" },
            { StatusWaitingJoint, "Waiting for independent stock joint" },
            { HintEditor, "Turret rings usually follow yaw, barrels follow pitch, and bases stay fixed. Right-click outside to close." },
            { HintNoBridge, "BDA manual aim compensation is inactive; automatic external camera rotation is disabled." },
            { HintFlight, "While following and aiming, hold Alt for UI and right-drag to look around. Alt + Middle-Click recenters the reticle." }
        };

        private static readonly Dictionary<string, string> Zh = new Dictionary<string, string>
        {
            { Title, "炮塔挂载设置" },
            { Close, "关闭" },
            { SyncSymmetry, "同步对称挂件" },
            { EnableFollow, "启用自动跟拍" },
            { PauseFollow, "暂停外视角跟拍" },
            { Subtitle, "每行控制一个直接挂件及其子树。悬停可高亮挂件。" },
            { EmptyFlight, "没有可调节的直接挂件。" },
            { EmptyEditor, "把组件贴在炮塔本体上，再把其他零件接到它下面。原版伺服器与发射架已接管的导弹不会出现在这里。" },
            { Follow, "跟拍" },
            { Unfollow, "取消跟拍" },
            { AxisGroup, "转轴组 <<1>>" },
            { ModeAuto, "自动" },
            { ModeAutoFormat, "自动 · <<1>>" },
            { ModeYaw, "仅水平" },
            { ModeFull, "水平＋俯仰" },
            { ModeFullShort, "双轴" },
            { ModeFixed, "固定" },
            { StatusMissingAxis, "缺少对应转轴" },
            { StatusWaitingJoint, "等待独立的原版连接" },
            { HintEditor, "贴转台通常仅跟水平，贴炮管随俯仰，贴底座保持固定。右键窗口外关闭。" },
            { HintNoBridge, "未接通 BDA 手动瞄准补偿，外视角自动旋转已停用。" },
            { HintFlight, "跟拍瞄准时按住 Alt 操作界面，右键环视。Alt＋中键让准星回到鼠标位置。" }
        };

        internal static bool HasTag(string tag)
        {
            string value;
            return Localizer.TryGetStringByTag(tag, out value) && !string.IsNullOrEmpty(value);
        }

        internal static string Get(string tag)
        {
            string value;
            if (Localizer.TryGetStringByTag(tag, out value) && !string.IsNullOrEmpty(value)) return value;
            var lang = Localizer.CurrentLanguage;
            var table = lang != null && lang.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? Zh : En;
            return table.TryGetValue(tag, out value) ? value : tag;
        }

        internal static string Format(string tag, object arg)
        {
            string s = arg?.ToString() ?? "";
            if (HasTag(tag)) return Localizer.Format(tag, s);
            return Get(tag).Replace("<<1>>", s);
        }
    }
}
