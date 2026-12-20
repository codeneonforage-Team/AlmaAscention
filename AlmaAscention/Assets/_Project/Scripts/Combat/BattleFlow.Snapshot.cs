using System.Collections.Generic;
using AlmaAscention.Deck;
using AlmaAscention.Relic;
using CNF.AbilitySystem;
using CNF.Data;

namespace AlmaAscention.Combat
{
    public partial class BattleFlow
    {
        // In-memory checkpoints for the current encounter. Capture only between actions.
        public sealed class TurnSnapshot
        {
            internal readonly BattleDeckManager Deck;
            internal readonly int Round;
            internal readonly ulong RandomState;
            internal readonly StatusSnapshot Player;
            internal readonly BattleDeckManager.Snapshot Cards;
            internal readonly RelicManager.Snapshot Relics;
            internal readonly PotionDataSO[] Potions;
            internal readonly PlayedCard[] Current, Previous;
            internal readonly CardInstance[] Locked;
            internal readonly HandEffectSO[] Pending;
            internal readonly List<(EnemyRuntime unit, StatusSnapshot status, EnemyRuntime.Snapshot state)> Units = new();

            internal TurnSnapshot(BattleFlow flow)
            {
                Deck = flow.DeckManager;
                Round = flow.RoundNumber;
                RandomState = flow.EncounterRandom.State;
                Player = flow.Player.CaptureSnapshot();
                Cards = Deck.CaptureSnapshot();
                Relics = flow.RelicManager?.CaptureSnapshot();
                Potions = flow.PotionManager?.CaptureSnapshot();
                Current = flow._thisTurn.ToArray();
                Previous = flow._previousTurn.ToArray();
                Locked = flow._lockedCards.ToArray();
                Pending = flow._pendingHandEffects.ToArray();
                foreach (var enemy in flow._enemies)
                    Units.Add((enemy, enemy.Status.CaptureSnapshot(), enemy.CaptureSnapshot()));
            }
        }

        public TurnSnapshot CaptureTurn() =>
            CanEndTurn && _deaths.Count == 0 ? new TurnSnapshot(this) : null;

        public bool RestoreTurn(TurnSnapshot snapshot)
        {
            if (!CanEndTurn || snapshot == null || snapshot.Deck != DeckManager ||
                snapshot.Units.Count > _enemies.Count || _deaths.Count != 0) return false;

            // Reject snapshots from a discarded branch with different summoned units.
            for (int i = 0; i < snapshot.Units.Count; i++)
                if (snapshot.Units[i].unit != _enemies[i]) return false;

            _isEndingPlayerTurn = true;
            try
            {
                for (int i = _enemies.Count - 1; i >= snapshot.Units.Count; i--)
                {
                    var extra = _enemies[i];
                    extra.Status.IncomingHitFilter = null;
                    extra.gameObject.SetActive(false);
                    _enemies.RemoveAt(i);
                    _enemyStatusCache.RemoveAt(i);
                    if (UnityEngine.Application.isPlaying) Destroy(extra.gameObject);
                }

                RoundNumber = snapshot.Round;
                EncounterRandom.State = snapshot.RandomState;
                _thisTurn.Clear();
                _thisTurn.AddRange(snapshot.Current);
                _previousTurn.Clear();
                _previousTurn.AddRange(snapshot.Previous);
                _pendingHandEffects.Clear();
                _pendingHandEffects.AddRange(snapshot.Pending);
                _lockedCards.Clear();
                _lockedCards.AddRange(snapshot.Locked);
                DeckManager.RestoreSnapshot(snapshot.Cards);
                RelicManager?.RestoreSnapshot(snapshot.Relics);
                PotionManager?.RestoreSnapshot(snapshot.Potions);
                Player.RestoreSnapshot(snapshot.Player);
                foreach (var (enemy, status, state) in snapshot.Units)
                {
                    enemy.Status.RestoreSnapshot(status);
                    enemy.RestoreSnapshot(state);
                }
                OnRoundChanged?.Invoke(RoundNumber);
                return true;
            }
            finally
            {
                _isEndingPlayerTurn = false;
            }
        }
    }
}
