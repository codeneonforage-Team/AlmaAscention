using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// 기획된 7종 화면 전환 연출(층 이동, 전투 시작/종료 커튼, 이벤트 충돌, 휴식 텐트/모닥불, 보스 돌입, 다음 장 정면 계단)을
/// 최상위 Overlay Canvas에서 재생하는 전용 연출 플레이어.
/// • 아트 스프라이트가 없어도 즉시 동작하는 프로시저럴 UI 비주얼을 내장하며,
///   Resources/GameData/TransitionVisualConfig 에셋에 스프라이트/효과음을 넣으면 자동 교체됩니다.
/// </summary>
public sealed class StageTransitionPlayer : MonoBehaviour
{
    private const string ConfigResourcePath = "GameData/TransitionVisualConfig";
    private const float ReferenceWidth = 1920f;
    private const float ReferenceHeight = 1080f;

    private static StageTransitionPlayer _instance;
    private static Sprite _circleSprite;
    private static Sprite _triangleSprite;

    public static bool IsPlaying { get; private set; }

    private Canvas _canvas;
    private RectTransform _root;
    private Image _raycastBlocker;
    private RectTransform _effectLayer;
    private TransitionVisualConfigSO _config;
    private Coroutine _activeRoutine;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        _instance = null;
        _circleSprite = null;
        _triangleSprite = null;
        IsPlaying = false;
    }

    private static StageTransitionPlayer EnsureInstance()
    {
        if (_instance != null) return _instance;

        var host = new GameObject("@StageTransitionPlayer");
        DontDestroyOnLoad(host);
        _instance = host.AddComponent<StageTransitionPlayer>();
        _instance.InitializeOverlay();
        return _instance;
    }

    private void InitializeOverlay()
    {
        _config = Resources.Load<TransitionVisualConfigSO>(ConfigResourcePath);

        _canvas = gameObject.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 32750; // SceneFadeTransition(32760) 바로 아래

        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(ReferenceWidth, ReferenceHeight);
        scaler.matchWidthOrHeight = 0.5f;

        gameObject.AddComponent<GraphicRaycaster>();
        _root = (RectTransform)transform;

        var blockerGo = new GameObject("RaycastBlocker", typeof(RectTransform), typeof(Image));
        blockerGo.transform.SetParent(_root, false);
        Stretch((RectTransform)blockerGo.transform);
        _raycastBlocker = blockerGo.GetComponent<Image>();
        _raycastBlocker.color = Color.clear;
        _raycastBlocker.raycastTarget = false;

        var layerGo = new GameObject("EffectLayer", typeof(RectTransform));
        layerGo.transform.SetParent(_root, false);
        _effectLayer = (RectTransform)layerGo.transform;
        Stretch(_effectLayer);

        SceneManager.sceneUnloaded += HandleSceneUnloaded;
    }

    private void OnDestroy()
    {
        SceneManager.sceneUnloaded -= HandleSceneUnloaded;
        if (_instance == this)
        {
            _instance = null;
            IsPlaying = false;
        }
    }

    private void HandleSceneUnloaded(Scene scene)
    {
        CancelActiveTransition();
    }

    public static void CancelActiveTransition()
    {
        if (_instance == null) return;
        if (_instance._activeRoutine != null)
        {
            _instance.StopCoroutine(_instance._activeRoutine);
            _instance._activeRoutine = null;
        }
        _instance.ClearEffectLayer();
        if (_instance._raycastBlocker != null)
            _instance._raycastBlocker.raycastTarget = false;
        IsPlaying = false;
    }

    /// <summary>
    /// 지정한 연출을 재생합니다.
    /// onMidpoint는 화면이 가려지거나 절정에 도달한 시점에 1회 호출되어 뒤의 UI/전투 화면을 전환합니다.
    /// </summary>
    public static void Play(
        ETransitionEffectType type,
        Action onMidpoint = null,
        Action onComplete = null,
        RectTransform zoomTarget = null,
        TMP_FontAsset fontOverride = null)
    {
        if (!Application.isPlaying)
        {
            onMidpoint?.Invoke();
            onComplete?.Invoke();
            return;
        }

        StageTransitionPlayer player = EnsureInstance();
        if (player._activeRoutine != null)
        {
            player.StopCoroutine(player._activeRoutine);
            player.ClearEffectLayer();
        }

        player._activeRoutine = player.StartCoroutine(
            player.RunTransitionRoutine(type, onMidpoint, onComplete, zoomTarget, fontOverride));
    }

    private IEnumerator RunTransitionRoutine(
        ETransitionEffectType type,
        Action onMidpoint,
        Action onComplete,
        RectTransform zoomTarget,
        TMP_FontAsset fontOverride)
    {
        IsPlaying = true;
        _raycastBlocker.raycastTarget = true;
        ClearEffectLayer();

        float speedScale = _config != null ? Mathf.Max(0.25f, _config.DurationScale) : 1f;
        bool midpointInvoked = false;
        Action invokeMidpointOnce = () =>
        {
            if (midpointInvoked) return;
            midpointInvoked = true;
            onMidpoint?.Invoke();
        };

        switch (type)
        {
            case ETransitionEffectType.FloorAscend:
                PlaySfx(_config != null ? _config.FloorAscendSFX : null);
                yield return PlayFloorAscendRoutine(speedScale, invokeMidpointOnce);
                break;

            case ETransitionEffectType.BattleStart:
                PlaySfx(_config != null ? _config.CurtainOpenSFX : null);
                yield return PlayBattleStartCurtainRoutine(speedScale, invokeMidpointOnce, zoomTarget);
                break;

            case ETransitionEffectType.EventStart:
                yield return PlayEventStartCollideRoutine(speedScale, invokeMidpointOnce, fontOverride);
                break;

            case ETransitionEffectType.RestStart:
                PlaySfx(_config != null ? _config.RestCampfireSFX : null);
                yield return PlayRestStartCampfireRoutine(speedScale, invokeMidpointOnce);
                break;

            case ETransitionEffectType.BossBattleStart:
                yield return PlayBossBattleStartRoutine(speedScale, invokeMidpointOnce, zoomTarget);
                break;

            case ETransitionEffectType.BattleEnd:
                PlaySfx(_config != null ? _config.CurtainCloseSFX : null);
                yield return PlayBattleEndCurtainCloseRoutine(speedScale, invokeMidpointOnce);
                break;

            case ETransitionEffectType.NextChapter:
                PlaySfx(_config != null ? _config.NextChapterSFX : null);
                yield return PlayNextChapterFrontStairsRoutine(speedScale, invokeMidpointOnce);
                break;
        }

        invokeMidpointOnce();
        if (zoomTarget != null)
            zoomTarget.localScale = Vector3.one;

        ClearEffectLayer();
        _raycastBlocker.raycastTarget = false;
        _activeRoutine = null;
        IsPlaying = false;
        onComplete?.Invoke();
    }

    // =========================================================================
    // 1. 층 이동 연출: 옆면 계단이 내려가며 올라가는 느낌
    // =========================================================================
    private IEnumerator PlayFloorAscendRoutine(float scale, Action onMidpoint)
    {
        var group = CreateGroup("FloorAscendRoot");
        var bg = CreateFullScreenImage(group.transform, "Backdrop", new Color(0.04f, 0.03f, 0.08f, 1f));

        var stairsContainer = CreateRect(group.transform, "SideStairsContainer", Vector2.zero, new Vector2(2400f, 1600f));
        const int stepCount = 14;
        const float stepW = 240f;
        const float stepH = 115f;

        if (_config != null && _config.SideStairsSprite != null)
        {
            for (int i = 0; i < 3; i++)
            {
                var img = CreateImage(stairsContainer, "StairTile" + i,
                    new Vector2((i - 1) * 900f, (i - 1) * 520f),
                    new Vector2(1100f, 700f), Color.white, _config.SideStairsSprite);
                img.preserveAspect = true;
            }
        }
        else
        {
            // 옆에서 본 석조 계단 (우상단 -> 좌하단으로 계단식 배치)
            for (int i = 0; i < stepCount; i++)
            {
                float x = (i - 5) * (stepW * 0.78f);
                float y = (i - 5) * stepH;
                var block = CreateRect(stairsContainer, "Step_" + i, new Vector2(x, y), new Vector2(stepW + 40f, 460f));
                var body = CreateImage(block, "Riser", new Vector2(0f, -210f), new Vector2(stepW + 40f, 440f),
                    i % 2 == 0 ? new Color(0.18f, 0.15f, 0.27f, 1f) : new Color(0.15f, 0.12f, 0.23f, 1f));
                body.raycastTarget = false;
                // 계단 윗면 하이라이트
                CreateImage(block, "Tread", new Vector2(0f, 8f), new Vector2(stepW + 48f, 20f),
                    new Color(0.55f, 0.48f, 0.78f, 0.92f));
                // 계단 모서리 그림자
                CreateImage(block, "Edge", new Vector2(-(stepW * 0.5f + 16f), -210f), new Vector2(12f, 440f),
                    new Color(0.08f, 0.06f, 0.14f, 0.85f));
            }
        }

        // 계단을 올라가는 느낌을 강조하는 대각선 상승 스피드라인
        var speedLines = new RectTransform[6];
        for (int i = 0; i < speedLines.Length; i++)
        {
            var line = CreateImage(group.transform, "SpeedLine_" + i,
                new Vector2(-600f + i * 260f, -220f + (i % 3) * 210f),
                new Vector2(260f, 4f), new Color(0.72f, 0.65f, 1f, 0.35f));
            line.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 30f);
            speedLines[i] = line.rectTransform;
        }

        float totalDuration = 0.90f * scale;
        float fadeInEnd = 0.18f * scale;
        float midpointTime = 0.50f * scale;
        float fadeOutStart = 0.68f * scale;
        bool switched = false;

        for (float t = 0f; t < totalDuration; t += Time.unscaledDeltaTime)
        {
            float p = Mathf.Clamp01(t / totalDuration);

            // 페이드 인 / 아웃
            if (t < fadeInEnd)
                group.alpha = Mathf.Clamp01(t / fadeInEnd);
            else if (t > fadeOutStart)
                group.alpha = 1f - Mathf.Clamp01((t - fadeOutStart) / (totalDuration - fadeOutStart));
            else
                group.alpha = 1f;

            // 계단 전체가 우상단 -> 좌하단으로 내려감 + 3회 발걸음 바운스
            float scroll = EaseInOutQuad(p);
            float stepBob = Mathf.Abs(Mathf.Sin(p * Mathf.PI * 3.5f)) * 22f;
            stairsContainer.anchoredPosition = new Vector2(
                Mathf.Lerp(260f, -420f, scroll),
                Mathf.Lerp(150f, -260f, scroll) - stepBob);

            for (int i = 0; i < speedLines.Length; i++)
            {
                float offset = (p * 950f + i * 180f) % 1200f;
                speedLines[i].anchoredPosition = new Vector2(500f - offset, 300f - offset * 0.58f);
            }

            if (!switched && t >= midpointTime)
            {
                switched = true;
                onMidpoint?.Invoke();
            }

            yield return null;
        }

        bg.color = Color.clear;
    }

    // =========================================================================
    // 2. 일반 전투 시작 연출: 연극 커튼 좌우 개방 + 그 속으로 줌인
    // =========================================================================
    private IEnumerator PlayBattleStartCurtainRoutine(float scale, Action onMidpoint, RectTransform zoomTarget)
    {
        var group = CreateGroup("BattleStartCurtainRoot");
        BuildTheaterCurtains(group.transform,
            new Color(0.46f, 0.06f, 0.11f, 1f),
            new Color(0.32f, 0.03f, 0.07f, 1f),
            new Color(0.86f, 0.69f, 0.28f, 1f),
            out RectTransform leftCurtain, out RectTransform rightCurtain, out RectTransform valance);

        // Phase 1: 커튼이 빠르게 닫히며 화면 전환 준비
        float closeDur = 0.20f * scale;
        valance.anchoredPosition = new Vector2(0f, 640f);
        for (float t = 0f; t < closeDur; t += Time.unscaledDeltaTime)
        {
            float p = EaseOutCubic(Mathf.Clamp01(t / closeDur));
            leftCurtain.anchoredPosition = new Vector2(Mathf.Lerp(-1040f, -480f, p), 0f);
            rightCurtain.anchoredPosition = new Vector2(Mathf.Lerp(1040f, 480f, p), 0f);
            valance.anchoredPosition = new Vector2(0f, Mathf.Lerp(640f, 510f, p));
            yield return null;
        }

        leftCurtain.anchoredPosition = new Vector2(-480f, 0f);
        rightCurtain.anchoredPosition = new Vector2(480f, 0f);
        valance.anchoredPosition = new Vector2(0f, 510f);

        // 닫힌 커튼 뒤에서 전투 화면 활성화
        onMidpoint?.Invoke();
        if (zoomTarget != null)
            zoomTarget.localScale = Vector3.one * 0.88f;

        yield return WaitUnscaled(0.06f * scale);

        // Phase 2: 좌우 커튼 활짝 열리며 전투 화면으로 줌인!
        float openDur = 0.56f * scale;
        for (float t = 0f; t < openDur; t += Time.unscaledDeltaTime)
        {
            float p = Mathf.Clamp01(t / openDur);
            float ease = EaseOutCubic(p);

            leftCurtain.anchoredPosition = new Vector2(Mathf.Lerp(-480f, -1120f, ease), 0f);
            rightCurtain.anchoredPosition = new Vector2(Mathf.Lerp(480f, 1120f, ease), 0f);
            leftCurtain.localScale = new Vector3(Mathf.Lerp(1f, 0.82f, ease), 1f, 1f);
            rightCurtain.localScale = new Vector3(Mathf.Lerp(1f, 0.82f, ease), 1f, 1f);
            valance.anchoredPosition = new Vector2(0f, Mathf.Lerp(510f, 660f, ease));

            if (zoomTarget != null)
            {
                // 0.88 -> 1.035 (줌인 느낌) -> 1.00 안착
                float s = p < 0.72f
                    ? Mathf.Lerp(0.88f, 1.035f, EaseOutCubic(p / 0.72f))
                    : Mathf.Lerp(1.035f, 1f, EaseOutQuad((p - 0.72f) / 0.28f));
                zoomTarget.localScale = Vector3.one * s;
            }

            if (p > 0.75f)
                group.alpha = 1f - (p - 0.75f) / 0.25f;

            yield return null;
        }

        if (zoomTarget != null)
            zoomTarget.localScale = Vector3.one;
    }

    // =========================================================================
    // 3. 이벤트 시작 연출: 화면에 ? 와 ! 이 띠용 튀어나와 중앙 충돌
    // =========================================================================
    private IEnumerator PlayEventStartCollideRoutine(float scale, Action onMidpoint, TMP_FontAsset fontOverride)
    {
        var group = CreateGroup("EventStartRoot");
        var bg = CreateFullScreenImage(group.transform, "Backdrop", new Color(0.05f, 0.03f, 0.11f, 0f));

        RectTransform qRect = BuildEventSymbol(group.transform, "QuestionMark", "?",
            new Vector2(-430f, 10f),
            new Color(1f, 0.84f, 0.24f, 1f),
            new Color(0.36f, 0.14f, 0.62f, 0.95f),
            _config != null ? _config.EventQuestionSprite : null,
            fontOverride);

        RectTransform eRect = BuildEventSymbol(group.transform, "ExclamationMark", "!",
            new Vector2(430f, 10f),
            new Color(1f, 0.36f, 0.32f, 1f),
            new Color(0.24f, 0.08f, 0.26f, 0.95f),
            _config != null ? _config.EventExclamationSprite : null,
            fontOverride);

        var impactRing = CreateImage(group.transform, "ImpactRing", Vector2.zero, new Vector2(120f, 120f),
            new Color(1f, 0.92f, 0.55f, 0f), GetCircleSprite());
        var flash = CreateFullScreenImage(group.transform, "Flash", new Color(1f, 0.96f, 0.82f, 0f));

        // 충돌 시 사방으로 튀는 임팩트 스파크 8개
        var sparks = new RectTransform[8];
        var sparkDirs = new Vector2[8];
        for (int i = 0; i < sparks.Length; i++)
        {
            float rad = (i * 45f + 22.5f) * Mathf.Deg2Rad;
            sparkDirs[i] = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            var sp = CreateImage(group.transform, "Spark_" + i, Vector2.zero, new Vector2(72f, 16f),
                new Color(1f, 0.86f, 0.36f, 0f));
            sp.rectTransform.localRotation = Quaternion.Euler(0f, 0f, i * 45f + 22.5f);
            sparks[i] = sp.rectTransform;
        }

        qRect.localScale = Vector3.zero;
        eRect.localScale = Vector3.zero;

        // Phase 1: ? 와 ! 이 띠용(EaseOutBack) 튀어나옴
        float popDur = 0.28f * scale;
        for (float t = 0f; t < popDur; t += Time.unscaledDeltaTime)
        {
            float p = Mathf.Clamp01(t / popDur);
            bg.color = new Color(0.05f, 0.03f, 0.11f, Mathf.Lerp(0f, 0.88f, p));
            float qPop = EaseOutBack(Mathf.Clamp01(p * 1.15f));
            float ePop = EaseOutBack(Mathf.Clamp01((p - 0.12f) / 0.88f));
            qRect.localScale = Vector3.one * qPop;
            eRect.localScale = Vector3.one * ePop;
            qRect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(26f, 10f, qPop));
            eRect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(-26f, -10f, ePop));
            yield return null;
        }

        // Phase 2: 살짝 뒤로 힘 모으기 (Anticipation)
        float pullDur = 0.12f * scale;
        for (float t = 0f; t < pullDur; t += Time.unscaledDeltaTime)
        {
            float p = EaseOutQuad(Mathf.Clamp01(t / pullDur));
            qRect.anchoredPosition = new Vector2(Mathf.Lerp(-430f, -510f, p), 10f);
            eRect.anchoredPosition = new Vector2(Mathf.Lerp(430f, 510f, p), 10f);
            qRect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(10f, 22f, p));
            eRect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(-10f, -22f, p));
            yield return null;
        }

        // Phase 3: 중앙으로 급가속 돌진 후 충돌!
        float dashDur = 0.13f * scale;
        for (float t = 0f; t < dashDur; t += Time.unscaledDeltaTime)
        {
            float p = pSq(Mathf.Clamp01(t / dashDur));
            qRect.anchoredPosition = new Vector2(Mathf.Lerp(-510f, -56f, p), 10f);
            eRect.anchoredPosition = new Vector2(Mathf.Lerp(510f, 56f, p), 10f);
            qRect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(22f, -14f, p));
            eRect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(-22f, 14f, p));
            yield return null;
        }

        // 충돌 순간!
        PlaySfx(_config != null ? _config.EventCollideSFX : null);
        onMidpoint?.Invoke();

        float impactDur = 0.42f * scale;
        for (float t = 0f; t < impactDur; t += Time.unscaledDeltaTime)
        {
            float p = Mathf.Clamp01(t / impactDur);
            float ease = EaseOutCubic(p);

            // 충돌 플래시 & 화면 흔들림
            flash.color = new Color(1f, 0.96f, 0.82f, Mathf.Lerp(0.85f, 0f, Mathf.Clamp01(p * 2.2f)));
            float shake = (1f - p) * 24f;
            ((RectTransform)group.transform).anchoredPosition = p < 0.45f
                ? new Vector2(Mathf.Sin(t * 90f) * shake, Mathf.Cos(t * 110f) * shake * 0.6f)
                : Vector2.zero;

            // 충돌 링 & 스파크 확산
            float ringSize = Mathf.Lerp(140f, 1180f, ease);
            impactRing.rectTransform.sizeDelta = new Vector2(ringSize, ringSize);
            impactRing.color = new Color(1f, 0.88f, 0.42f, Mathf.Lerp(0.75f, 0f, p));

            for (int i = 0; i < sparks.Length; i++)
            {
                sparks[i].anchoredPosition = sparkDirs[i] * Mathf.Lerp(40f, 440f, ease);
                var spImg = sparks[i].GetComponent<Image>();
                spImg.color = new Color(1f, 0.86f, 0.36f, 1f - p);
            }

            // ? 와 ! 이 반동으로 튕겨나며 페이드아웃
            qRect.anchoredPosition = new Vector2(Mathf.Lerp(-56f, -210f, ease), 10f + Mathf.Sin(p * Mathf.PI) * 55f);
            eRect.anchoredPosition = new Vector2(Mathf.Lerp(56f, 210f, ease), 10f + Mathf.Sin(p * Mathf.PI) * 55f);
            qRect.localScale = Vector3.one * Mathf.Lerp(1.25f, 0.85f, ease);
            eRect.localScale = Vector3.one * Mathf.Lerp(1.25f, 0.85f, ease);

            if (p > 0.45f)
                group.alpha = 1f - (p - 0.45f) / 0.55f;

            yield return null;
        }
    }

    // =========================================================================
    // 4. 휴식 시작 연출: 텐트가 펴지고 모닥불이 켜지는 연출
    // =========================================================================
    private IEnumerator PlayRestStartCampfireRoutine(float scale, Action onMidpoint)
    {
        var group = CreateGroup("RestStartRoot");
        CreateFullScreenImage(group.transform, "NightBackdrop", new Color(0.04f, 0.05f, 0.12f, 0.96f));

        // 바닥 그림자 & 모닥불 주황빛 확산 글로우
        CreateImage(group.transform, "GroundShadow", new Vector2(0f, -175f), new Vector2(880f, 130f),
            new Color(0.02f, 0.02f, 0.06f, 0.85f), GetCircleSprite());
        var warmGlow = CreateImage(group.transform, "WarmGlow", new Vector2(0f, -120f), new Vector2(220f, 220f),
            new Color(1f, 0.56f, 0.14f, 0f), GetCircleSprite());

        // 텐트 루트 (바닥 피벗으로 펼쳐지는 연출)
        var tentRoot = CreateRect(group.transform, "TentRoot", new Vector2(-110f, -165f), new Vector2(560f, 380f));
        tentRoot.pivot = new Vector2(0.5f, 0f);

        if (_config != null && _config.TentSprite != null)
        {
            var tentImg = CreateImage(tentRoot, "TentSprite", new Vector2(0f, 190f), new Vector2(560f, 380f),
                Color.white, _config.TentSprite);
            tentImg.preserveAspect = true;
        }
        else
        {
            // 삼각형 A프레임 텐트 (외벽 + 어두운 입구 + 중앙 지지대)
            CreateImage(tentRoot, "TentBody", new Vector2(0f, 185f), new Vector2(520f, 350f),
                new Color(0.32f, 0.46f, 0.44f, 1f), GetTriangleSprite());
            CreateImage(tentRoot, "TentHighlight", new Vector2(-24f, 185f), new Vector2(460f, 325f),
                new Color(0.42f, 0.58f, 0.54f, 0.55f), GetTriangleSprite());
            CreateImage(tentRoot, "TentDoor", new Vector2(25f, 110f), new Vector2(185f, 215f),
                new Color(0.09f, 0.10f, 0.15f, 1f), GetTriangleSprite());
            CreateImage(tentRoot, "TentPole", new Vector2(0f, 190f), new Vector2(10f, 365f),
                new Color(0.46f, 0.30f, 0.18f, 1f));
        }

        // 모닥불 루트 (텐트 오른쪽 앞)
        var fireRoot = CreateRect(group.transform, "CampfireRoot", new Vector2(195f, -165f), new Vector2(240f, 260f));
        fireRoot.pivot = new Vector2(0.5f, 0f);

        // 장작 2개 교차
        var log1 = CreateImage(fireRoot, "Log1", new Vector2(0f, 22f), new Vector2(150f, 24f), new Color(0.40f, 0.22f, 0.12f, 1f));
        log1.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 18f);
        var log2 = CreateImage(fireRoot, "Log2", new Vector2(0f, 22f), new Vector2(150f, 24f), new Color(0.34f, 0.18f, 0.09f, 1f));
        log2.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -18f);

        var flameGroup = CreateRect(fireRoot, "Flames", new Vector2(0f, 28f), new Vector2(160f, 200f));
        flameGroup.pivot = new Vector2(0.5f, 0f);
        Image flameOuter, flameMid, flameCore;

        if (_config != null && _config.CampfireSprite != null)
        {
            flameOuter = CreateImage(flameGroup, "CampfireSprite", new Vector2(0f, 90f), new Vector2(180f, 180f),
                Color.white, _config.CampfireSprite);
            flameOuter.preserveAspect = true;
            flameMid = null;
            flameCore = null;
        }
        else
        {
            flameOuter = CreateImage(flameGroup, "FlameOuter", new Vector2(0f, 78f), new Vector2(118f, 155f),
                new Color(0.96f, 0.34f, 0.10f, 0.96f), GetTriangleSprite());
            flameMid = CreateImage(flameGroup, "FlameMid", new Vector2(4f, 62f), new Vector2(82f, 118f),
                new Color(1f, 0.64f, 0.14f, 0.98f), GetTriangleSprite());
            flameCore = CreateImage(flameGroup, "FlameCore", new Vector2(-2f, 44f), new Vector2(44f, 70f),
                new Color(1f, 0.94f, 0.56f, 1f), GetTriangleSprite());
        }

        tentRoot.localScale = new Vector3(0.25f, 0.02f, 1f);
        fireRoot.localScale = Vector3.zero;
        flameGroup.localScale = Vector3.zero;

        // Phase 1: 페이드 인 + 텐트가 바닥에서 펴짐!
        float tentDur = 0.42f * scale;
        for (float t = 0f; t < tentDur; t += Time.unscaledDeltaTime)
        {
            float p = Mathf.Clamp01(t / tentDur);
            group.alpha = Mathf.Clamp01(p * 3f);
            float sx = Mathf.Lerp(0.25f, 1f, EaseOutBack(p));
            float sy = Mathf.Lerp(0.02f, 1f, EaseOutBack(Mathf.Clamp01((p - 0.08f) / 0.92f)));
            tentRoot.localScale = new Vector3(sx, Mathf.Max(0.02f, sy), 1f);

            if (p > 0.55f)
            {
                float logP = EaseOutBack((p - 0.55f) / 0.45f);
                fireRoot.localScale = Vector3.one * logP;
            }
            yield return null;
        }
        tentRoot.localScale = Vector3.one;
        fireRoot.localScale = Vector3.one;

        // Phase 2: 모닥불 점화 & 따뜻한 불꽃 일렁임
        float fireDur = 0.46f * scale;
        bool switched = false;
        for (float t = 0f; t < fireDur; t += Time.unscaledDeltaTime)
        {
            float p = Mathf.Clamp01(t / fireDur);
            float ignite = EaseOutBack(Mathf.Clamp01(p * 2.2f));
            float flickerX = 1f + Mathf.Sin(t * 34f) * 0.07f;
            float flickerY = 1f + Mathf.Cos(t * 42f) * 0.10f;
            flameGroup.localScale = new Vector3(ignite * flickerX, ignite * flickerY, 1f);

            float glowSize = Mathf.Lerp(260f, 1450f, EaseOutCubic(p));
            warmGlow.rectTransform.sizeDelta = new Vector2(glowSize, glowSize);
            warmGlow.color = new Color(1f, 0.58f, 0.16f, Mathf.Lerp(0f, 0.34f, Mathf.Min(1f, p * 2f)));

            if (flameMid != null)
                flameMid.rectTransform.anchoredPosition = new Vector2(Mathf.Sin(t * 28f) * 6f, 62f);
            if (flameCore != null)
                flameCore.rectTransform.anchoredPosition = new Vector2(Mathf.Cos(t * 36f) * 4f, 44f);

            if (!switched && p >= 0.60f)
            {
                switched = true;
                onMidpoint?.Invoke();
            }

            if (p > 0.65f)
                group.alpha = 1f - (p - 0.65f) / 0.35f;

            yield return null;
        }
    }

    // =========================================================================
    // 5. 챕터 보스 전투 돌입 연출: 커튼 열림 + 뿔 달린 보라색 머리 입 벌리고 입 속으로 줌인
    // =========================================================================
    private IEnumerator PlayBossBattleStartRoutine(float scale, Action onMidpoint, RectTransform zoomTarget)
    {
        var group = CreateGroup("BossBattleStartRoot");
        var abyssBg = CreateFullScreenImage(group.transform, "AbyssBackdrop", new Color(0.06f, 0.02f, 0.10f, 0f));

        // 뿔 달린 보라색 머리 (입 중앙을 (0, -30)으로 정렬하여 줌인 시 정확히 입 속으로 들어가게 배치)
        var bossRoot = CreateRect(group.transform, "BossHeadRoot", new Vector2(0f, 30f), new Vector2(900f, 900f));
        bossRoot.pivot = new Vector2(0.5f, 0.44f);

        // 입 속 어둠 심연 (턱이 열릴 때 드러나는 공간)
        var mouthAbyss = CreateImage(bossRoot, "MouthAbyss", new Vector2(0f, -45f), new Vector2(360f, 80f),
            new Color(0.03f, 0.01f, 0.05f, 1f), GetCircleSprite());
        var mouthRim = CreateImage(bossRoot, "MouthRim", new Vector2(0f, -45f), new Vector2(390f, 95f),
            new Color(0.55f, 0.12f, 0.72f, 0.65f), GetCircleSprite());
        mouthRim.transform.SetAsFirstSibling();

        RectTransform upperHead;
        RectTransform lowerJaw;
        Image leftEye = null, rightEye = null;

        if (_config != null && _config.BossHeadUpperSprite != null)
        {
            var upImg = CreateImage(bossRoot, "UpperHeadSprite", new Vector2(0f, 110f), new Vector2(680f, 440f),
                Color.white, _config.BossHeadUpperSprite);
            upImg.preserveAspect = true;
            upperHead = upImg.rectTransform;

            if (_config.BossHeadJawSprite != null)
            {
                var jawImg = CreateImage(bossRoot, "LowerJawSprite", new Vector2(0f, -95f), new Vector2(560f, 260f),
                    Color.white, _config.BossHeadJawSprite);
                jawImg.preserveAspect = true;
                lowerJaw = jawImg.rectTransform;
            }
            else
            {
                lowerJaw = CreateRect(bossRoot, "LowerJawEmpty", new Vector2(0f, -95f), Vector2.zero);
            }
        }
        else
        {
            // 상단 두상 + 좌우 보라색 뿔 + 빛나는 눈 + 윗 송곳니
            upperHead = CreateRect(bossRoot, "UpperHead", new Vector2(0f, 95f), new Vector2(640f, 420f));

            // 왼쪽 뿔 (2단 굴곡)
            var leftHornBase = CreateImage(upperHead, "LeftHornBase", new Vector2(-235f, 130f), new Vector2(115f, 210f),
                new Color(0.24f, 0.09f, 0.38f, 1f), GetTriangleSprite());
            leftHornBase.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 34f);
            var leftHornTip = CreateImage(upperHead, "LeftHornTip", new Vector2(-285f, 255f), new Vector2(72f, 185f),
                new Color(0.42f, 0.16f, 0.64f, 1f), GetTriangleSprite());
            leftHornTip.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -10f);

            // 오른쪽 뿔 (2단 굴곡)
            var rightHornBase = CreateImage(upperHead, "RightHornBase", new Vector2(235f, 130f), new Vector2(115f, 210f),
                new Color(0.24f, 0.09f, 0.38f, 1f), GetTriangleSprite());
            rightHornBase.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -34f);
            var rightHornTip = CreateImage(upperHead, "RightHornTip", new Vector2(285f, 255f), new Vector2(72f, 185f),
                new Color(0.42f, 0.16f, 0.64f, 1f), GetTriangleSprite());
            rightHornTip.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 10f);

            // 보라색 머리 본체
            CreateImage(upperHead, "Cranium", new Vector2(0f, 35f), new Vector2(490f, 330f),
                new Color(0.36f, 0.14f, 0.56f, 1f), GetCircleSprite());
            CreateImage(upperHead, "BrowShadow", new Vector2(0f, -10f), new Vector2(440f, 140f),
                new Color(0.24f, 0.08f, 0.38f, 1f));

            // 찢어진 보스 눈 (발광)
            leftEye = CreateImage(upperHead, "LeftEye", new Vector2(-115f, 28f), new Vector2(96f, 34f),
                new Color(1f, 0.34f, 0.86f, 1f));
            leftEye.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -18f);
            rightEye = CreateImage(upperHead, "RightEye", new Vector2(115f, 28f), new Vector2(96f, 34f),
                new Color(1f, 0.34f, 0.86f, 1f));
            rightEye.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 18f);

            // 윗 송곳니 4개
            for (int i = 0; i < 4; i++)
            {
                float fx = -135f + i * 90f;
                float fh = (i == 0 || i == 3) ? 74f : 52f;
                var fang = CreateImage(upperHead, "UpperFang_" + i, new Vector2(fx, -96f), new Vector2(42f, fh),
                    new Color(0.95f, 0.90f, 1f, 1f), GetTriangleSprite());
                fang.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 180f);
            }

            // 아랫턱 (입을 크게 벌릴 때 아래로 떨어짐)
            lowerJaw = CreateRect(bossRoot, "LowerJaw", new Vector2(0f, -85f), new Vector2(440f, 180f));
            CreateImage(lowerJaw, "JawBody", new Vector2(0f, -25f), new Vector2(400f, 130f),
                new Color(0.31f, 0.11f, 0.49f, 1f), GetCircleSprite());
            for (int i = 0; i < 4; i++)
            {
                float fx = -115f + i * 76f;
                float fh = (i == 0 || i == 3) ? 62f : 44f;
                CreateImage(lowerJaw, "LowerFang_" + i, new Vector2(fx, 48f), new Vector2(36f, fh),
                    new Color(0.92f, 0.86f, 1f, 1f), GetTriangleSprite());
            }
        }

        bossRoot.gameObject.SetActive(false);

        // 보스용 짙은 보라·적자색 연극 커튼 (머리 앞을 가림)
        BuildTheaterCurtains(group.transform,
            new Color(0.28f, 0.05f, 0.34f, 1f),
            new Color(0.16f, 0.02f, 0.22f, 1f),
            new Color(0.84f, 0.56f, 1f, 1f),
            out RectTransform leftCurtain, out RectTransform rightCurtain, out RectTransform valance);

        var blackout = CreateFullScreenImage(group.transform, "MouthBlackout", new Color(0.02f, 0.01f, 0.04f, 0f));

        // Phase 1: 커튼 닫힘
        float closeDur = 0.22f * scale;
        for (float t = 0f; t < closeDur; t += Time.unscaledDeltaTime)
        {
            float p = EaseOutCubic(Mathf.Clamp01(t / closeDur));
            leftCurtain.anchoredPosition = new Vector2(Mathf.Lerp(-1040f, -480f, p), 0f);
            rightCurtain.anchoredPosition = new Vector2(Mathf.Lerp(1040f, 480f, p), 0f);
            valance.anchoredPosition = new Vector2(0f, Mathf.Lerp(640f, 510f, p));
            yield return null;
        }

        abyssBg.color = new Color(0.06f, 0.02f, 0.10f, 1f);
        bossRoot.gameObject.SetActive(true);
        bossRoot.localScale = Vector3.one * 0.85f;
        PlaySfx(_config != null ? _config.CurtainOpenSFX : null);

        // Phase 2: 커튼이 좌우로 열리며 뿔 달린 보라색 머리 등장 & 입을 크게 벌림!
        float revealDur = 0.42f * scale;
        for (float t = 0f; t < revealDur; t += Time.unscaledDeltaTime)
        {
            float p = Mathf.Clamp01(t / revealDur);
            float ease = EaseOutCubic(p);

            leftCurtain.anchoredPosition = new Vector2(Mathf.Lerp(-480f, -1080f, ease), 0f);
            rightCurtain.anchoredPosition = new Vector2(Mathf.Lerp(480f, 1080f, ease), 0f);
            valance.anchoredPosition = new Vector2(0f, Mathf.Lerp(510f, 640f, ease));

            bossRoot.localScale = Vector3.one * Mathf.Lerp(0.85f, 1.05f, ease);
            lowerJaw.anchoredPosition = new Vector2(0f, Mathf.Lerp(-85f, -245f, ease));
            upperHead.anchoredPosition = new Vector2(0f, Mathf.Lerp(95f, 155f, ease));
            mouthAbyss.rectTransform.sizeDelta = new Vector2(Mathf.Lerp(360f, 460f, ease), Mathf.Lerp(80f, 380f, ease));
            mouthRim.rectTransform.sizeDelta = new Vector2(Mathf.Lerp(390f, 520f, ease), Mathf.Lerp(95f, 430f, ease));

            if (leftEye != null && rightEye != null)
            {
                Color eyeCol = Color.Lerp(new Color(1f, 0.34f, 0.86f, 1f), new Color(1f, 0.88f, 0.32f, 1f), p);
                leftEye.color = eyeCol;
                rightEye.color = eyeCol;
            }
            yield return null;
        }

        // Phase 3: 크게 벌린 입 속으로 급속 줌인!
        PlaySfx(_config != null ? _config.BossRoarZoomSFX : null);
        float zoomDur = 0.46f * scale;
        for (float t = 0f; t < zoomDur; t += Time.unscaledDeltaTime)
        {
            float p = Mathf.Clamp01(t / zoomDur);
            float accel = p * p * p;

            float zoom = Mathf.Lerp(1.05f, 9.5f, accel);
            bossRoot.localScale = Vector3.one * zoom;
            float shake = (1f - p) * 14f;
            bossRoot.anchoredPosition = new Vector2(
                Mathf.Sin(t * 75f) * shake,
                Mathf.Lerp(30f, 120f, accel) + Mathf.Cos(t * 85f) * shake);

            if (p > 0.55f)
                blackout.color = new Color(0.02f, 0.01f, 0.04f, (p - 0.55f) / 0.45f);

            yield return null;
        }

        blackout.color = new Color(0.02f, 0.01f, 0.04f, 1f);
        bossRoot.gameObject.SetActive(false);
        abyssBg.color = Color.clear;

        // 입 속 어둠 속에서 보스전 시작!
        onMidpoint?.Invoke();
        if (zoomTarget != null)
            zoomTarget.localScale = Vector3.one * 1.14f;

        // Phase 4: 어둠이 걷히며 보스전 화면 안착
        float settleDur = 0.30f * scale;
        for (float t = 0f; t < settleDur; t += Time.unscaledDeltaTime)
        {
            float p = EaseOutCubic(Mathf.Clamp01(t / settleDur));
            blackout.color = new Color(0.02f, 0.01f, 0.04f, 1f - p);
            if (zoomTarget != null)
                zoomTarget.localScale = Vector3.one * Mathf.Lerp(1.14f, 1f, p);
            yield return null;
        }

        if (zoomTarget != null)
            zoomTarget.localScale = Vector3.one;
    }

    // =========================================================================
    // 6. 전투 종료 연출: 열려 있던 좌우 커튼이 다시 닫힘
    // =========================================================================
    private IEnumerator PlayBattleEndCurtainCloseRoutine(float scale, Action onMidpoint)
    {
        var group = CreateGroup("BattleEndCurtainRoot");
        BuildTheaterCurtains(group.transform,
            new Color(0.46f, 0.06f, 0.11f, 1f),
            new Color(0.32f, 0.03f, 0.07f, 1f),
            new Color(0.86f, 0.69f, 0.28f, 1f),
            out RectTransform leftCurtain, out RectTransform rightCurtain, out RectTransform valance);

        // Phase 1: 열려 있던 좌우 커튼이 중앙으로 닫힘
        float closeDur = 0.42f * scale;
        for (float t = 0f; t < closeDur; t += Time.unscaledDeltaTime)
        {
            float p = EaseInOutCubic(Mathf.Clamp01(t / closeDur));
            leftCurtain.anchoredPosition = new Vector2(Mathf.Lerp(-1100f, -480f, p), 0f);
            rightCurtain.anchoredPosition = new Vector2(Mathf.Lerp(1100f, 480f, p), 0f);
            leftCurtain.localScale = new Vector3(Mathf.Lerp(0.84f, 1f, p), 1f, 1f);
            rightCurtain.localScale = new Vector3(Mathf.Lerp(0.84f, 1f, p), 1f, 1f);
            valance.anchoredPosition = new Vector2(0f, Mathf.Lerp(650f, 510f, p));
            yield return null;
        }

        leftCurtain.anchoredPosition = new Vector2(-480f, 0f);
        rightCurtain.anchoredPosition = new Vector2(480f, 0f);
        valance.anchoredPosition = new Vector2(0f, 510f);

        // 커튼이 완전히 닫힌 순간 전투 종료 ➔ 보상/경로 UI로 교체
        onMidpoint?.Invoke();
        yield return WaitUnscaled(0.10f * scale);

        // Phase 2: 닫힌 커튼이 부드럽게 사라지며 결과/보상 화면 공개
        float fadeOutDur = 0.28f * scale;
        for (float t = 0f; t < fadeOutDur; t += Time.unscaledDeltaTime)
        {
            float p = Mathf.Clamp01(t / fadeOutDur);
            group.alpha = 1f - EaseOutQuad(p);
            yield return null;
        }
    }

    // =========================================================================
    // 7. 다음 장 이동 연출: 정면에서 계단을 올라가는 원근 연출
    // =========================================================================
    private IEnumerator PlayNextChapterFrontStairsRoutine(float scale, Action onMidpoint)
    {
        var group = CreateGroup("NextChapterRoot");
        CreateFullScreenImage(group.transform, "CorridorBackdrop", new Color(0.04f, 0.03f, 0.09f, 1f));

        var viewRoot = CreateRect(group.transform, "PerspectiveView", Vector2.zero, new Vector2(ReferenceWidth, ReferenceHeight));

        // 상단 소실점의 밝은 빛의 문(다음 장 입구)
        var portalGlow = CreateImage(viewRoot, "PortalGlow", new Vector2(0f, 250f), new Vector2(360f, 440f),
            new Color(0.95f, 0.86f, 1f, 0.45f), GetCircleSprite());
        var portalArch = CreateImage(viewRoot, "PortalArch", new Vector2(0f, 240f), new Vector2(210f, 260f),
            new Color(1f, 0.96f, 0.85f, 0.92f), GetCircleSprite());

        // 좌우 원근 난간 벽
        var leftWall = CreateImage(viewRoot, "LeftBalustrade", new Vector2(-560f, -130f), new Vector2(420f, 1080f),
            new Color(0.11f, 0.09f, 0.18f, 1f));
        leftWall.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -24f);
        var rightWall = CreateImage(viewRoot, "RightBalustrade", new Vector2(560f, -130f), new Vector2(420f, 1080f),
            new Color(0.11f, 0.09f, 0.18f, 1f));
        rightWall.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 24f);

        const int frontStepCount = 10;
        var frontSteps = new RectTransform[frontStepCount];
        var frontTreads = new Image[frontStepCount];
        var stepOrder = new int[frontStepCount];
        var stepDepths = new float[frontStepCount];
        for (int i = 0; i < frontStepCount; i++) stepOrder[i] = i;

        if (_config != null && _config.FrontStairsSprite != null)
        {
            var img = CreateImage(viewRoot, "FrontStairsSprite", new Vector2(0f, -60f), new Vector2(1400f, 920f),
                Color.white, _config.FrontStairsSprite);
            img.preserveAspect = true;
            frontSteps[0] = img.rectTransform;
        }
        else
        {
            for (int i = 0; i < frontStepCount; i++)
            {
                var stepRect = CreateRect(viewRoot, "FrontStep_" + i, Vector2.zero, new Vector2(500f, 60f));
                CreateImage(stepRect, "Riser", new Vector2(0f, -14f), new Vector2(1f, 1f),
                    new Color(0.17f, 0.14f, 0.28f, 1f));
                var riserRect = stepRect.GetChild(0) as RectTransform;
                Stretch(riserRect);

                var tread = CreateImage(stepRect, "TreadTop", new Vector2(0f, 0f), new Vector2(1f, 14f),
                    new Color(0.62f, 0.54f, 0.88f, 0.95f));
                tread.rectTransform.anchorMin = new Vector2(0f, 1f);
                tread.rectTransform.anchorMax = new Vector2(1f, 1f);
                tread.rectTransform.pivot = new Vector2(0.5f, 1f);
                tread.rectTransform.offsetMin = new Vector2(0f, -14f);
                tread.rectTransform.offsetMax = Vector2.zero;

                frontSteps[i] = stepRect;
                frontTreads[i] = tread;
            }
        }

        var lightFlash = CreateFullScreenImage(group.transform, "ChapterLightFlash", new Color(1f, 0.97f, 0.90f, 0f));

        float totalDur = 1.15f * scale;
        float fadeInEnd = 0.20f * scale;
        float midpointTime = 0.78f * scale;
        bool switched = false;

        for (float t = 0f; t < totalDur; t += Time.unscaledDeltaTime)
        {
            float p = Mathf.Clamp01(t / totalDur);

            if (t < fadeInEnd)
                group.alpha = Mathf.Clamp01(t / fadeInEnd);
            else if (p > 0.78f)
                group.alpha = 1f - Mathf.Clamp01((p - 0.78f) / 0.22f);
            else
                group.alpha = 1f;

            // 정면으로 전진·상승하는 원근 줌 + 발걸음 바운스
            float climbBob = Mathf.Abs(Mathf.Sin(p * Mathf.PI * 5f)) * 18f;
            viewRoot.localScale = Vector3.one * Mathf.Lerp(1f, 1.32f, EaseInQuad(p));
            viewRoot.anchoredPosition = new Vector2(0f, Mathf.Lerp(-20f, 45f, p) - climbBob);

            float portalScale = Mathf.Lerp(1f, 1.85f, EaseInQuad(p));
            portalGlow.rectTransform.localScale = Vector3.one * portalScale;
            portalArch.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, 1.55f, EaseInQuad(p));

            if (_config == null || _config.FrontStairsSprite == null)
            {
                // 각 계단이 소실점(z=0)에서 전경(z=1)으로 원근 커지며 내려옴 -> 정면 계단을 올라가는 착시!
                for (int i = 0; i < frontStepCount; i++)
                {
                    float z = ((float)i / frontStepCount + p * 1.85f) % 1f;
                    stepDepths[i] = z;
                    float persp = z * z;
                    float y = Mathf.Lerp(155f, -560f, persp);
                    float w = Mathf.Lerp(230f, 1480f, persp);
                    float h = Mathf.Lerp(18f, 118f, persp);

                    frontSteps[i].anchoredPosition = new Vector2(0f, y);
                    frontSteps[i].sizeDelta = new Vector2(w, h);
                    frontTreads[i].color = Color.Lerp(
                        new Color(0.86f, 0.80f, 1f, 0.98f),
                        new Color(0.38f, 0.31f, 0.56f, 0.92f),
                        persp);
                }

                // 먼 계단부터 가까운 계단 순으로 정렬해 겹침 순서 보장
                Array.Sort(stepOrder, (a, b) => stepDepths[a].CompareTo(stepDepths[b]));
                for (int k = 0; k < frontStepCount; k++)
                    frontSteps[stepOrder[k]].SetSiblingIndex(4 + k);
            }

            // 정점 도달 시 밝은 빛으로 감싸며 다음 장으로 전환
            if (p > 0.56f && p <= 0.80f)
                lightFlash.color = new Color(1f, 0.97f, 0.90f, Mathf.Lerp(0f, 0.96f, (p - 0.56f) / 0.24f));
            else if (p > 0.80f)
                lightFlash.color = new Color(1f, 0.97f, 0.90f, 1f - (p - 0.80f) / 0.20f);

            if (!switched && t >= midpointTime)
            {
                switched = true;
                onMidpoint?.Invoke();
            }

            yield return null;
        }
    }

    // =========================================================================
    // 공통 UI 조립 & 이징 헬퍼
    // =========================================================================

    private void BuildTheaterCurtains(
        Transform parent,
        Color mainColor,
        Color foldColor,
        Color trimColor,
        out RectTransform leftCurtain,
        out RectTransform rightCurtain,
        out RectTransform valance)
    {
        leftCurtain = BuildHalfCurtain(parent, "LeftCurtain", isRight: false, mainColor, foldColor, trimColor,
            _config != null ? _config.LeftCurtainSprite : null);
        rightCurtain = BuildHalfCurtain(parent, "RightCurtain", isRight: true, mainColor, foldColor, trimColor,
            _config != null ? _config.RightCurtainSprite : null);

        valance = CreateRect(parent, "Valance", new Vector2(0f, 510f), new Vector2(2040f, 160f));
        if (_config != null && _config.CurtainValanceSprite != null)
        {
            CreateImage(valance, "ValanceImg", Vector2.zero, new Vector2(2040f, 160f), Color.white, _config.CurtainValanceSprite);
        }
        else
        {
            CreateImage(valance, "ValanceBody", Vector2.zero, new Vector2(2040f, 140f), foldColor);
            CreateImage(valance, "ValanceTrim", new Vector2(0f, -66f), new Vector2(2040f, 14f), trimColor);
        }
    }

    private RectTransform BuildHalfCurtain(
        Transform parent,
        string name,
        bool isRight,
        Color mainColor,
        Color foldColor,
        Color trimColor,
        Sprite customSprite)
    {
        var rect = CreateRect(parent, name, new Vector2(isRight ? 1040f : -1040f, 0f), new Vector2(1020f, 1180f));
        if (customSprite != null)
        {
            CreateImage(rect, "Sprite", Vector2.zero, new Vector2(1020f, 1180f), Color.white, customSprite);
            return rect;
        }

        CreateImage(rect, "Base", Vector2.zero, new Vector2(1020f, 1180f), mainColor);
        // 벨벳 주름 세로 띠 5개
        for (int i = 0; i < 5; i++)
        {
            float x = -400f + i * 200f;
            CreateImage(rect, "Fold_" + i, new Vector2(x, 0f), new Vector2(72f, 1180f), foldColor);
        }
        // 안쪽 금색 테두리
        float trimX = isRight ? -498f : 498f;
        CreateImage(rect, "GoldTrim", new Vector2(trimX, 0f), new Vector2(22f, 1180f), trimColor);
        return rect;
    }

    private RectTransform BuildEventSymbol(
        Transform parent,
        string name,
        string symbol,
        Vector2 pos,
        Color textColor,
        Color badgeColor,
        Sprite customSprite,
        TMP_FontAsset fontOverride)
    {
        var rect = CreateRect(parent, name, pos, new Vector2(280f, 280f));
        if (customSprite != null)
        {
            var img = CreateImage(rect, "Sprite", Vector2.zero, new Vector2(280f, 280f), Color.white, customSprite);
            img.preserveAspect = true;
            return rect;
        }

        CreateImage(rect, "BadgeOuter", Vector2.zero, new Vector2(256f, 256f), textColor, GetCircleSprite());
        CreateImage(rect, "BadgeInner", Vector2.zero, new Vector2(224f, 224f), badgeColor, GetCircleSprite());

        var textGo = new GameObject("Glyph", typeof(RectTransform));
        textGo.transform.SetParent(rect, false);
        Stretch((RectTransform)textGo.transform);
        var tmp = textGo.AddComponent<TextMeshProUGUI>();
        tmp.text = symbol;
        tmp.fontSize = 185;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = textColor;
        tmp.raycastTarget = false;
        if (fontOverride != null)
            tmp.font = fontOverride;
        return rect;
    }

    private CanvasGroup CreateGroup(string name)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasGroup));
        go.transform.SetParent(_effectLayer, false);
        Stretch((RectTransform)go.transform);
        return go.GetComponent<CanvasGroup>();
    }

    private static RectTransform CreateRect(Transform parent, string name, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = pos;
        rect.sizeDelta = size;
        return rect;
    }

    private static Image CreateImage(Transform parent, string name, Vector2 pos, Vector2 size, Color color, Sprite sprite = null)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = pos;
        rect.sizeDelta = size;
        var img = go.GetComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private static Image CreateFullScreenImage(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        Stretch((RectTransform)go.transform);
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private void ClearEffectLayer()
    {
        if (_effectLayer == null) return;
        for (int i = _effectLayer.childCount - 1; i >= 0; i--)
            Destroy(_effectLayer.GetChild(i).gameObject);
    }

    private static void PlaySfx(AudioClip clip)
    {
        if (clip != null && AudioManager.Instance != null)
            AudioManager.Instance.PlayEffect(clip);
    }

    private static IEnumerator WaitUnscaled(float seconds)
    {
        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            yield return null;
    }

    private static float pSq(float x) => x * x;
    private static float EaseInQuad(float x) => x * x;
    private static float EaseOutQuad(float x) => 1f - (1f - x) * (1f - x);
    private static float EaseInOutQuad(float x) => x < 0.5f ? 2f * x * x : 1f - Mathf.Pow(-2f * x + 2f, 2f) * 0.5f;
    private static float EaseOutCubic(float x) => 1f - Mathf.Pow(1f - x, 3f);
    private static float EaseInOutCubic(float x) => x < 0.5f ? 4f * x * x * x : 1f - Mathf.Pow(-2f * x + 2f, 3f) * 0.5f;
    private static float EaseOutBack(float x)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
    }

    private static Sprite GetCircleSprite()
    {
        if (_circleSprite != null) return _circleSprite;
        const int size = 128;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        float half = size * 0.5f;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha = Mathf.Clamp01((1f - dist) * 28f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        _circleSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        return _circleSprite;
    }

    private static Sprite GetTriangleSprite()
    {
        if (_triangleSprite != null) return _triangleSprite;
        const int size = 128;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            float ny = (float)y / (size - 1); // 0 = bottom, 1 = top apex
            float halfWidth = (1f - ny) * 0.5f;
            for (int x = 0; x < size; x++)
            {
                float nx = Mathf.Abs((float)x / (size - 1) - 0.5f);
                float alpha = Mathf.Clamp01((halfWidth - nx) * 40f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        _triangleSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        return _triangleSprite;
    }

#if UNITY_EDITOR
    [MenuItem("CNF/연출 미리보기 (Play Mode)/1. 층 이동 (옆면 계단)")]
    private static void PreviewFloorAscend() => EditorPreview(ETransitionEffectType.FloorAscend);

    [MenuItem("CNF/연출 미리보기 (Play Mode)/2. 일반 전투 시작 (커튼 개방 + 줌인)")]
    private static void PreviewBattleStart() => EditorPreview(ETransitionEffectType.BattleStart);

    [MenuItem("CNF/연출 미리보기 (Play Mode)/3. 이벤트 시작 (? 와 ! 충돌)")]
    private static void PreviewEventStart() => EditorPreview(ETransitionEffectType.EventStart);

    [MenuItem("CNF/연출 미리보기 (Play Mode)/4. 휴식 시작 (텐트 + 모닥불)")]
    private static void PreviewRestStart() => EditorPreview(ETransitionEffectType.RestStart);

    [MenuItem("CNF/연출 미리보기 (Play Mode)/5. 보스 전투 돌입 (보라색 뿔 머리 줌인)")]
    private static void PreviewBossStart() => EditorPreview(ETransitionEffectType.BossBattleStart);

    [MenuItem("CNF/연출 미리보기 (Play Mode)/6. 전투 종료 (커튼 닫힘)")]
    private static void PreviewBattleEnd() => EditorPreview(ETransitionEffectType.BattleEnd);

    [MenuItem("CNF/연출 미리보기 (Play Mode)/7. 다음 장 이동 (정면 계단)")]
    private static void PreviewNextChapter() => EditorPreview(ETransitionEffectType.NextChapter);

    private static void EditorPreview(ETransitionEffectType type)
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("[StageTransitionPlayer] 연출 미리보기는 Play(▶) 모드에서 실행해 주세요!");
            return;
        }
        Play(type);
    }
#endif
}
