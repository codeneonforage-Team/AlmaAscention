using System.Collections.Generic;
using CNF.Data;
using UnityEngine;

namespace AlmaAscention.Combat
{
    [CreateAssetMenu(menuName = "CNF/Combat/Behavior/Pattern Order")]
    public sealed class PatternOrderSO : EnemyBehaviorSO
    {
        public string[] PatternIDs;

        public override MonsterSkillPatternData Choose(EnemyRuntime owner,
            IReadOnlyList<MonsterSkillPatternData> eligible)
        {
            if (PatternIDs == null || PatternIDs.Length == 0) return null;
            string next = PatternIDs[(owner.ActionOpportunityNumber - 1) % PatternIDs.Length];
            foreach (var pattern in eligible)
                if (pattern.PatternID == next) return pattern;
            return null;
        }
    }
}
