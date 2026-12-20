using UnityEngine;
using CNF.AbilitySystem;
using CNF.Data;

namespace AlmaAscention.Combat
{
    // Shared assets hold configuration only. Each combatant owns a fresh mechanic.
    public abstract class EnemyMechanicSO : ScriptableObject
    {
        public abstract EnemyMechanic CreateRuntime();
    }

    public abstract class EnemyMechanic
    {
        protected EnemyRuntime Owner { get; private set; }
        protected BattleFlow Battle => Owner.Battle;

        internal void Bind(EnemyRuntime owner) => Owner = owner;

        // Override for states containing mutable collections.
        public virtual EnemyMechanic Copy() => (EnemyMechanic)MemberwiseClone();
        public virtual string Description => null;
        public virtual void OnSpawn() { }
        public virtual void OnRoundStart(int round) { }
        public virtual void OnPhaseEntered(MonsterPhaseData phase) { }
        public virtual void OnCardPlayed(CardInstance card, CombatContext context) { }
        public virtual void OnActionFinished(MonsterSkillPatternData pattern) { }
        public virtual void OnDeath(EnemyRuntime victim, StatusController killer) { }
        public virtual void OnDamage(StatusController attacker, int blocked, int lostHP) { }

        // Called exactly once per actual hit, never by damage previews.
        public virtual int ModifyHit(StatusController attacker, int damage) => damage;
    }
}
