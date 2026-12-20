using CNF.AbilitySystem;
using CNF.Data;
using UnityEngine;

namespace AlmaAscention.Combat
{
    [CreateAssetMenu(menuName = "CNF/Combat/Mechanics/Sequence Shield")]
    public sealed class SequenceShieldSO : EnemyMechanicSO
    {
        [Min(1)] public int StartRound = 3;
        public ECardType[] Sequence = { ECardType.Attack, ECardType.Skill, ECardType.Attack };
        public bool StunOnBreak = true;

        public override EnemyMechanic CreateRuntime() => new Shield(this);

        private sealed class Shield : EnemyMechanic
        {
            private readonly SequenceShieldSO config;
            private int progress;
            private bool active;

            public Shield(SequenceShieldSO config) => this.config = config;
            public override string Description => active
                ? $"봉인 {progress}/{config.Sequence.Length} · 다음 {config.Sequence[progress]}" : null;

            public override void OnSpawn()
            {
                if (Battle.RoundNumber >= config.StartRound && config.Sequence is { Length: > 0 })
                    active = true;
            }

            public override void OnRoundStart(int round)
            {
                if (round == config.StartRound && config.Sequence is { Length: > 0 })
                    active = true;
            }

            public override int ModifyHit(StatusController attacker, int damage) => active ? 0 : damage;

            public override void OnCardPlayed(CardInstance card, CombatContext context)
            {
                if (!active) return;
                if (card.Data.TargetType == ECardTarget.SingleEnemy && context.PrimaryTarget != Owner.Status)
                    return;

                progress = card.Data.CardType == config.Sequence[progress] ? progress + 1 : 0;
                if (progress < config.Sequence.Length) return;

                active = false;
                if (config.StunOnBreak) Owner.Status.AddStatus(StatusKeys.Stunned, 1);
            }
        }
    }
}
