using System.Collections.Generic;
using CNF.AbilitySystem;
using UnityEngine;

namespace AlmaAscention.Combat
{
    [CreateAssetMenu(menuName = "CNF/Combat/Effects/Unit")]
    public sealed class UnitEffectSO : EnemyEffectSO
    {
        public enum TargetGroup { Player, Self, Allies, Everyone, RandomLiving }
        public TargetGroup Target;
        [Min(1)] public int Hits = 1;
        [Min(0)] public int Damage;
        [Min(0)] public int Block;
        [Min(0)] public int Healing;
        [Range(0, 1)] public float LifeSteal;
        public string StatusID;
        public int Stacks;
        public bool SelfDestruct;

        public override void Execute(EnemyRuntime owner)
        {
            var battle = owner.Battle;
            var actor = owner.Status;
            bool deathEffect = !actor.IsAlive;
            var targets = new List<StatusController>();
            for (int hit = 0; hit < Hits && battle.Player.IsAlive; hit++)
            {
                targets.Clear();
                if (Target == TargetGroup.Self) targets.Add(actor);
                else if (Target == TargetGroup.Player) targets.Add(battle.Player);
                else
                {
                    if (Target != TargetGroup.Allies) targets.Add(battle.Player);
                    foreach (var enemy in battle.Enemies)
                        if (enemy.Status.IsAlive) targets.Add(enemy.Status);
                }

                if (Target == TargetGroup.RandomLiving)
                    Apply(actor, targets[battle.EncounterRandom.Next(targets.Count)]);
                else
                    foreach (var target in targets) Apply(actor, target);

                if (!deathEffect && !actor.IsAlive) break;
            }
            if (SelfDestruct && actor.IsAlive) actor.TakeDirectDamage(actor.CurrentHP, actor);
        }

        private void Apply(StatusController actor, StatusController target)
        {
            if (!target.IsAlive) return;
            if (Damage > 0)
            {
                int damage = DamageCalculator.CalculateDamage(Damage, actor, target, ignoreStunCheck: true);
                int lost = target.TakeDamage(damage, actor);
                if (LifeSteal > 0 && actor.IsAlive) actor.Heal(Mathf.RoundToInt(lost * LifeSteal));
            }
            if (!target.IsAlive) return;
            if (Block > 0) target.AddBlock(Block);
            if (Healing > 0) target.Heal(Healing);
            if (!string.IsNullOrEmpty(StatusID) && Stacks != 0) target.AddStatus(StatusID, Stacks);
        }
    }
}
