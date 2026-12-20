using System.Collections.Generic;
using CNF.Data;
using UnityEngine;

namespace AlmaAscention.Combat
{
    // Return null to use the phase's normal picker. The list is valid only during selection.
    public abstract class EnemyBehaviorSO : ScriptableObject
    {
        public abstract MonsterSkillPatternData Choose(EnemyRuntime owner,
            IReadOnlyList<MonsterSkillPatternData> eligible);
    }
}
