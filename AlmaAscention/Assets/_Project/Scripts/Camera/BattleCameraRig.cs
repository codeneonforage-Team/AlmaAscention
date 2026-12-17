using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// 전투 씬(BattleScene) 전용 3-카메라 리그:
/// 1) SideViewCamera    : 전투 기본 사이드뷰 메인 카메라 (플레이어 좌측 vs 몬스터 우측)
/// 2) PlayerFocusCamera : 플레이어 연출 전용 별도 카메라 (스킬/버프/컷인용)
/// 3) MonsterFocusCamera: 몬스터 연출 전용 별도 카메라 (공격/보스 포효/피격 클로즈업용)
///
/// [방향성 테스트용 3가지 연출 모드 지원]
/// - SmoothBlend            : 메인 사이드뷰 카메라가 전용 카메라 위치/줌으로 부드럽게 블렌드
/// - HardCutDedicatedCamera : 실제 Player/Monster 전용 카메라 컴포넌트로 즉시 컷 전환
/// - PictureInPictureCutIn  : 사이드뷰를 유지한 채 전용 카메라의 RenderTexture를 컷인 창으로 출력
/// </summary>
public sealed class BattleCameraRig : MonoBehaviour
{
    public enum EBattleCameraView
    {
        SideView,
        PlayerFocus,
        MonsterFocus,
        SplitScreen
    }

    public enum ECameraDirectionStyle
    {
        [Tooltip("메인 사이드뷰 카메라가 전용 카메라 앵커로 부드럽게 이동/줌")]
        SmoothBlend,

        [Tooltip("실제 PlayerFocusCamera / MonsterFocusCamera로 즉시 컷 전환")]
        HardCutDedicatedCamera,

        [Tooltip("사이드뷰 전체 화면을 유지하면서 전용 카메라를 RenderTexture 컷인 창으로 표시")]
        PictureInPictureCutIn
    }

    [Header("Cameras (비워두면 런타임에 자동 연결/생성)")]
    [SerializeField] private Camera sideViewCamera;
    [SerializeField] private Camera playerFocusCamera;
    [SerializeField] private Camera monsterFocusCamera;

    [Header("Direction & Auto Cinematic (연출 방향성 설정)")]
    [SerializeField] private ECameraDirectionStyle directionStyle = ECameraDirectionStyle.SmoothBlend;
    [SerializeField] private bool autoCinematicFocus = false;
    [SerializeField, Range(0.08f, 1.0f)] private float blendSmoothTime = 0.22f;
    [SerializeField, Range(0.15f, 1.5f)] private float actionFocusHoldDuration = 0.42f;

    [Header("Side-View Framing (기본 사이드뷰)")]
    [SerializeField] private Vector3 sideViewPosition = new Vector3(0f, -0.55f, -10f);
    [SerializeField, Range(2.5f, 7.0f)] private float sideViewOrthoSize = 4.65f;

    [Header("Player Focus Camera Framing (플레이어 전용 카메라)")]
    [SerializeField] private Vector3 playerCamOffset = new Vector3(0.45f, -0.15f, -10f);
    [SerializeField, Range(1.4f, 4.0f)] private float playerCamOrthoSize = 2.45f;
    [SerializeField, Range(-8f, 8f)] private float playerCamDutchRoll = -2.0f;

    [Header("Monster Focus Camera Framing (몬스터 전용 카메라)")]
    [SerializeField] private Vector3 monsterCamOffset = new Vector3(-0.45f, -0.10f, -10f);
    [SerializeField, Range(1.4f, 4.5f)] private float monsterCamOrthoSize = 2.55f;
    [SerializeField, Range(1.8f, 5.0f)] private float bossCamOrthoSize = 3.05f;
    [SerializeField, Range(-8f, 8f)] private float monsterCamDutchRoll = 2.0f;

    [Header("Picture-in-Picture Cut-In (전용 카메라 RenderTexture 컷인)")]
    [SerializeField] private Vector2 pipResolution = new Vector2(512f, 288f);
    [SerializeField] private Vector2 pipDisplaySize = new Vector2(440f, 248f);

    [Header("Test Hotkeys (1~5, 0)")]
    [SerializeField] private bool enableTestHotkeys = true;

    private BattleStagePresenter stage;
    private EBattleCameraView currentView = EBattleCameraView.SideView;
    private bool encounterActive;
    private bool isBossEncounter;

    private Vector3 blendVelocity;
    private float orthoVelocity;
    private float rollVelocity;
    private float currentRoll;

    private float shakeTimer;
    private float shakeDuration;
    private float shakeIntensity;

    private Coroutine timedSequenceRoutine;

    // PiP Cut-in UI & RenderTextures
    private RenderTexture playerCutInRT;
    private RenderTexture monsterCutInRT;
    private Canvas pipCanvas;
    private GameObject pipFrameRoot;
    private RawImage pipRawImage;
    private Image pipBorderImage;
    private TMP_Text pipCaptionText;

    private TMP_FontAsset uiFontOverride;

    public Camera SideViewCamera => sideViewCamera;
    public Camera PlayerFocusCamera => playerFocusCamera;
    public Camera MonsterFocusCamera => monsterFocusCamera;
    public EBattleCameraView CurrentView => currentView;
    public ECameraDirectionStyle DirectionStyle => directionStyle;
    public bool AutoCinematicFocus => autoCinematicFocus;

    public static BattleCameraRig ActiveInstance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        ActiveInstance = null;
    }

    private void Awake()
    {
        ActiveInstance = this;
        EnsureCamerasExist();
        ConfigureSideViewDefaults();
    }

    private void OnDestroy()
    {
        if (ActiveInstance == this)
            ActiveInstance = null;

        ReleaseCutInResources();
    }

    public void BindStage(BattleStagePresenter stagePresenter, bool isBoss, TMP_FontAsset uiFont = null)
    {
        stage = stagePresenter;
        isBossEncounter = isBoss;
        if (uiFont != null) uiFontOverride = uiFont;
        encounterActive = true;

        EnsureCamerasExist();
        SyncDedicatedCameraAnchors();
        SetView(EBattleCameraView.SideView, instant: true);
    }

    public void EndEncounter()
    {
        encounterActive = false;
        StopTimedSequence();
        SetView(EBattleCameraView.SideView, instant: true);
        HidePipOverlay();
    }

    public void SetDirectionStyle(ECameraDirectionStyle style)
    {
        directionStyle = style;
        ApplyCameraActivationForCurrentView();
    }

    public void SetAutoCinematicFocus(bool enabled)
    {
        autoCinematicFocus = enabled;
    }

    public void SetView(EBattleCameraView view, bool instant = false)
    {
        currentView = view;
        SyncDedicatedCameraAnchors();
        ApplyCameraActivationForCurrentView();

        if (instant && sideViewCamera != null)
        {
            GetBlendTarget(view, out Vector3 targetPos, out float targetOrtho, out float targetRoll);
            sideViewCamera.transform.position = targetPos;
            sideViewCamera.transform.rotation = Quaternion.Euler(0f, 0f, targetRoll);
            sideViewCamera.orthographicSize = targetOrtho;
            currentRoll = targetRoll;
            blendVelocity = Vector3.zero;
            orthoVelocity = 0f;
            rollVelocity = 0f;
        }
    }

    /// <summary>플레이어 카드 사용 시 짧은 연출 시퀀스(플레이어 → 공격이면 몬스터 → 사이드뷰 복귀).</summary>
    public void PlayPlayerCardCinematic(bool targetsMonster)
    {
        if (!encounterActive || !autoCinematicFocus) return;
        StopTimedSequence();
        timedSequenceRoutine = StartCoroutine(PlayerCardCinematicRoutine(targetsMonster));
    }

    /// <summary>몬스터 턴 시작 시 몬스터 전용 카메라로 포커스.</summary>
    public void PlayEnemyTurnFocus()
    {
        if (!encounterActive || !autoCinematicFocus) return;
        StopTimedSequence();
        SetView(EBattleCameraView.MonsterFocus);
    }

    /// <summary>플레이어 턴 시작 시 기본 사이드뷰로 복귀.</summary>
    public void ReturnToSideView()
    {
        StopTimedSequence();
        SetView(EBattleCameraView.SideView);
    }

    public void AddShake(float intensity = 0.16f, float duration = 0.18f)
    {
        shakeIntensity = Mathf.Max(shakeIntensity, intensity);
        shakeDuration = Mathf.Max(shakeDuration, duration);
        shakeTimer = Mathf.Max(shakeTimer, duration);
    }

    private void Update()
    {
        if (enableTestHotkeys && encounterActive && !StageTransitionPlayer.IsPlaying && !SettingManager.IsOpen)
            HandleTestHotkeys();
    }

    private void LateUpdate()
    {
        if (sideViewCamera == null) return;

        SyncDedicatedCameraAnchors();

        // SmoothBlend 모드 또는 기본 사이드뷰일 때 메인 카메라를 부드럽게 목표 앵커로 보간
        if (directionStyle == ECameraDirectionStyle.SmoothBlend || currentView == EBattleCameraView.SideView)
        {
            EBattleCameraView blendView = directionStyle == ECameraDirectionStyle.PictureInPictureCutIn
                ? EBattleCameraView.SideView
                : currentView;

            GetBlendTarget(blendView, out Vector3 targetPos, out float targetOrtho, out float targetRoll);
            float dt = Time.unscaledDeltaTime;

            Vector3 smoothPos = Vector3.SmoothDamp(
                sideViewCamera.transform.position, targetPos, ref blendVelocity,
                Mathf.Max(0.02f, blendSmoothTime), Mathf.Infinity, dt);

            float smoothOrtho = Mathf.SmoothDamp(
                sideViewCamera.orthographicSize, targetOrtho, ref orthoVelocity,
                Mathf.Max(0.02f, blendSmoothTime), Mathf.Infinity, dt);

            currentRoll = Mathf.SmoothDamp(
                currentRoll, targetRoll, ref rollVelocity,
                Mathf.Max(0.02f, blendSmoothTime), Mathf.Infinity, dt);

            Vector3 shakeOffset = EvaluateShakeOffset(dt);
            sideViewCamera.transform.position = smoothPos + shakeOffset;
            sideViewCamera.transform.rotation = Quaternion.Euler(0f, 0f, currentRoll);
            sideViewCamera.orthographicSize = smoothOrtho;
        }
        else
        {
            // HardCutDedicatedCamera 또는 SplitScreen 시 활성 전용 카메라에 흔들림 적용
            Vector3 shakeOffset = EvaluateShakeOffset(Time.unscaledDeltaTime);
            if (shakeOffset.sqrMagnitude > 0.00001f)
            {
                if (playerFocusCamera != null && playerFocusCamera.enabled)
                    playerFocusCamera.transform.position += shakeOffset;
                if (monsterFocusCamera != null && monsterFocusCamera.enabled)
                    monsterFocusCamera.transform.position += shakeOffset;
            }
        }
    }

    private void HandleTestHotkeys()
    {
        var kb = Keyboard.current;
        if (kb == null) return;

        if (kb.digit1Key.wasPressedThisFrame)
        {
            StopTimedSequence();
            SetView(EBattleCameraView.SideView);
        }
        else if (kb.digit2Key.wasPressedThisFrame)
        {
            StopTimedSequence();
            SetView(EBattleCameraView.PlayerFocus);
        }
        else if (kb.digit3Key.wasPressedThisFrame)
        {
            StopTimedSequence();
            SetView(EBattleCameraView.MonsterFocus);
        }
        else if (kb.digit4Key.wasPressedThisFrame)
        {
            StopTimedSequence();
            SetView(EBattleCameraView.SplitScreen);
        }
        else if (kb.digit5Key.wasPressedThisFrame)
        {
            int next = ((int)directionStyle + 1) % 3;
            SetDirectionStyle((ECameraDirectionStyle)next);
        }
        else if (kb.digit0Key.wasPressedThisFrame)
        {
            SetAutoCinematicFocus(!autoCinematicFocus);
        }
    }

    private IEnumerator PlayerCardCinematicRoutine(bool targetsMonster)
    {
        SetView(EBattleCameraView.PlayerFocus);
        yield return WaitUnscaled(actionFocusHoldDuration * 0.58f);

        if (targetsMonster)
        {
            SetView(EBattleCameraView.MonsterFocus);
            yield return WaitUnscaled(actionFocusHoldDuration * 0.72f);
        }

        SetView(EBattleCameraView.SideView);
        timedSequenceRoutine = null;
    }

    private void StopTimedSequence()
    {
        if (timedSequenceRoutine != null)
        {
            StopCoroutine(timedSequenceRoutine);
            timedSequenceRoutine = null;
        }
    }

    private void EnsureCamerasExist()
    {
        if (sideViewCamera == null)
            sideViewCamera = Camera.main != null ? Camera.main : FindAnyObjectByType<Camera>();

        if (sideViewCamera == null)
        {
            var mainGo = new GameObject("BattleSideViewCamera", typeof(Camera));
            mainGo.tag = "MainCamera";
            sideViewCamera = mainGo.GetComponent<Camera>();
        }

        if (playerFocusCamera == null)
            playerFocusCamera = CreateDedicatedCamera("PlayerFocusCamera", sideViewCamera);

        if (monsterFocusCamera == null)
            monsterFocusCamera = CreateDedicatedCamera("MonsterFocusCamera", sideViewCamera);
    }

    private Camera CreateDedicatedCamera(string cameraName, Camera template)
    {
        var go = new GameObject(cameraName, typeof(Camera));
        go.transform.SetParent(transform, false);
        var cam = go.GetComponent<Camera>();
        cam.orthographic = true;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.05f, 0.04f, 0.09f, 1f);
        cam.cullingMask = template != null ? template.cullingMask : ~0;
        cam.nearClipPlane = template != null ? template.nearClipPlane : 0.3f;
        cam.farClipPlane = template != null ? template.farClipPlane : 1000f;
        cam.depth = template != null ? template.depth + 1f : 0f;
        cam.enabled = false;
        return cam;
    }

    private void ConfigureSideViewDefaults()
    {
        if (sideViewCamera == null) return;
        sideViewCamera.orthographic = true;
        sideViewCamera.clearFlags = CameraClearFlags.SolidColor;
        sideViewCamera.backgroundColor = new Color(0.05f, 0.04f, 0.09f, 1f);
        sideViewCamera.transform.position = sideViewPosition;
        sideViewCamera.transform.rotation = Quaternion.identity;
        sideViewCamera.orthographicSize = sideViewOrthoSize;
    }

    private void SyncDedicatedCameraAnchors()
    {
        Vector3 playerBase = stage != null ? stage.PlayerWorldPosition : new Vector3(-3.55f, -0.45f, 0f);
        Vector3 monsterBase = stage != null ? stage.MonsterWorldPosition : new Vector3(3.55f, -0.35f, 0f);

        if (playerFocusCamera != null)
        {
            playerFocusCamera.orthographic = true;
            playerFocusCamera.transform.position = playerBase + playerCamOffset;
            playerFocusCamera.transform.rotation = Quaternion.Euler(0f, 0f, playerCamDutchRoll);
            playerFocusCamera.orthographicSize = playerCamOrthoSize;
        }

        if (monsterFocusCamera != null)
        {
            monsterFocusCamera.orthographic = true;
            monsterFocusCamera.transform.position = monsterBase + monsterCamOffset;
            monsterFocusCamera.transform.rotation = Quaternion.Euler(0f, 0f, monsterCamDutchRoll);
            monsterFocusCamera.orthographicSize = isBossEncounter ? bossCamOrthoSize : monsterCamOrthoSize;
        }
    }

    private void GetBlendTarget(EBattleCameraView view, out Vector3 position, out float orthoSize, out float roll)
    {
        switch (view)
        {
            case EBattleCameraView.PlayerFocus when playerFocusCamera != null:
                position = playerFocusCamera.transform.position;
                orthoSize = playerFocusCamera.orthographicSize;
                roll = playerCamDutchRoll;
                return;

            case EBattleCameraView.MonsterFocus when monsterFocusCamera != null:
                position = monsterFocusCamera.transform.position;
                orthoSize = monsterFocusCamera.orthographicSize;
                roll = monsterCamDutchRoll;
                return;

            default:
                position = sideViewPosition;
                orthoSize = sideViewOrthoSize;
                roll = 0f;
                return;
        }
    }

    private void ApplyCameraActivationForCurrentView()
    {
        if (sideViewCamera == null || playerFocusCamera == null || monsterFocusCamera == null) return;

        // 모든 카메라 기본 초기화
        sideViewCamera.targetTexture = null;
        playerFocusCamera.targetTexture = null;
        monsterFocusCamera.targetTexture = null;
        sideViewCamera.rect = new Rect(0f, 0f, 1f, 1f);
        playerFocusCamera.rect = new Rect(0f, 0f, 1f, 1f);
        monsterFocusCamera.rect = new Rect(0f, 0f, 1f, 1f);

        // 1) 분할 화면 모드 (좌: 플레이어 전용 카메라, 우: 몬스터 전용 카메라)
        if (currentView == EBattleCameraView.SplitScreen)
        {
            HidePipOverlay();
            sideViewCamera.enabled = false;
            playerFocusCamera.rect = new Rect(0f, 0f, 0.5f, 1f);
            monsterFocusCamera.rect = new Rect(0.5f, 0f, 0.5f, 1f);
            playerFocusCamera.enabled = true;
            monsterFocusCamera.enabled = true;
            return;
        }

        // 2) 기본 사이드뷰
        if (currentView == EBattleCameraView.SideView)
        {
            HidePipOverlay();
            sideViewCamera.enabled = true;
            playerFocusCamera.enabled = false;
            monsterFocusCamera.enabled = false;
            return;
        }

        // 3) PlayerFocus 또는 MonsterFocus — 선택한 연출 방향성 모드에 따라 처리
        switch (directionStyle)
        {
            case ECameraDirectionStyle.HardCutDedicatedCamera:
                HidePipOverlay();
                sideViewCamera.enabled = false;
                playerFocusCamera.enabled = currentView == EBattleCameraView.PlayerFocus;
                monsterFocusCamera.enabled = currentView == EBattleCameraView.MonsterFocus;
                break;

            case ECameraDirectionStyle.PictureInPictureCutIn:
                sideViewCamera.enabled = true;
                bool showPlayer = currentView == EBattleCameraView.PlayerFocus;
                ShowPipCutIn(showPlayer);
                break;

            default: // SmoothBlend
                HidePipOverlay();
                sideViewCamera.enabled = true;
                playerFocusCamera.enabled = false;
                monsterFocusCamera.enabled = false;
                break;
        }
    }

    private void ShowPipCutIn(bool isPlayer)
    {
        EnsurePipUi();

        if (isPlayer)
        {
            if (playerCutInRT == null)
                playerCutInRT = new RenderTexture((int)pipResolution.x, (int)pipResolution.y, 16);
            playerFocusCamera.targetTexture = playerCutInRT;
            playerFocusCamera.enabled = true;
            monsterFocusCamera.enabled = false;

            pipRawImage.texture = playerCutInRT;
            pipBorderImage.color = new Color(0.38f, 0.78f, 1f, 0.95f);
            pipCaptionText.text = "PLAYER CAM";
            var rt = (RectTransform)pipFrameRoot.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(36f, -110f);
        }
        else
        {
            if (monsterCutInRT == null)
                monsterCutInRT = new RenderTexture((int)pipResolution.x, (int)pipResolution.y, 16);
            monsterFocusCamera.targetTexture = monsterCutInRT;
            monsterFocusCamera.enabled = true;
            playerFocusCamera.enabled = false;

            pipRawImage.texture = monsterCutInRT;
            pipBorderImage.color = new Color(1f, 0.36f, 0.48f, 0.95f);
            pipCaptionText.text = isBossEncounter ? "BOSS CAM" : "MONSTER CAM";
            var rt = (RectTransform)pipFrameRoot.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-36f, -110f);
        }

        pipFrameRoot.SetActive(true);
    }

    private void HidePipOverlay()
    {
        if (pipFrameRoot != null)
            pipFrameRoot.SetActive(false);
    }

    private void EnsurePipUi()
    {
        if (pipCanvas != null) return;

        var canvasGo = new GameObject("BattleCameraCutInCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasGo.transform.SetParent(transform, false);
        pipCanvas = canvasGo.GetComponent<Canvas>();
        pipCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        pipCanvas.sortingOrder = 180; // BattleHUD 위, 전환 연출(32750) 아래

        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // 컷인 프레임
        pipFrameRoot = new GameObject("CutInFrame", typeof(RectTransform), typeof(Image));
        pipFrameRoot.transform.SetParent(canvasGo.transform, false);
        var frameRt = (RectTransform)pipFrameRoot.transform;
        frameRt.sizeDelta = pipDisplaySize + new Vector2(14f, 14f);
        pipBorderImage = pipFrameRoot.GetComponent<Image>();
        pipBorderImage.raycastTarget = false;

        var rawGo = new GameObject("CutInView", typeof(RectTransform), typeof(RawImage));
        rawGo.transform.SetParent(pipFrameRoot.transform, false);
        var rawRt = (RectTransform)rawGo.transform;
        rawRt.anchorMin = Vector2.zero;
        rawRt.anchorMax = Vector2.one;
        rawRt.offsetMin = new Vector2(7f, 7f);
        rawRt.offsetMax = new Vector2(-7f, -7f);
        pipRawImage = rawGo.GetComponent<RawImage>();
        pipRawImage.raycastTarget = false;

        var capBg = new GameObject("CaptionBg", typeof(RectTransform), typeof(Image));
        capBg.transform.SetParent(pipFrameRoot.transform, false);
        var capRt = (RectTransform)capBg.transform;
        capRt.anchorMin = new Vector2(0f, 0f);
        capRt.anchorMax = new Vector2(1f, 0f);
        capRt.pivot = new Vector2(0.5f, 0f);
        capRt.offsetMin = new Vector2(7f, 7f);
        capRt.offsetMax = new Vector2(-7f, 39f);
        capBg.GetComponent<Image>().color = new Color(0.03f, 0.02f, 0.07f, 0.82f);
        capBg.GetComponent<Image>().raycastTarget = false;

        var capTextGo = new GameObject("CaptionText", typeof(RectTransform), typeof(TextMeshProUGUI));
        capTextGo.transform.SetParent(capBg.transform, false);
        var capTextRt = (RectTransform)capTextGo.transform;
        capTextRt.anchorMin = Vector2.zero;
        capTextRt.anchorMax = Vector2.one;
        capTextRt.offsetMin = new Vector2(12f, 0f);
        capTextRt.offsetMax = new Vector2(-12f, 0f);
        pipCaptionText = capTextGo.GetComponent<TextMeshProUGUI>();
        pipCaptionText.fontSize = 20;
        pipCaptionText.fontStyle = FontStyles.Bold;
        pipCaptionText.alignment = TextAlignmentOptions.MidlineLeft;
        pipCaptionText.color = Color.white;
        pipCaptionText.raycastTarget = false;
        if (uiFontOverride != null) pipCaptionText.font = uiFontOverride;

        pipFrameRoot.SetActive(false);
    }

    private Vector3 EvaluateShakeOffset(float dt)
    {
        if (shakeTimer <= 0f) return Vector3.zero;
        shakeTimer = Mathf.Max(0f, shakeTimer - dt);
        float decay = shakeDuration > 0.001f ? (shakeTimer / shakeDuration) : 0f;
        float mag = shakeIntensity * decay;
        if (shakeTimer <= 0f)
        {
            shakeIntensity = 0f;
            shakeDuration = 0f;
        }
        return new Vector3(
            Mathf.Sin(Time.unscaledTime * 95f) * mag,
            Mathf.Cos(Time.unscaledTime * 112f) * mag * 0.7f,
            0f);
    }

    private void ReleaseCutInResources()
    {
        if (playerFocusCamera != null) playerFocusCamera.targetTexture = null;
        if (monsterFocusCamera != null) monsterFocusCamera.targetTexture = null;

        if (playerCutInRT != null) { playerCutInRT.Release(); Destroy(playerCutInRT); playerCutInRT = null; }
        if (monsterCutInRT != null) { monsterCutInRT.Release(); Destroy(monsterCutInRT); monsterCutInRT = null; }
        if (pipCanvas != null) { Destroy(pipCanvas.gameObject); pipCanvas = null; }
    }

    private static IEnumerator WaitUnscaled(float seconds)
    {
        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            yield return null;
    }

#if UNITY_EDITOR
    [MenuItem("CNF/전투 카메라 미리보기 (Play Mode)/1. 기본 사이드뷰 (SideView)")]
    private static void PreviewSideView() => EditorSwitchView(EBattleCameraView.SideView);

    [MenuItem("CNF/전투 카메라 미리보기 (Play Mode)/2. 플레이어 전용 카메라 (PlayerFocus)")]
    private static void PreviewPlayerFocus() => EditorSwitchView(EBattleCameraView.PlayerFocus);

    [MenuItem("CNF/전투 카메라 미리보기 (Play Mode)/3. 몬스터 전용 카메라 (MonsterFocus)")]
    private static void PreviewMonsterFocus() => EditorSwitchView(EBattleCameraView.MonsterFocus);

    [MenuItem("CNF/전투 카메라 미리보기 (Play Mode)/4. 분할 대치 뷰 (SplitScreen)")]
    private static void PreviewSplitScreen() => EditorSwitchView(EBattleCameraView.SplitScreen);

    [MenuItem("CNF/전투 카메라 미리보기 (Play Mode)/연출 방식: 부드러운 블렌드 (SmoothBlend)")]
    private static void PreviewStyleBlend() => EditorSwitchStyle(ECameraDirectionStyle.SmoothBlend);

    [MenuItem("CNF/전투 카메라 미리보기 (Play Mode)/연출 방식: 전용 카메라 컷 전환 (HardCut)")]
    private static void PreviewStyleHardCut() => EditorSwitchStyle(ECameraDirectionStyle.HardCutDedicatedCamera);

    [MenuItem("CNF/전투 카메라 미리보기 (Play Mode)/연출 방식: 사이드뷰 + 컷인 창 (PiP)")]
    private static void PreviewStylePip() => EditorSwitchStyle(ECameraDirectionStyle.PictureInPictureCutIn);

    private static void EditorSwitchView(EBattleCameraView view)
    {
        if (!Application.isPlaying || ActiveInstance == null)
        {
            Debug.LogWarning("[BattleCameraRig] BattleScene 전투 중(Play Mode)에서 실행해 주세요!");
            return;
        }
        ActiveInstance.StopTimedSequence();
        ActiveInstance.SetView(view);
    }

    private static void EditorSwitchStyle(ECameraDirectionStyle style)
    {
        if (!Application.isPlaying || ActiveInstance == null)
        {
            Debug.LogWarning("[BattleCameraRig] BattleScene 전투 중(Play Mode)에서 실행해 주세요!");
            return;
        }
        ActiveInstance.SetDirectionStyle(style);
    }
#endif
}
