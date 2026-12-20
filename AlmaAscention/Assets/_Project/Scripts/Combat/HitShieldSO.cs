using CNF.AbilitySystem;
using UnityEngine;

namespace AlmaAscention.Combat
{
    [CreateAssetMenu(menuName = "CNF/Combat/Mechanics/Hit Shield")]
    public sealed class HitShieldSO : EnemyMechanicSO
    {
        [Min(1)] public int Hits = 2;
        [Min(1)] public int StartRound = 1;
        [Min(0)] public int RepeatEvery;
        public override EnemyMechanic CreateRuntime() => new Shield(this);

        private sealed class Shield : EnemyMechanic
        {
            private readonly HitShieldSO config;
            private int remaining;
            public Shield(HitShieldSO config) => this.config = config;
            public override string Description => remaining > 0 ? $"방벽 {remaining}타" : null;

            public override void OnRoundStart(int round)
            {
                int elapsed = round - config.StartRound;
                if (elapsed == 0 || (elapsed > 0 && config.RepeatEvery > 0 && elapsed % config.RepeatEvery == 0))
                    remaining = config.Hits;
            }

            public override int ModifyHit(StatusController attacker, int damage)
            {
                if (remaining <= 0) return damage;
                remaining--;
                return 0;
            }
        }
    }
}
