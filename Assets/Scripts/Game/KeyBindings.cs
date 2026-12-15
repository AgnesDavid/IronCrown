using System;
using System.Collections.Generic;
using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>可以重新绑定的操作。</summary>
    public enum GameAction
    {
        PanLeft = 0,
        PanRight,
        PanUp,
        PanDown,
        /// <summary>镜头左转 45°（2026-12-11 加的可调视角）。</summary>
        RotateLeft,
        /// <summary>镜头右转 45°。</summary>
        RotateRight,
        /// <summary>拉近（PageUp）。2026-12-11 玩家要求"最远能拉得更远"，缩放键也做成可改的。</summary>
        ZoomIn,
        /// <summary>拉远（PageDown）。</summary>
        ZoomOut,
        /// <summary>视角变高（俯角更陡）。</summary>
        TiltUp,
        /// <summary>视角变平（俯角更缓）。</summary>
        TiltDown,
        /// <summary>视角回正（朝向 + 俯角 + 缩放一起复位）。</summary>
        ResetView,
        Pause,
        SelectArmy,
        SelectOnScreen,
        ToggleLabels,
        AllAttack,
        /// <summary>全军撤退：所有作战单位回主城附近。</summary>
        AllRetreat,
        Cancel,
    }

    /// <summary>
    /// 键位表：玩家改过的键存 PlayerPrefs，没改过用默认值。
    ///
    /// 为什么不用 Input System 包：那需要把工程的输入后端整体切到新系统，
    /// 再把所有 Input.GetKey 调用改成 action 绑定，改动面比这个功能本身大得多。
    /// 这一层只做"查表和存盘"，调用方仍然读键码，风险小、行为可预期。
    /// </summary>
    public static class KeyBindings
    {
        private const string Prefix = "IronCrown.Key.";

        private static readonly Dictionary<GameAction, KeyCode> Defaults =
            new Dictionary<GameAction, KeyCode>
            {
                { GameAction.PanLeft, KeyCode.A },
                { GameAction.PanRight, KeyCode.D },
                { GameAction.PanUp, KeyCode.W },
                { GameAction.PanDown, KeyCode.S },
                // 旋转和 W/A/S/D 同一个手区：Q/E 是 RTS 里最通用的"转镜头"键位
                { GameAction.RotateLeft, KeyCode.Q },
                { GameAction.RotateRight, KeyCode.E },
                { GameAction.ZoomIn, KeyCode.PageUp },
                { GameAction.ZoomOut, KeyCode.PageDown },
                { GameAction.TiltUp, KeyCode.RightBracket },
                { GameAction.TiltDown, KeyCode.LeftBracket },
                { GameAction.ResetView, KeyCode.Home },
                { GameAction.Pause, KeyCode.P },
                { GameAction.SelectArmy, KeyCode.R },
                { GameAction.SelectOnScreen, KeyCode.T },
                { GameAction.ToggleLabels, KeyCode.L },
                // 进攻用 G，不用 A —— A 已经是"镜头左移"，抢了会很难受
                { GameAction.AllAttack, KeyCode.G },
                // 撤退用 X：G 旁边、不用抬手，而且不和镜头 W/A/S/D 冲突
                { GameAction.AllRetreat, KeyCode.X },
                { GameAction.Cancel, KeyCode.Escape },
            };

        private static readonly Dictionary<GameAction, string> Labels =
            new Dictionary<GameAction, string>
            {
                { GameAction.PanLeft, "镜头左移" },
                { GameAction.PanRight, "镜头右移" },
                { GameAction.PanUp, "镜头上移" },
                { GameAction.PanDown, "镜头下移" },
                { GameAction.RotateLeft, "镜头左转" },
                { GameAction.RotateRight, "镜头右转" },
                { GameAction.ZoomIn, "拉近" },
                { GameAction.ZoomOut, "拉远" },
                { GameAction.TiltUp, "视角变陡" },
                { GameAction.TiltDown, "视角变平" },
                { GameAction.ResetView, "视角回正" },
                { GameAction.Pause, "暂停 / 继续" },
                { GameAction.SelectArmy, "选中全军" },
                { GameAction.SelectOnScreen, "选中屏幕内军队" },
                { GameAction.ToggleLabels, "血条文字" },
                { GameAction.AllAttack, "全军进攻" },
                { GameAction.AllRetreat, "全军撤退" },
                { GameAction.Cancel, "取消 / 关闭" },
            };

        /// <summary>键位变化时触发，界面用它刷新显示。</summary>
        public static event Action Changed;

        public static KeyCode Get(GameAction action)
        {
            int stored = PlayerPrefs.GetInt(Prefix + action, -1);
            if (stored >= 0) return (KeyCode)stored;
            return Defaults[action];
        }

        public static void Set(GameAction action, KeyCode key)
        {
            PlayerPrefs.SetInt(Prefix + action, (int)key);
            PlayerPrefs.Save();
            if (Changed != null) Changed();
        }

        public static void ResetAll()
        {
            foreach (var kv in Defaults) PlayerPrefs.DeleteKey(Prefix + kv.Key);
            PlayerPrefs.Save();
            if (Changed != null) Changed();
        }

        public static bool IsDown(GameAction action)
        {
            return Input.GetKeyDown(Get(action));
        }

        public static bool IsHeld(GameAction action)
        {
            return Input.GetKey(Get(action));
        }

        public static string LabelOf(GameAction action)
        {
            return Labels[action];
        }

        public static KeyCode DefaultOf(GameAction action)
        {
            return Defaults[action];
        }

        public static Array AllActions()
        {
            return Enum.GetValues(typeof(GameAction));
        }

        /// <summary>
        /// 键码的显示名。设置里的重绑定和「规则与数据」页的快捷键说明必须用同一套写法，
        /// 否则玩家会看到同一个键在两处叫不同名字。`LeftBracket`/`RightBracket` 用短符号，
        /// 长名字（RightBracket 12 个字符）会把设置里的按钮撑破。
        /// </summary>
        public static string NameOf(KeyCode k)
        {
            switch (k)
            {
                case KeyCode.Escape: return "Esc";
                case KeyCode.LeftShift: return "左Shift";
                case KeyCode.RightShift: return "右Shift";
                case KeyCode.Space: return "空格";
                case KeyCode.LeftArrow: return "左箭头";
                case KeyCode.RightArrow: return "右箭头";
                case KeyCode.UpArrow: return "上箭头";
                case KeyCode.DownArrow: return "下箭头";
                case KeyCode.LeftBracket: return "[";
                case KeyCode.RightBracket: return "]";
                default: return k.ToString();
            }
        }
    }
}
