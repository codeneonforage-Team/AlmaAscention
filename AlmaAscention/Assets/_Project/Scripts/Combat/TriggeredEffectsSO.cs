using System.Collections.Generic;
using CNF.AbilitySystem;
using CNF.Data;
using UnityEngine;

namespace AlmaAscention.Combat
{
    [CreateAssetMenu(menuName = "CNF/Combat/Mechanics/Triggered Effects")]
    public sealed class TriggeredEffectsSO : EnemyMechanicSO
    {
        public enum Timing { Spawn, Death, AllyDeath, RoundStart, PhaseEntry, PlayerCard, AfterAction }
        public Timing Trigger;
        public string PhaseID;
        [Min(1)] public int Every = 1;
        [Min(0)] public int MaxActivations;
        public List<EnemyEffectSO> Effects = new();

        public override EnemyMechanic CreateRuntime() => new Reaction(this);

        private sealed class Reaction : EnemyMechanic
        {
            private readonly TriggeredEffectsSO config;
            private int occurrences;
            private int activations;
            public Reaction(TriggeredEffectsSO config) => this.config = config;

            private void Fire(Timing timing)
            {
                if (timing != config.Trigger) return;
                if (!string.IsNullOrEmpty(config.PhaseID) && Owner.CurrentPhase.PhaseID != config.PhaseID) return;
                if (config.MaxActivations > 0 && activations >= config.MaxActivations) return;
                occurrences++;
                if (occurrences % Mathf.Max(1, config.Every) != 0) return;
                activations++;
                foreach (var effect in config.Effects)
                    if (effect != null) effect.Execute(Owner);
            }

            public override void OnSpawn() => Fire(Timing.Spawn);
            public override void OnRoundStart(int round) => Fire(Timing.RoundStart);
            public override void OnPhaseEntered(MonsterPhaseData phase) => Fire(Timing.PhaseEntry);
            public override void OnDeath(EnemyRuntime victim, StatusController killer) =>
                Fire(victim == Owner ? Timing.Death : Timing.AllyDeath);
            public override void OnCardPlayed(CardInstance card, CombatContext context) => Fire(Timing.PlayerCard);
            public override void OnActionFinished(MonsterSkillPatternData pattern) => Fire(Timing.AfterAction);
        }
    }
}
