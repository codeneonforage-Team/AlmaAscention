using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 로비(TerminalScene) 전용 쿼터뷰 카메라.
/// 1) 줌 인 + 시야 제한 비네팅으로 플레이어 주변 시야를 제한합니다.
/// 2) 플레이어 이동 시 일정 시차(Time Lag) + 데드존 이후 부드럽게 따라가는 카메라 워킹을 제공합니다.
/// 3) 현재 2D 쿼터뷰 배경(QuarterView2D)과 추후 3D/2.5D 전환(QuarterView3D) 모드를 모두 지원합니다.
/// </summary>
[RequireComponent(typeof(Camera))]
public sealed class TerminalCamera : MonoBehaviour
{
    public enum ELobbyViewMode
    {
        [Tooltip("현재 2D 쿼터뷰 아트에 맞춘 정사영(Orthographic) 쿼터뷰")]
        QuarterView2D,

        [Tooltip("추후 2.5D/3D 로비 전환 시 카메라를 기울여 내려다보는 쿼터뷰")]
        QuarterView3D
    }

    private struct PositionSample
    {
        public float Time;
        public Vector3 Position;
    }

    [Header("View Mode (로비 쿼터뷰)")]
    [SerializeField] private ELobbyViewMode viewMode = ELobbyViewMode.QuarterView2D;
    [SerializeField, Range(0f, 60f)] private float quarterViewPitch = 36f;
    [SerializeField, Range(-45f, 45f)] private float quarterViewYaw = 0f;
    [SerializeField, Min(2f)] private float cameraDistance = 10f;
    [SerializeField] private Vector2 framingOffset = new Vector2(0f, 0.35f);

    [Header("Zoom & Vision Limit (줌 인 시야 제한)")]
    [SerializeField, Range(1.5f, 5.0f), Tooltip("작을수록 더 확대되어 플레이어 시야가 좁아집니다. (전체 맵 반높이 = 5.0)")]
    private float zoomedOrthoSize = 2.85f;
    [SerializeField, Tooltip("시야 제한 분위기를 강화하는 가장자리 어두운 비네팅 오버레이 표시")]
    private bool enableVisionVignette = true;
    [SerializeField, Range(0f, 0.95f)] private float visionVignetteOpacity = 0.62f;
    [SerializeField, Range(0.2f, 0.85f)] private float clearVisionRadius = 0.44f;

    [Header("Delayed Camera Working (이동 시차 추종)")]
    [SerializeField] private Transform target;
    [SerializeField, Range(0f, 0.8f), Tooltip("플레이어 이동 후 카메라가 반응하기까지 발생하는 시차(초)")]
    private float followDelaySeconds = 0.22f;
    [SerializeField, Range(0f, 2.5f), Tooltip("이 반경 내의 미세 이동은 카메라가 즉시 반응하지 않습니다.")]
    private float deadzoneRadius = 0.40f;
    [SerializeField, Range(0.05f, 1.5f), Tooltip("시차 이후 목표 지점으로 부드럽게 따라가는 시간(초)")]
    private float followSmoothTime = 0.36f;
    [SerializeField, Range(0f, 1.5f), Tooltip("이동 방향으로 시선을 살짝 앞당기는 리드 거리")]
    private float moveLookAhead = 0.35f;

    [Header("Map Bounds (20 x 10 로비 경계 클램프)")]
    [SerializeField] private bool clampToWorldBounds = true;
    [SerializeField] private Vector2 worldBoundsMin = new Vector2(-10f, -5f);
    [SerializeField] private Vector2 worldBoundsMax = new Vector2(10f, 5f);

    private Camera view;
    private readonly Queue<PositionSample> sampleQueue = new Queue<PositionSample>(32);
    private Vector2 delayedFocusPoint;
    private Vector2 currentFocusPoint;
    private Vector2 focusVelocity;
    private Vector3 previousTargetPos;
    private bool initialized;

    private GameObject vignetteCanvasObj;
    private Image vignetteImage;
    private static Sprite cachedVignetteSprite;
    private static float cachedVignetteRadius = -1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        cachedVignetteSprite = null;
        cachedVignetteRadius = -1f;
    }

    public float ZoomedOrthoSize
    {
        get => zoomedOrthoSize;
        set => zoomedOrthoSize = Mathf.Clamp(value, 1.5f, 5.0f);
    }

    public float FollowDelaySeconds
    {
        get => followDelaySeconds;
        set => followDelaySeconds = Mathf.Clamp(value, 0f, 0.8f);
    }

    private void Awake()
    {
        view = GetComponent<Camera>();
        view.orthographic = true;
    }

    private void Start()
    {
        ResolveTarget();
        SnapToTarget();
        RefreshVisionVignette();
    }

    private void OnDestroy()
    {
        if (vignetteCanvasObj != null)
            Destroy(vignetteCanvasObj);
    }

    private void LateUpdate()
    {
        if (target == null)
        {
            ResolveTarget();
            if (target == null)
            {
                ApplyZoomAndFallbackBounds();
                return;
            }
        }

        if (!initialized)
            SnapToTarget();

        float dt = Time.deltaTime;
        float now = Time.time;

        // 1) 줌 인 적용 (시야 제한)
        float effectiveOrtho = ComputeEffectiveOrthoSize();
        view.orthographic = true;
        view.orthographicSize = effectiveOrtho;

        // 2) 플레이어 위치 이력을 기록하고 followDelaySeconds 만큼 과거 위치를 꺼내 시차(Time Lag) 생성
        Vector3 targetPos = target.position;
        Vector2 moveDir = Vector2.zero;
        if (dt > 0.0001f)
        {
            Vector3 delta = targetPos - previousTargetPos;
            if (delta.sqrMagnitude > 0.000001f)
                moveDir = ((Vector2)delta).normalized;
        }
        previousTargetPos = targetPos;

        Vector3 desiredSample = new Vector3(
            targetPos.x + framingOffset.x + moveDir.x * moveLookAhead,
            targetPos.y + framingOffset.y + moveDir.y * moveLookAhead,
            targetPos.z);
        sampleQueue.Enqueue(new PositionSample { Time = now, Position = desiredSample });

        Vector3 laggedPos = desiredSample;
        float cutoff = now - followDelaySeconds;
        while (sampleQueue.Count > 1 && sampleQueue.Peek().Time <= cutoff)
        {
            laggedPos = sampleQueue.Dequeue().Position;
        }
        if (sampleQueue.Count > 0 && sampleQueue.Peek().Time <= cutoff)
        {
            laggedPos = sampleQueue.Peek().Position;
        }

        // 3) 소프트 데드존: 지연된 플레이어 위치가 데드존 밖으로 나갈 때만 목표 포커스 이동
        Vector2 lagged2D = new Vector2(laggedPos.x, laggedPos.y);
        Vector2 toLagged = lagged2D - delayedFocusPoint;
        float dist = toLagged.magnitude;
        if (dist > deadzoneRadius)
        {
            delayedFocusPoint += toLagged.normalized * (dist - deadzoneRadius);
        }

        // 4) 부드러운 관성 추종 (SmoothDamp) + 로비 경계 클램프
        Vector2 clampedGoal = ClampFocusToWorldBounds(delayedFocusPoint, effectiveOrtho);
        currentFocusPoint = Vector2.SmoothDamp(
            currentFocusPoint,
            clampedGoal,
            ref focusVelocity,
            Mathf.Max(0.01f, followSmoothTime),
            Mathf.Infinity,
            dt);
        currentFocusPoint = ClampFocusToWorldBounds(currentFocusPoint, effectiveOrtho);

        ApplyQuarterViewTransform(currentFocusPoint);
        UpdateVisionVignetteOpacity();
    }

    public void SnapToTarget()
    {
        if (target == null) return;
        float effectiveOrtho = ComputeEffectiveOrthoSize();
        view.orthographicSize = effectiveOrtho;

        Vector2 startFocus = new Vector2(target.position.x + framingOffset.x, target.position.y + framingOffset.y);
        startFocus = ClampFocusToWorldBounds(startFocus, effectiveOrtho);

        sampleQueue.Clear();
        sampleQueue.Enqueue(new PositionSample { Time = Time.time, Position = new Vector3(startFocus.x, startFocus.y, target.position.z) });
        delayedFocusPoint = startFocus;
        currentFocusPoint = startFocus;
        focusVelocity = Vector2.zero;
        previousTargetPos = target.position;
        initialized = true;

        ApplyQuarterViewTransform(currentFocusPoint);
    }

    private void ResolveTarget()
    {
        if (target != null) return;
        var player = FindAnyObjectByType<PlayerCharacter>();
        if (player != null)
            target = player.transform;
    }

    private float ComputeEffectiveOrthoSize()
    {
        float maxHalfHeight = (worldBoundsMax.y - worldBoundsMin.y) * 0.5f;
        float maxHalfWidth = (worldBoundsMax.x - worldBoundsMin.x) * 0.5f;
        float aspect = Mathf.Max(0.1f, view.aspect);
        float maxOrthoByBounds = Mathf.Min(maxHalfHeight, maxHalfWidth / aspect);
        return clampToWorldBounds
            ? Mathf.Clamp(zoomedOrthoSize, 1.5f, Mathf.Max(1.5f, maxOrthoByBounds))
            : Mathf.Max(1.5f, zoomedOrthoSize);
    }

    private Vector2 ClampFocusToWorldBounds(Vector2 focus, float orthoSize)
    {
        if (!clampToWorldBounds) return focus;

        float halfH = orthoSize;
        float halfW = orthoSize * Mathf.Max(0.1f, view.aspect);

        float minX = worldBoundsMin.x + halfW;
        float maxX = worldBoundsMax.x - halfW;
        float minY = worldBoundsMin.y + halfH;
        float maxY = worldBoundsMax.y - halfH;

        float x = minX <= maxX ? Mathf.Clamp(focus.x, minX, maxX) : (worldBoundsMin.x + worldBoundsMax.x) * 0.5f;
        float y = minY <= maxY ? Mathf.Clamp(focus.y, minY, maxY) : (worldBoundsMin.y + worldBoundsMax.y) * 0.5f;
        return new Vector2(x, y);
    }

    private void ApplyQuarterViewTransform(Vector2 focus)
    {
        if (viewMode == ELobbyViewMode.QuarterView3D)
        {
            Quaternion rot = Quaternion.Euler(quarterViewPitch, quarterViewYaw, 0f);
            Vector3 focusWorld = new Vector3(focus.x, focus.y, 0f);
            transform.rotation = rot;
            transform.position = focusWorld - (rot * Vector3.forward) * cameraDistance;
        }
        else
        {
            // 2D 쿼터뷰 아트(TerminalBackground)의 왜곡 없이 정사영 쿼터뷰 프레이밍 유지
            transform.rotation = Quaternion.identity;
            transform.position = new Vector3(focus.x, focus.y, -cameraDistance);
        }
    }

    private void ApplyZoomAndFallbackBounds()
    {
        view.orthographicSize = ComputeEffectiveOrthoSize();
        ApplyQuarterViewTransform(Vector2.zero);
    }

    private void RefreshVisionVignette()
    {
        if (!enableVisionVignette)
        {
            if (vignetteCanvasObj != null) vignetteCanvasObj.SetActive(false);
            return;
        }

        if (vignetteCanvasObj == null)
        {
            vignetteCanvasObj = new GameObject("LobbyVisionVignetteCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            vignetteCanvasObj.transform.SetParent(transform, false);

            var canvas = vignetteCanvasObj.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50; // HUD/설정창(높은 정렬순서) 아래, 시야 제한용 비차단 레이어

            var scaler = vignetteCanvasObj.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            var imgGo = new GameObject("VignetteOverlay", typeof(RectTransform), typeof(Image));
            imgGo.transform.SetParent(vignetteCanvasObj.transform, false);
            var rt = (RectTransform)imgGo.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            vignetteImage = imgGo.GetComponent<Image>();
            vignetteImage.sprite = GetOrCreateVignetteSprite(clearVisionRadius);
            vignetteImage.raycastTarget = false;
        }

        vignetteCanvasObj.SetActive(true);
        UpdateVisionVignetteOpacity();
    }

    private void UpdateVisionVignetteOpacity()
    {
        if (vignetteImage == null)
        {
            if (enableVisionVignette) RefreshVisionVignette();
            return;
        }

        if (vignetteCanvasObj != null)
            vignetteCanvasObj.SetActive(enableVisionVignette);

        vignetteImage.color = new Color(0.02f, 0.02f, 0.05f, enableVisionVignette ? visionVignetteOpacity : 0f);
    }

    private static Sprite GetOrCreateVignetteSprite(float innerClearRadius)
    {
        if (cachedVignetteSprite != null && Mathf.Approximately(cachedVignetteRadius, innerClearRadius))
            return cachedVignetteSprite;

        const int size = 256;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };

        var pixels = new Color32[size * size];
        float half = size * 0.5f;
        float inner = Mathf.Clamp(innerClearRadius, 0.15f, 0.85f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float t = Mathf.Clamp01((dist - inner) / Mathf.Max(0.05f, 1.18f - inner));
                float alpha = t * t * (3f - 2f * t); // smoothstep
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply();
        cachedVignetteRadius = innerClearRadius;
        cachedVignetteSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        return cachedVignetteSprite;
    }

    private void OnDrawGizmosSelected()
    {
        if (clampToWorldBounds)
        {
            Gizmos.color = new Color(0.25f, 0.85f, 1f, 0.7f);
            Vector3 center = new Vector3((worldBoundsMin.x + worldBoundsMax.x) * 0.5f, (worldBoundsMin.y + worldBoundsMax.y) * 0.5f, 0f);
            Vector3 size = new Vector3(worldBoundsMax.x - worldBoundsMin.x, worldBoundsMax.y - worldBoundsMin.y, 0.1f);
            Gizmos.DrawWireCube(center, size);
        }

        Gizmos.color = new Color(1f, 0.82f, 0.25f, 0.85f);
        Vector3 focus = Application.isPlaying ? new Vector3(delayedFocusPoint.x, delayedFocusPoint.y, 0f) : transform.position;
        focus.z = 0f;
        Gizmos.DrawWireSphere(focus, deadzoneRadius);
    }
}
