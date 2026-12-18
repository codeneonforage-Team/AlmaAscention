using System;
using System.Collections.Generic;
using System.Linq;
using AlmaAscention.Potion;
using AlmaAscention.Shop;
using CNF.Data;

// Only permanent run data crosses the scene/application boundary. Asset references are stable game IDs.
[Serializable]
public sealed class AscentCheckpoint
{
    public const int CurrentVersion = 2;
    public int version;
    public int stage, step, hp, maxHP, gold;
    public int rewardRerolls, encounterSeed;
    public int minNodesPerStep, maxNodesPerStep;
    public MapNode[] mapNodes;
    public int currentMapNodeId, selectedNodeId;
    public int[] visitedNodeIds;
    public Choice[] choices;
    public int selectedChoice;
    public Card[] deck;
    public RelicState[] relics;
    public string[] potionSlots;
    public string[] rewardCards;
    public ShopStock shop;

    [Serializable]
    public struct Choice
    {
        public RouteNodeType type;
        public int variant;
        public RouteNode ToNode() => new RouteNode(type, variant);
    }

    [Serializable]
    public struct MapNode
    {
        public int id, step, lane, variant;
        public RouteNodeType type;
        public int[] nextIds;

        public MapNode(RouteMapNode node)
        {
            id = node.Encounter.Id;
            step = node.Step;
            lane = node.Lane;
            variant = node.Encounter.Variant;
            type = node.Encounter.Type;
            nextIds = (int[])node.NextIds.Clone();
        }

        public RouteMapNode ToMapNode() => new RouteMapNode(new RouteNode(type, variant, id), step, lane, (int[])nextIds.Clone());
    }

    [Serializable]
    public struct Card
    {
        public string id, instanceGuid, enchantment;
        public bool upgraded;
    }

    [Serializable]
    public struct RelicState
    {
        public string id;
        public bool expired;
        public long elapsedTurns;
        public int cooldownTurns, cooldownBattles;
    }

    [Serializable]
    public struct Offer
    {
        public string id;
        public int price;
        public bool sold;

        public Offer(string id, int price, bool sold)
        {
            this.id = id;
            this.price = price;
            this.sold = sold;
        }
    }

    [Serializable]
    public struct ShopStock
    {
        public Offer[] cards;
        public Offer relic, potion;
        public int removalPrice;
        public bool removalUsed;

        public ShopStock(ShopManager manager)
        {
            cards = manager.CardOffers.Select(c => new Offer(c.CardData.CardID, c.Price, c.IsSold)).ToArray();
            var r = manager.RelicOffer;
            var p = manager.PotionOffer;
            relic = r == null ? default : new Offer(r.RelicData.RelicID, r.Price, r.IsSold);
            potion = p == null ? default : new Offer(p.PotionData.PotionID, p.Price, p.IsSold);
            removalPrice = manager.CardRemovalPrice;
            removalUsed = manager.IsCardRemovalUsed;
        }

        internal bool TryRestore(ShopManager manager, DataManager data)
        {
            if (cards == null || removalPrice < 0 || relic.price < 0 || potion.price < 0) return false;
            var cardOffers = new ShopCardOffer[cards.Length];
            for (int i = 0; i < cards.Length; i++)
            {
                var c = cards[i];
                var asset = data.GetCard(c.id);
                if (asset == null || c.price < 0) return false;
                cardOffers[i] = new ShopCardOffer(asset, c.price) { IsSold = c.sold };
            }

            ShopRelicOffer relicOffer = null;
            if (!string.IsNullOrEmpty(relic.id))
            {
                var asset = data.GetRelic(relic.id);
                if (asset == null) return false;
                relicOffer = new ShopRelicOffer(asset, relic.price) { IsSold = relic.sold };
            }
            ShopPotionOffer potionOffer = null;
            if (!string.IsNullOrEmpty(potion.id))
            {
                var asset = data.GetPotion(potion.id);
                if (asset == null) return false;
                potionOffer = new ShopPotionOffer(asset, potion.price) { IsSold = potion.sold };
            }
            manager.RestoreStock(cardOffers, relicOffer, potionOffer, removalPrice, removalUsed);
            return true;
        }
    }

    internal AscentCheckpoint(AscentRun run)
    {
        version = CurrentVersion;
        run.RouteMap.CaptureTo(this, run.State == AscentState.InNode);
        stage = run.Stage;
        step = run.Step;
        hp = run.HP;
        maxHP = run.MaxHP;
        gold = run.Gold;
        rewardRerolls = run.RemainingRewardRerolls;
        encounterSeed = run.EncounterSeed;
        deck = run.Deck.Cards.Select(c => new Card
        {
            id = c.CardID, instanceGuid = c.InstanceGUID, upgraded = c.IsUpgraded, enchantment = c.EnchantmentID
        }).ToArray();
        relics = run.Relics.Relics.Select(r => new RelicState
        {
            id = r.OriginalRelicData.RelicID, expired = r.IsExpired, elapsedTurns = r.ElapsedPlayerTurns,
            cooldownTurns = r.RemainingCooldownTurns, cooldownBattles = r.RemainingCooldownBattles
        }).ToArray();
        potionSlots = run.Potions.Slots.Select(p => p == null ? string.Empty : p.PotionID).ToArray();
        rewardCards = run.RewardCards.Select(c => c.CardID).ToArray();
        if (selectedChoice >= 0 && run.Current.Type == RouteNodeType.Shop)
            shop = new ShopStock(run.Shop);
    }

    internal bool IsValid()
    {
        if ((version != 1 && version != CurrentVersion) || stage < 1 || stage > AscentRun.StageCount ||
            step < 1 || step > AscentRun.StepsPerStage || hp <= 0 || hp > maxHP || gold < 0 ||
            rewardRerolls < 0 || rewardRerolls > AscentRun.RerollsPerBattle ||
            choices == null || choices.Length < 1 || selectedChoice < -1 || selectedChoice >= choices.Length ||
            deck == null || relics == null || potionSlots == null || potionSlots.Length < PotionManager.DefaultSlotCount ||
            rewardCards == null || rewardCards.Length > 2)
            return false;

        if (!RouteMapState.IsValidCheckpoint(this))
        {
            return false;
        }
        return rewardCards.Length == 0 || (selectedChoice >= 0 &&
            (choices[selectedChoice].type == RouteNodeType.Battle || choices[selectedChoice].type == RouteNodeType.Boss));
    }

    internal bool TryRestoreContents(AscentRun run, List<CardDataSO> rewards)
    {
        var data = DataManager.Instance;
        if (data == null) return false;
        foreach (var card in deck)
        {
            var asset = data.GetCard(card.id);
            if (asset == null || !Guid.TryParse(card.instanceGuid, out _)) return false;
            var instance = CardInstance.RestorePermanentCard(asset, card.instanceGuid, card.upgraded, card.enchantment);
            if (!run.Deck.TryAddCard(instance)) return false;
        }
        foreach (var r in relics)
        {
            if (r.elapsedTurns < 0 || r.cooldownTurns < 0 || r.cooldownBattles < 0 ||
                !run.Relics.TryAcquireRelic(data.GetRelic(r.id))) return false;
            run.Relics.FindRelicOrNull(r.id).RestoreRunState(r.expired, r.elapsedTurns, r.cooldownTurns, r.cooldownBattles);
        }
        var slots = new PotionDataSO[potionSlots.Length];
        for (int i = 0; i < slots.Length; i++)
        {
            if (string.IsNullOrEmpty(potionSlots[i])) continue;
            slots[i] = data.GetPotion(potionSlots[i]);
            if (slots[i] == null) return false;
        }
        run.Potions.RestoreSnapshot(slots);
        foreach (string id in rewardCards)
        {
            var asset = data.GetCard(id);
            if (asset == null) return false;
            rewards.Add(asset);
        }
        if (run.State == AscentState.Choosing) return true;
        switch (run.Current.Type)
        {
            case RouteNodeType.Shop:
                return shop.TryRestore(run.Shop, data);
            case RouteNodeType.Rest:
                run.RestSite.EnterRestSite(run.MaxHP, run.Current.RestHealing, run.Current.RestGold);
                return true;
            default:
                return rewards.Count > 0 || RouteEncounter.Resolve(run.Current, run.Stage) != null;
        }
    }
}
