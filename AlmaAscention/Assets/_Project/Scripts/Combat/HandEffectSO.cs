using System.Collections.Generic;
using CNF.Data;
using UnityEngine;

namespace AlmaAscention.Combat
{
    [CreateAssetMenu(menuName = "CNF/Combat/Effects/Hand")]
    public sealed class HandEffectSO : EnemyEffectSO
    {
        public enum Operation { Lock, DamageOnPlay, Exhaust, Discard, IncreaseCost }
        public Operation Mode;
        [Min(1)] public int Count = 1;
        [Min(1)] public int Amount = 1;

        public override void Execute(EnemyRuntime owner)
        {
            var battle = owner.Battle;
            if (battle.State == EBattleState.PlayerTurn) Apply(battle);
            else battle.QueueHandEffect(this);
        }

        internal void Apply(BattleFlow battle)
        {
            var cards = new List<CardInstance>(battle.DeckManager.HandCards);
            for (int i = 0; i < Count && cards.Count > 0; i++)
            {
                int index = battle.EncounterRandom.Next(cards.Count);
                var card = cards[index];
                cards.RemoveAt(index);
                switch (Mode)
                {
                    case Operation.Lock:
                        battle.LockCard(card, Amount);
                        break;
                    case Operation.DamageOnPlay:
                        card.DamageOnPlay += Amount;
                        break;
                    case Operation.Exhaust:
                        battle.DeckManager.ExhaustFromHand(card.InstanceGUID);
                        break;
                    case Operation.Discard:
                        battle.DeckManager.DiscardFromHand(card.InstanceGUID);
                        break;
                    case Operation.IncreaseCost:
                        if (!card.IsXCost) card.TempCostOverride = card.CurrentCost + Amount;
                        break;
                }
            }
        }
    }
}
