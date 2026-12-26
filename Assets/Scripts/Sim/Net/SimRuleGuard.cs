namespace IronCrown.Sim
{
    /// <summary>
    /// 规则档中途变更的守卫。规则只能由玩家在单机对局中显式切换性能模式/档位，
    /// 并通过可录制的事件生效；回放世界和未来的联机 session 会锁住 RulesLocked。
    /// </summary>
    public static class SimRuleGuard
    {
        public const int RuleAiThinkInterval = 1;
        public const float MinAiThinkInterval = 0.5f;
        public const float MaxAiThinkInterval = 2f;

        /// <summary>无录制器就不能保证回放，锁住（回放/联机）时不允许。</summary>
        public static bool CanRequestMidMatch(bool hasRecorder, bool rulesLocked)
        {
            return hasRecorder && !rulesLocked;
        }

        public static bool IsValidAiThinkInterval(float value)
        {
            return !float.IsNaN(value) && value >= MinAiThinkInterval && value <= MaxAiThinkInterval;
        }

        public static bool ApplyRule(int ruleId, float value)
        {
            if (ruleId != RuleAiThinkInterval) return false;
            if (!IsValidAiThinkInterval(value)) return false;
            SimTuning.AiThinkInterval = value;
            return true;
        }
    }
}
