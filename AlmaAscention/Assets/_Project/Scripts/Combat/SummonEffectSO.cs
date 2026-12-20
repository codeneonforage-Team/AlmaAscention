using CNF.Data;
using UnityEngine;

namespace AlmaAscention.Combat
{
    [CreateAssetMenu(menuName = "CNF/Combat/Effects/Summon")]
    public sealed class SummonEffectSO : EnemyEffectSO
    {
        public MonsterDataSO Monster;
        [Min(1)] public int Count = 1;

        public bool ShareOwnerHealth;

        public override void Execute(EnemyRuntime owner)
        {
            for (int i = 0; i < Count; i++)
                if (owner.Battle.Summon(Monster, ShareOwnerHealth ? owner.Status : null) == null) break;
        }
    }
}
