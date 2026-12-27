using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 视觉自适应 scaler：只在 Auto 档、帧时间高且“扣除模拟后的视觉/UI 开销”也超过阈值时，
    /// 逐级降低纯视觉开销。只暂时关阴影/收紧标签预算，不改 GameSettings、不改模拟、不改回放。
    /// 触发条件故意要求非模拟开销也显著：模拟本身慢时（例如 4.5k 单位）不优先牺牲画面。
    /// </summary>
    public static class VisualQualityScaler
    {
        public const int MaxLevel = 2;
        public const int MaxLabels = 160;
        public const float PressureFrameMs = 20f;
        public const float PressureVisualMs = 4f;
        public const int BadWindowsToStepDown = 2;
        public const int GoodWindowsToStepUp = 4;

        private static int _level;
        private static int _badWindows;
        private static int _goodWindows;
        /// <summary>由设置里的「自动画质」和命令行 --visual-scaler off 决定；关闭后不再观察帧时间。</summary>
        public static bool Enabled = true;

        public static int Level
        {
            get { return _level; }
        }

        /// <summary>效果层：级别 > 0 时强制关阴影；用户本来关着阴影也不会被重新打开。</summary>
        public static bool EffectiveShadows
        {
            get { return _level == 0 ? GameSettings.Shadows : false; }
        }

        public static int LabelBudget
        {
            get { return LabelBudgetForLevel(_level); }
        }

        public static int LabelBudgetForLevel(int level)
        {
            if (level <= 0) return MaxLabels;
            return level == 1 ? 120 : 80;
        }

        public static bool IsPressure(float avgFrameMs, float avgVisualMs)
        {
            return avgFrameMs > PressureFrameMs && avgVisualMs > PressureVisualMs;
        }

        public static void Reset()
        {
            bool changed = _level != 0;
            _level = 0;
            _badWindows = 0;
            _goodWindows = 0;
            ApplyQuality(changed, 0);
        }

        /// <summary>每 ~2 秒调用一次；压力连续出现才降，连续转好才恢复，避免来回闪。</summary>
        public static void Observe(float avgFrameMs, float avgVisualMs)
        {
            if (!Enabled)
            {
                Reset();
                return;
            }
            if (IsPressure(avgFrameMs, avgVisualMs))
            {
                _goodWindows = 0;
                _badWindows++;
                if (_badWindows >= BadWindowsToStepDown && _level < MaxLevel)
                {
                    _badWindows = 0;
                    _level++;
                    ApplyQuality(true, _level);
                }
            }
            else
            {
                _badWindows = 0;
                _goodWindows++;
                if (_goodWindows >= GoodWindowsToStepUp && _level > 0)
                {
                    _goodWindows = 0;
                    _level--;
                    ApplyQuality(true, _level);
                }
            }
        }

        private static void ApplyQuality(bool log, int newLevel)
        {
            QualitySettings.shadows = EffectiveShadows ? ShadowQuality.All : ShadowQuality.Disable;
            if (log)
            {
                Debug.Log("[视觉自适应] 等级 " + newLevel
                          + "：阴影=" + (EffectiveShadows ? "开" : "关")
                          + "；标签上限=" + LabelBudget
                          + "（用户原始设置未改）");
            }
        }
    }
}
