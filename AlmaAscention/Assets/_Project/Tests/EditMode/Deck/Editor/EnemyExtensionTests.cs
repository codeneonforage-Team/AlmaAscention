using System.Collections.Generic;
using AlmaAscention.Combat;
using AlmaAscention.Deck;
using CNF.AbilitySystem;
using CNF.Data;
using NUnit.Framework;
using UnityEngine;

public sealed class EnemyExtensionTests
{
    private readonly List<Object> objects = new();

    private T Asset<T>() where T : ScriptableObject
    {
        var asset = ScriptableObject.CreateInstance<T>();
        objects.Add(asset);
        return asset;
    }

    private BattleFlow StartEncounter(MonsterDataSO monster, MasterDeck deck = null)
    {
        var root = new GameObject("Combat test");
        objects.Add(root);
        var player = root.AddComponent<StatusController>();
        player.InitializeStats(50, 50);
        var enemy = new GameObject("Enemy").AddComponent<StatusController>();
        enemy.transform.SetParent(root.transform);
        enemy.InitializeFromMonsterData(monster, new CombatRandom(5));
        var flow = root.AddComponent<BattleFlow>();
        flow.Setup(player, deck ?? new MasterDeck(), new[] { (monster, enemy) },
            root.AddComponent<CardExecutor>(), 17);
        flow.StartBattle();
        return flow;
    }

    [TearDown]
    public void Cleanup()
    {
        for (int i = objects.Count - 1; i >= 0; i--)
            Object.DestroyImmediate(objects[i]);
        objects.Clear();
    }

    [Test]
    public void NoCandidateWaitsAndDoesNotBypassLimits()
    {
        var data = Asset<MonsterDataSO>();
        var attack = new MonsterSkillPatternData
        {
            PatternID = "A", CooldownTurns = 1, MaxUsesPerBattle = 2, MaxHPRatioCondition = .5f
        };
        data.Patterns.Add(attack);
        var brain = new EnemyBrain(data, new CombatRandom(4));
        Assert.That(brain.SelectNextPattern(1f), Is.Null);
        Assert.That(brain.SelectNextPattern(.5f), Is.SameAs(attack));
        Assert.That(brain.SelectNextPattern(.5f), Is.Null);
        var snapshot = brain.CaptureSnapshot();
        Assert.That(brain.SelectNextPattern(.5f), Is.SameAs(attack));
        Assert.That(brain.SelectNextPattern(.5f), Is.Null);
        Assert.That(brain.SelectNextPattern(.5f), Is.Null);
        brain.RestoreSnapshot(snapshot);
        Assert.That(brain.SelectNextPattern(.5f), Is.SameAs(attack));
    }

    [Test]
    public void SharedAssetHasSeparateHitCountersAndRewindRemovesSummon()
    {
        var monster = Asset<MonsterDataSO>();
        monster.Passive = true;
        monster.Mechanics.Add(Asset<HitShieldSO>());
        monster.Companions.Add(monster);
        var flow = StartEncounter(monster);
        var first = flow.Enemies[0].Status;
        var second = flow.Enemies[1].Status;
        var snapshot = flow.CaptureTurn();
        Assert.That(first.TakeDamage(5), Is.Zero);
        Assert.That(first.TakeDamage(5), Is.Zero);
        Assert.That(first.TakeDamage(5), Is.EqualTo(5));
        Assert.That(second.TakeDamage(5), Is.Zero);
        var summon = flow.Summon(monster);
        Assert.That(summon.FirstActionRound, Is.EqualTo(2));
        Assert.That(flow.RestoreTurn(snapshot), Is.True);
        Assert.That(flow.Enemies.Count, Is.EqualTo(2));
        Assert.That(first.CurrentHP, Is.EqualTo(first.MaxHP));
        Assert.That(first.TakeDamage(5), Is.Zero);
        Assert.That(first.TakeDamage(5), Is.Zero);
    }

    [Test]
    public void SharedBodiesKeepSeparateBlockAndUseOneHealthPool()
    {
        var monster = Asset<MonsterDataSO>();
        monster.Passive = true;
        var flow = StartEncounter(monster);
        var main = flow.Enemies[0].Status;
        var part = flow.Summon(monster, main).Status;
        part.AddBlock(3, false);
        Assert.That(main.Block, Is.Zero);
        Assert.That(part.TakeDamage(7), Is.EqualTo(4));
        Assert.That(main.CurrentHP, Is.EqualTo(main.MaxHP - 4));
        main.Heal(2);
        Assert.That(part.CurrentHP, Is.EqualTo(main.MaxHP - 2));
        part.TakeDirectDamage(part.CurrentHP);
        Assert.That(flow.LivingCount, Is.Zero);
    }

    [Test]
    public void PlayedCardTriggersDeathSummonAndCanBeReplayedWithoutSpendingPlayerMana()
    {
        var monster = Asset<MonsterDataSO>();
        monster.Passive = true;
        monster.MinHP = monster.MaxHP = 3;
        var successor = Asset<MonsterDataSO>();
        successor.Passive = true;
        var summon = Asset<SummonEffectSO>();
        summon.Monster = successor;
        var death = Asset<TriggeredEffectsSO>();
        death.Trigger = TriggeredEffectsSO.Timing.Death;
        death.Effects.Add(summon);
        monster.Mechanics.Add(death);

        var attack = Asset<CardDataSO>();
        attack.CardID = "test_attack";
        attack.Effects.Add(new DealDamageEffect { BaseDamage = 6 });
        var deck = new MasterDeck();
        deck.CreateAndAddCardOrNull(attack);
        var flow = StartEncounter(monster, deck);
        var context = flow.BuildContext(flow.Enemies[0].Status);
        Assert.That(flow.CardExecutor.TryPlayCard(flow.DeckManager.HandCards[0], context), Is.True);
        Assert.That(flow.Enemies.Count, Is.EqualTo(2));
        Assert.That(flow.LivingCount, Is.EqualTo(1));
        Assert.That(flow.Enemies[1].Data, Is.SameAs(successor));
        int mana = flow.Player.CurrentMana;
        Asset<ReplayCardsSO>().Execute(flow.Enemies[1]);
        Assert.That(flow.Player.CurrentHP, Is.EqualTo(44));
        Assert.That(flow.Player.CurrentMana, Is.EqualTo(mana));
        Assert.That(flow.ThisTurnCards.Count, Is.EqualTo(1));
    }

    [Test]
    public void ChargeAnnouncesWaitsBeforeAttackAndRewinds()
    {
        var monster = Asset<MonsterDataSO>();
        var strike = new MonsterSkillPatternData { PatternID = "Blast", ChargeTurns = 2 };
        monster.Patterns.Add(strike);
        var flow = StartEncounter(monster);
        var enemy = flow.Enemies[0];
        Assert.That(enemy.IsIntentAttacking(), Is.False);
        var snapshot = flow.CaptureTurn();
        enemy.SelectAndAnnounceNextIntent();
        Assert.That(enemy.IsIntentAttacking(), Is.False);
        enemy.SelectAndAnnounceNextIntent();
        Assert.That(enemy.CurrentIntent, Is.SameAs(strike));
        Assert.That(flow.RestoreTurn(snapshot), Is.True);
        enemy.SelectAndAnnounceNextIntent();
        Assert.That(enemy.IsIntentAttacking(), Is.False);
        Assert.That(strike.BaseDamage, Is.EqualTo(8));
    }

    [Test]
    public void SequenceChecksResolvedCardsOnceAndRestoresProgress()
    {
        var monster = Asset<MonsterDataSO>();
        monster.Passive = true;
        var sequence = Asset<SequenceShieldSO>();
        sequence.StartRound = 1;
        sequence.StunOnBreak = false;
        sequence.Sequence = new[] { ECardType.Attack, ECardType.Skill };
        monster.Mechanics.Add(sequence);
        var flow = StartEncounter(monster);
        var enemy = flow.Enemies[0];
        var card = Asset<CardDataSO>();
        card.CardType = ECardType.Attack;
        var context = flow.BuildContext(enemy.Status);
        Assert.That(enemy.Status.TakeDamage(8), Is.Zero);
        enemy.Mechanics[0].OnCardPlayed(new CardInstance(card), context);
        var checkpoint = flow.CaptureTurn();
        card.CardType = ECardType.Skill;
        enemy.Mechanics[0].OnCardPlayed(new CardInstance(card), context);
        Assert.That(enemy.Status.TakeDamage(8), Is.EqualTo(8));
        Assert.That(flow.RestoreTurn(checkpoint), Is.True);
        Assert.That(enemy.Status.TakeDamage(8), Is.Zero);
        enemy.Mechanics[0].OnCardPlayed(new CardInstance(card), context);
        Assert.That(enemy.Status.TakeDamage(8), Is.EqualTo(8));
    }
}
