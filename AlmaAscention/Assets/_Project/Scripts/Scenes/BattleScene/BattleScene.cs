using System.Collections.Generic;
using UnityEngine;
using TMPro;
using CNF.Data;
using CNF.AbilitySystem;
using AlmaAscention.Combat;

public sealed class BattleScene : MonoBehaviour
{
    [SerializeField] private PlayerCharacter playerPrefab;
    [SerializeField] private UnityEngine.UI.Image playerPortrait;
    [SerializeField] private Sprite enemyArt;
    [SerializeField] private UnityEngine.UI.Image enemyPortrait;
    [SerializeField] private CardDataSO[] startingCards;
    public BattleFlow Flow { get; private set; }
    public StatusController Enemy { get; private set; }
    private MonsterDataSO monster;
    [SerializeField] private TMP_Text header;
    [SerializeField] private TMP_Text playerInfo;
    [SerializeField] private TMP_Text enemyInfo;
    [SerializeField] private TMP_Text message;
    [SerializeField] private TMP_Text piles;
    [SerializeField] private UnityEngine.UI.Button endTurn;
    [SerializeField] private UnityEngine.UI.Button skipBattle;
    [SerializeField] private CardHandUI cardUI;
    [SerializeField] private AscentRouteUI route;
    private AscentRun run;
    private AscentCheckpoint encounterEntrance;
    private bool leaving;
    private GameObject encounterRoot;
    [SerializeField] private RectTransform battleHud;
    [SerializeField] private bool useSideViewWorldStage = true;
    [SerializeField] private BattleStagePresenter stagePresenter;
    [SerializeField] private BattleCameraRig cameraRig;
    private UnityEngine.UI.Image uiBackgroundImage;
    private readonly List<CardInstance> visibleCards = new();
    private string log = "손패의 카드를 위쪽 전투 영역으로 드래그해 사용하세요.";

#if UNITY_EDITOR
    [Tooltip("에디터에서 전투 노드에 진입할 때 상대를 교체합니다. 보상 및 진행은 원래 노드를 따릅니다.")]
    [SerializeField] private MonsterDataSO testOpponent;
#endif

    private void Start()
    {
        cardUI.Initialize(this);
        endTurn.onClick.AddListener(() => Flow?.TryEndPlayerTurn());
        skipBattle.gameObject.SetActive(Debug.isDebugBuild);
        skipBattle.onClick.AddListener(() => Flow?.SkipBattleForDevelopment());
        run = AscentSave.TakeContinue();
        bool fresh = run == null && !AscentSave.TryLoad(out run);
        if (fresh) run = new AscentRun(startingCards, new System.Random());
        run.CheckpointChanged += SaveCheckpoint;
        if (fresh) SaveCheckpoint();
        EnsureBattlePresentation();
        ShowBattle(false);
        route.Initialize(run, StartEncounter);
    }

    private void EnsureBattlePresentation()
    {
        if (uiBackgroundImage == null && battleHud != null && battleHud.transform.parent != null)
        {
            var bgTransform = battleHud.transform.parent.Find("Background");
            if (bgTransform != null)
                uiBackgroundImage = bgTransform.GetComponent<UnityEngine.UI.Image>();
        }

        if (!useSideViewWorldStage) return;

        if (stagePresenter == null)
            stagePresenter = FindAnyObjectByType<BattleStagePresenter>();
        if (stagePresenter == null)
            stagePresenter = new GameObject("BattleStagePresenter").AddComponent<BattleStagePresenter>();

        if (cameraRig == null)
            cameraRig = FindAnyObjectByType<BattleCameraRig>();
        if (cameraRig == null)
            cameraRig = new GameObject("BattleCameraRig").AddComponent<BattleCameraRig>();
    }

    internal bool CanSaveAndReturnToTitle => !leaving && run != null &&
        (run.State == AscentState.Choosing || run.State == AscentState.InNode);

    internal bool TrySaveBeforeLeaving()
    {
        if (!CanSaveAndReturnToTitle) return false;
        bool saved = AscentSave.TrySave(encounterEntrance ?? run.CaptureCheckpoint());
        route.SaveFailed = !saved;
        leaving = saved;
        return saved;
    }

    private void SaveCheckpoint()
    {
        if (leaving) return;
        route.SaveFailed = !AscentSave.TrySave(run);
    }

    internal void CancelCardDrag() => cardUI.CancelDrag();

    private void StartEncounter(MonsterDataSO encounter)
    {
        bool isBoss = run.Current.Type == RouteNodeType.Boss;
        ETransitionEffectType effectType = isBoss
            ? ETransitionEffectType.BossBattleStart
            : ETransitionEffectType.BattleStart;

        StageTransitionPlayer.Play(
            effectType,
            onMidpoint: () => BeginEncounterImmediate(encounter),
            zoomTarget: battleHud);
    }

    private void BeginEncounterImmediate(MonsterDataSO encounter)
    {
        if (leaving || encounter == null) return;

        route.gameObject.SetActive(false);
        encounterEntrance = run.CaptureCheckpoint();
        encounterRoot = new GameObject("Encounter");
        encounterRoot.transform.SetParent(transform);
        var player = Instantiate(playerPrefab, encounterRoot.transform);
        player.name = "PlayerCharacter";
        player.PrepareForBattle(run.HP, run.MaxHP);
        playerPortrait.sprite = player.Portrait;
        playerPortrait.enabled = playerPortrait.sprite != null;
        monster = encounter;
#if UNITY_EDITOR
        if (testOpponent != null) monster = testOpponent;
#endif
        enemyPortrait.sprite = monster.PortraitOrSprite != null ? monster.PortraitOrSprite : enemyArt;
        enemyPortrait.enabled = enemyPortrait.sprite != null;
        Enemy = NewCombatant(monster.MonsterName, 1);
        var encounterRandom = new System.Random(run.EncounterSeed);
        Enemy.InitializeFromMonsterData(monster, encounterRandom);
        var executor = encounterRoot.AddComponent<CardExecutor>();
        Flow = encounterRoot.AddComponent<BattleFlow>();
        Flow.Setup(player.Status, run.Deck, new List<(MonsterDataSO, StatusController)> { (monster, Enemy) },
            executor, encounterRandom.Next(), 5, run.Relics, run.Potions);
        Flow.OnLogMessage += OnLog;
        Flow.OnBattleEnded += FinishEncounter;
        Flow.OnStateChanged += HandleBattleStateChanged;
        executor.OnBeforeCardPlayed += HandleBeforeCardPlayed;
        CombatEvents.OnDamageTaken -= HandleDamageTaken;
        CombatEvents.OnDamageTaken += HandleDamageTaken;

        if (useSideViewWorldStage)
        {
            EnsureBattlePresentation();
            bool isBoss = run.Current.Type == RouteNodeType.Boss;
            Sprite enemySprite = monster.PortraitOrSprite != null ? monster.PortraitOrSprite : enemyArt;
            stagePresenter.ShowEncounterStage(
                player.Portrait,
                enemySprite,
                isBoss,
                uiBackgroundImage,
                playerPortrait,
                enemyPortrait);
            cameraRig.BindStage(stagePresenter, isBoss, header != null ? header.font : null);
        }

        ShowBattle(true);
        Flow.StartBattle();
        if (Flow != null) Refresh();
    }

    private StatusController NewCombatant(string objectName, int team)
    {
        var status = new GameObject(objectName).AddComponent<StatusController>();
        status.transform.SetParent(encounterRoot.transform);
        status.TeamID = team;
        return status;
    }

    private void FinishEncounter(bool won)
    {
        if (leaving) return;
        encounterEntrance = null;
        int prevStage = run.Stage;
        int prevStep = run.Step;
        string outcome = won ? $"{monster.MonsterName} 격파 · 골드 +{run.Current.VictoryGold}" : "전투에서 패배했습니다.";
        run.FinishBattle(won, Flow.Player.CurrentHP, Flow.Player.MaxHP);

        var finishedFlow = Flow;
        var finishedRoot = encounterRoot;
        finishedFlow.OnBattleEnded -= FinishEncounter;
        finishedFlow.OnLogMessage -= OnLog;
        finishedFlow.OnStateChanged -= HandleBattleStateChanged;
        if (finishedFlow.CardExecutor != null)
            finishedFlow.CardExecutor.OnBeforeCardPlayed -= HandleBeforeCardPlayed;
        CombatEvents.OnDamageTaken -= HandleDamageTaken;
        Flow = null;
        Enemy = null;
        encounterRoot = null;
        monster = null;
        cardUI.CancelDrag();

        bool needsAdvanceTransition = !run.RewardPending &&
            run.State != AscentState.Cleared && run.State != AscentState.Defeated &&
            (run.Stage > prevStage || run.Step > prevStep);

        StageTransitionPlayer.Play(
            ETransitionEffectType.BattleEnd,
            onMidpoint: () =>
            {
                if (finishedRoot != null) Destroy(finishedRoot);
                stagePresenter?.HideEncounterStage();
                cameraRig?.EndEncounter();
                ShowBattle(false);
                if (leaving) return;
                if (run.RewardPending) route.ShowReward(outcome);
                else if (!needsAdvanceTransition) route.ShowProgress(outcome);
            },
            onComplete: () =>
            {
                if (!leaving && needsAdvanceTransition)
                    route.ShowProgressAfterAdvance(prevStage, prevStep, outcome);
            });
    }

    private void ShowBattle(bool visible)
    {
        battleHud.gameObject.SetActive(visible);
        cardUI.gameObject.SetActive(visible);
    }
    private void HandleBattleStateChanged(EBattleState state)
    {
        if (cameraRig == null) return;
        if (state == EBattleState.EnemyTurn)
            cameraRig.PlayEnemyTurnFocus();
        else if (state == EBattleState.PlayerTurn)
            cameraRig.ReturnToSideView();
    }

    private void HandleBeforeCardPlayed(CardInstance card, CombatContext ctx)
    {
        stagePresenter?.PlayPlayerActionLunge();
        bool isAttack = card?.Data != null && card.Data.CardType == ECardType.Attack;
        cameraRig?.PlayPlayerCardCinematic(isAttack);
    }

    private void HandleDamageTaken(StatusController target, StatusController attacker, int blocked, int lostHp)
    {
        if (target == null || Flow == null) return;

        if (target == Enemy)
        {
            stagePresenter?.PlayMonsterHitRecoil();
        }
        else if (target == Flow.Player)
        {
            if (attacker != null && attacker != Flow.Player)
                stagePresenter?.PlayMonsterActionLunge();
            stagePresenter?.PlayPlayerHitRecoil();
        }
    }

    private void OnLog(string value) => log=value;
    private void Update()
    {
        if (Flow == null) return;
        var keyboard = UnityEngine.InputSystem.Keyboard.current;
        if (keyboard != null && keyboard.tabKey.wasPressedThisFrame && Flow.CanEndTurn && !cardUI.IsDragging)
            SelectNextTarget();
        Refresh();
    }

    public void SelectNextTarget()
    {
        if (Flow == null) return;
        var enemies = Flow.Enemies;
        int current = 0;
        while (current < enemies.Count && enemies[current].Status != Enemy) current++;
        for (int offset = 1; offset <= enemies.Count; offset++)
        {
            var next = enemies[(current + offset) % enemies.Count];
            if (!next.Status.IsAlive) continue;
            Enemy = next.Status;
            enemyPortrait.sprite = next.Data.PortraitOrSprite ?? enemyArt;
            if (useSideViewWorldStage) stagePresenter?.ShowTarget(enemyPortrait.sprite);
            enemyPortrait.enabled = !useSideViewWorldStage && enemyPortrait.sprite != null;
            return;
        }
    }
    private void OnDestroy()
    {
        CombatEvents.OnDamageTaken -= HandleDamageTaken;
        if (run != null) run.CheckpointChanged -= SaveCheckpoint;
        if (Flow != null)
        {
            Flow.OnLogMessage -= OnLog;
            Flow.OnBattleEnded -= FinishEncounter;
            Flow.OnStateChanged -= HandleBattleStateChanged;
            if (Flow.CardExecutor != null)
                Flow.CardExecutor.OnBeforeCardPlayed -= HandleBeforeCardPlayed;
        }
    }

    public bool PlayCard(int index)
    {
        if(Flow==null || Flow.CardExecutor.IsBusy || index<0 || index>=visibleCards.Count) return false;
        return PlayCard(visibleCards[index]);
    }
    public bool PlayCard(CardInstance card)
    {
        if (cardUI == null || !cardUI.CanUse(card)) return false;
        if(!Flow.CardExecutor.CanPlayCard(card,new CombatContext {Caster=Flow.Player,PrimaryTarget=Enemy},out string reason)) {log=reason;return false;}
        return Flow.TryPlayCard(card,Enemy);
    }
    private void Refresh()
    {
        string type = run.Current.Type == RouteNodeType.Boss ? "보스 전투" : "일반 전투";
        header.text=$"스테이지 {run.Stage} · {run.Step}단계     /     {type}     /     {Flow.RoundNumber}턴";
        playerInfo.text=$"플레이어\nHP {Flow.Player.CurrentHP} / {Flow.Player.MaxHP}     방어 {Flow.Player.Block}\n마나 {Flow.Player.CurrentMana} / {Flow.Player.MaxMana}";
        if (Enemy == null || !Enemy.IsAlive || !Enemy.gameObject.activeInHierarchy) SelectNextTarget();
        var runtime = Enemy.GetComponent<EnemyRuntime>();
        string intent = runtime.CurrentIntent?.PatternName ?? "행동 없음";
        if (runtime.GetPreviewDamagePerHit() > 0)
        {
            intent += $" · 공격 {runtime.GetPreviewDamagePerHit()}";
            if (runtime.GetPreviewHitCount() > 1) intent += $" × {runtime.GetPreviewHitCount()}";
        }
        if (runtime.GetPreviewBlock() > 0) intent += $" · 방어 +{runtime.GetPreviewBlock()}";
        string phase = runtime.CurrentPhase?.PhaseName;
        foreach (var mechanic in runtime.Mechanics)
            if (!string.IsNullOrEmpty(mechanic.Description)) intent += $" · {mechanic.Description}";
        string targetHint = Flow.LivingCount > 1 ? $" [Tab 대상 변경 · {Flow.LivingCount}명]" : "";
        enemyInfo.text = runtime.Data.MonsterName + targetHint +
            (string.IsNullOrEmpty(phase) || phase == runtime.Data.MonsterName ? "" : $" · {phase}") +
            $"\nHP {Enemy.CurrentHP} / {Enemy.MaxHP}     방어 {Enemy.Block}\n다음 행동 · {intent}";
        message.text = route.SaveFailed ? AscentRouteUI.SaveFailureMessage : log;
        piles.text=$"뽑을 카드 {Flow.DeckManager.DrawPile.Count}     버린 카드 {Flow.DeckManager.DiscardPile.Count}     소멸 {Flow.DeckManager.ExhaustPile.Count}";
        visibleCards.Clear();visibleCards.AddRange(Flow.DeckManager.HandCards);
        var ctx = Flow.BuildContext(Enemy);
        cardUI.Refresh(ctx);
        endTurn.interactable = Flow.CanEndTurn && !cardUI.IsDragging && !StageTransitionPlayer.IsPlaying;
    }
}
