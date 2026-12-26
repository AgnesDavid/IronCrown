using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 模拟时间兜底（time dilation）：tick 成本超过可持续预算时，按比例收窄模拟的 wall-clock 速度。
    /// 只改变推进速度，不改每个 tick 的规则、输入或回放 tick 序列。
    ///
    /// 预算口径：以 20Hz 为目标，给渲染/UI/GC 留 15% 余量。tick 成本超过
    /// 1000 * 0.85 / (请求倍速 * 20) 毫秒后才开始减速；实际倍率由 HUD/日志显示，不静默发生。
    /// </summary>
    public static class SimulationPacing
    {
        public const float TargetTickHz = 20f;
        public const float CapacityHeadroom = 0.85f;
        /// <summary>自动减速下限；由性能页的“减速下限”写入，默认沿用 0.255 的 25%。</summary>
        public static float MinDilation = 0.25f;
        public const float MinTickCostMs = 0.5f;

        private static float _dilation = 1f;
        /// <summary>命令行 --time-dilation off 可关闭，用于无干扰的 A/B/排障。</summary>
        public static bool Enabled = true;

        /// <summary>0.25..1 的模拟倍率；1 表示按请求倍速实时推进。</summary>
        public static float Dilation
        {
            get { return _dilation; }
        }

        public static float EffectiveRate(float requestedSpeed)
        {
            return requestedSpeed * _dilation;
        }

        public static void Reset()
        {
            _dilation = 1f;
        }

        /// <summary>纯函数，方便 StartupCheck 钉住边界；不做平滑。</summary>
        public static float ComputeDilation(float tickCostMs, float requestedSpeed)
        {
            if (tickCostMs <= MinTickCostMs || requestedSpeed <= 0.001f) return 1f;
            float capacityHz = 1000f / tickCostMs * CapacityHeadroom;
            float targetHz = Mathf.Max(1f, requestedSpeed * TargetTickHz);
            return Mathf.Clamp(capacityHz / targetHz, MinDilation, 1f);
        }

        /// <summary>每帧 tick 后调用；降速快、恢复慢，防止边界抖动造成速度来回跳。</summary>
        public static float Update(float tickCostMs, float requestedSpeed, float realDt)
        {
            if (!Enabled)
            {
                _dilation = 1f;
                return 1f;
            }
            float target = ComputeDilation(tickCostMs, requestedSpeed);
            float step = Mathf.Max(0f, realDt);
            if (target < _dilation)
                _dilation = Mathf.MoveTowards(_dilation, target, step * 4f);
            else
                _dilation = Mathf.MoveTowards(_dilation, target, step * 0.25f);
            if (_dilation > 0.999f) _dilation = 1f;
            return _dilation;
        }
    }
}
