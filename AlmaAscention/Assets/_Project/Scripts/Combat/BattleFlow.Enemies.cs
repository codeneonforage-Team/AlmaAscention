using System.Collections.Generic;
using CNF.AbilitySystem;
using CNF.Data;
using UnityEngine;

namespace AlmaAscention.Combat
{
    public partial class BattleFlow
    {
        public readonly struct PlayedCard
        {
            private readonly CardInstance _copy;
            public readonly int PaidMana;
            public PlayedCard(CardInstance card, int paidMana)
            {
                _copy = card.Clone();
                PaidMana = paidMana;
            }
            public CardInstance CreateCopy() => _copy.Clone();
        }

        private readonly Queue<(EnemyRuntime victim, StatusController killer)> _deaths = new();
        private readonly List<PlayedCard> _thisTurn = new();
        private readonly List<PlayedCard> _previousTurn = new();
        private readonly List<HandEffectSO> _pendingHandEffects = new();
        private readonly List<CardInstance> _lockedCards = new();
        public IReadOnlyList<PlayedCard> ThisTurnCards => _thisTurn;
        public IReadOnlyList<PlayedCard> PreviousTurnCards => _previousTurn;
        public CombatRandom EncounterRandom { get; private set; }
        public int LivingCount
        {
            get
            {
                int count = 0;
                foreach (var enemy in _enemies)
                    if (enemy.Status.IsAlive) count++;
                return count;
            }
        }

        [Min(1)] public int MaxLivingEnemies = 12;

        private void ResetEncounter(int seed)
        {
            EncounterRandom = new CombatRandom(seed);
            _deaths.Clear();
            _thisTurn.Clear();
            _previousTurn.Clear();
            _pendingHandEffects.Clear();
            _lockedCards.Clear();
        }

        private EnemyRuntime RegisterEnemy(MonsterDataSO data, StatusController status, int firstRound)
        {
            var enemy = status.GetComponent<EnemyRuntime>();
            if (enemy == null) enemy = status.gameObject.AddComponent<EnemyRuntime>();
            enemy.Battle = this;
            enemy.FirstActionRound = firstRound;
            enemy.Initialize(data, status, Player, new CombatRandom(EncounterRandom.Next()));
            _enemies.Add(enemy);
            _enemyStatusCache.Add(status);
            return enemy;
        }

        private EnemyRuntime Spawn(MonsterDataSO data, int firstRound)
        {
            if (data == null || _isBattleOver || LivingCount >= MaxLivingEnemies) return null;
            var status = new GameObject(data.MonsterName).AddComponent<StatusController>();
            status.transform.SetParent(transform, false);
            status.InitializeFromMonsterData(data, EncounterRandom);
            return RegisterEnemy(data, status, firstRound);
        }

        private void InitializeEnemy(EnemyRuntime enemy)
        {
            foreach (var mechanic in enemy.Mechanics) mechanic.OnSpawn();
            if (!enemy.Status.IsAlive) return;
            foreach (var mechanic in enemy.Mechanics) mechanic.OnPhaseEntered(enemy.CurrentPhase);
            enemy.SelectAndAnnounceNextIntent();
        }

        public EnemyRuntime Summon(MonsterDataSO data, StatusController sharedHealth = null)
        {
            if (sharedHealth != null && (!sharedHealth.IsAlive || !_enemyStatusCache.Contains(sharedHealth))) return null;
            var enemy = Spawn(data, RoundNumber + 1);
            if (enemy == null) return null;
            if (sharedHealth != null) enemy.Status.ShareHealthWith(sharedHealth);
            InitializeEnemy(enemy);
            Log($"{data.MonsterName} 소환");
            return enemy;
        }

        // Resolve once the action has finished iterating its targets, before declaring victory.
        private void ResolveDeaths()
        {
            int remaining = 256;
            while (_deaths.Count > 0)
            {
                if (remaining-- == 0)
                {
                    Debug.LogError("사망 효과가 반복됩니다. 소환 및 자폭 설정을 확인하세요.");
                    _deaths.Clear();
                    break;
                }
                var (victim, killer) = _deaths.Dequeue();
                foreach (var enemy in _enemies.ToArray())
                {
                    if (enemy != victim && !enemy.Status.IsAlive) continue;
                    foreach (var mechanic in enemy.Mechanics) mechanic.OnDeath(victim, killer);
                }
            }
        }

        private void RecordPlayerCard(CardInstance card, CombatContext context)
        {
            _thisTurn.Add(new PlayedCard(card, context.PaidManaCost));
            foreach (var enemy in _enemies.ToArray())
                if (enemy.Status.IsAlive)
                    foreach (var mechanic in enemy.Mechanics) mechanic.OnCardPlayed(card, context);

            if (card.DamageOnPlay > 0)
            {
                Player.TakeDirectDamage(card.DamageOnPlay);
                card.DamageOnPlay = 0;
            }
        }

        internal void QueueHandEffect(HandEffectSO effect) => _pendingHandEffects.Add(effect);

        internal void LockCard(CardInstance card, int rounds)
        {
            if (!_lockedCards.Contains(card)) _lockedCards.Add(card);
            card.LockedRounds = Mathf.Max(card.LockedRounds, rounds);
        }

        private void ApplyHandEffects()
        {
            for (int i = _lockedCards.Count - 1; i >= 0; i--)
            {
                if (--_lockedCards[i].LockedRounds <= 0) _lockedCards.RemoveAt(i);
            }
            var pending = _pendingHandEffects.ToArray();
            _pendingHandEffects.Clear();
            foreach (var effect in pending) effect.Apply(this);
        }
    }
}
