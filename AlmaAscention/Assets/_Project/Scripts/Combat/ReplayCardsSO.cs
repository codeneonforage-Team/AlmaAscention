using CNF.AbilitySystem;
using UnityEngine;

namespace AlmaAscention.Combat
{
    [CreateAssetMenu(menuName = "CNF/Combat/Effects/Replay Cards")]
    public sealed class ReplayCardsSO : EnemyEffectSO
    {
        public bool PreviousRound;
        public bool ReplayAll;

        public override void Execute(EnemyRuntime owner)
        {
            var battle = owner.Battle;
            var cards = PreviousRound ? battle.PreviousTurnCards : battle.ThisTurnCards;
            if (cards.Count == 0) return;

            var context = new CombatContext
            {
                Caster = owner.Status,
                PrimaryTarget = battle.Player,
                AllEnemies = new[] { battle.Player }
            };
            int start = ReplayAll ? 0 : battle.EncounterRandom.Next(cards.Count);
            int end = ReplayAll ? cards.Count : start + 1;
            for (int i = start; i < end; i++)
            {
                context.PaidManaCost = cards[i].PaidMana;
                var copy = cards[i].CreateCopy();
                if (copy.Data?.Effects == null) continue;
                foreach (var effect in copy.Data.Effects)
                {
                    if (!owner.Status.IsAlive || !battle.Player.IsAlive) return;
                    effect?.Execute(context, copy);
                }
            }
        }
    }
}
