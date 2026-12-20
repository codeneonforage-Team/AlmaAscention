using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 전투 씬(BattleScene)에서 사이드뷰 카메라·플레이어 전용 카메라·몬스터 전용 카메라가
/// 실제로 촬영할 수 있도록 2.5D 사이드뷰 무대(배경, 바닥, 플레이어/몬스터 월드 액터)를 구성합니다.
/// </summary>
public sealed class BattleStagePresenter : MonoBehaviour
{
    [Header("Side-View Stage Layout")]
    [SerializeField] private Vector3 playerAnchor = new Vector3(-3.55f, -0.45f, 0f);
    [SerializeField] private Vector3 monsterAnchor = new Vector3(3.55f, -0.35f, 0f);
    [SerializeField, Min(0.5f)] private float playerTargetHeight = 3.05f;
    [SerializeField, Min(0.5f)] private float monsterTargetHeight = 3.55f;
    [SerializeField, Min(0.5f)] private float bossTargetHeight = 4.35f;
    [SerializeField] private bool playerSpriteFacesLeftByDefault = true;
    [SerializeField] private bool monsterSpriteFacesLeftByDefault = true;

    [Header("Idle & Action Motion")]
    [SerializeField] private float idleBobAmplitude = 0.06f;
    [SerializeField] private float idleBobSpeed = 2.2f;

    [Header("Optional Stage Art Override")]
    [SerializeField] private Sprite customStageBackground;
    [SerializeField] private Color stageBackgroundTint = new Color(0.46f, 0.42f, 0.60f, 1f);
    [SerializeField] private Color floorColor = new Color(0.08f, 0.06f, 0.14f, 1f);
    [SerializeField] private Color floorAccentColor = new Color(0.32f, 0.25f, 0.48f, 0.75f);

    private GameObject stageRoot;
    private SpriteRenderer backdropRenderer;
    private Transform playerVisualRoot;
    private SpriteRenderer playerRenderer;
    private Transform monsterVisualRoot;
    private SpriteRenderer monsterRenderer;

    private Coroutine playerActionRoutine;
    private Coroutine monsterActionRoutine;
    private Vector3 playerActionOffset;
    private Vector3 monsterActionOffset;

    private Image hiddenUiBackground;
    private Image hiddenUiPlayerPortrait;
    private Image hiddenUiEnemyPortrait;
    private bool uiBackgroundWasEnabled;
    private bool isBossEncounter;
    private bool isStageActive;

    private static Sprite cachedSolidSprite;
    private static Sprite cachedShadowSprite;

    public Vector3 PlayerWorldPosition => playerAnchor;
    public Vector3 MonsterWorldPosition => monsterAnchor;
    public Transform PlayerTransform => playerVisualRoot;
    public Transform MonsterTransform => monsterVisualRoot;
    public bool IsBossEncounter => isBossEncounter;
    public bool IsStageActive => isStageActive;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticSprites()
    {
        cachedSolidSprite = null;
        cachedShadowSprite = null;
    }

    public void ShowEncounterStage(
        Sprite playerSprite,
        Sprite monsterSprite,
        bool isBoss,
        Image uiBackground,
        Image uiPlayerPortrait,
        Image uiEnemyPortrait)
    {
        EnsureStageBuilt();
        isBossEncounter = isBoss;
        isStageActive = true;
        stageRoot.SetActive(true);

        // 배경 스프라이트: 커스텀 지정이 없으면 기존 BattleUI Background 스프라이트를 월드 공간으로 재사용
        Sprite bgSprite = customStageBackground != null
            ? customStageBackground
            : (uiBackground != null ? uiBackground.sprite : null);
        ApplyBackdropSprite(bgSprite);

        // 플레이어 월드 스프라이트 설정 (좌측 배치 -> 오른쪽 몬스터를 바라보게 방향 정렬)
        ApplyActorSprite(playerRenderer, playerSprite, playerTargetHeight,
            flipX: playerSpriteFacesLeftByDefault);
        playerActionOffset = Vector3.zero;
        playerRenderer.color = Color.white;

        // 몬스터 월드 스프라이트 설정 (우측 배치 -> 왼쪽 플레이어를 바라보게 방향 정렬)
        float targetMonsterHeight = isBoss ? bossTargetHeight : monsterTargetHeight;
        ApplyActorSprite(monsterRenderer, monsterSprite, targetMonsterHeight,
            flipX: !monsterSpriteFacesLeftByDefault);
        monsterActionOffset = Vector3.zero;
        monsterRenderer.color = Color.white;

        // 기존 평면 UI 배경/초상화를 일시 숨겨 카메라가 촬영하는 사이드뷰 무대가 HUD 뒤에 보이도록 함
        RestoreHiddenUi();
        hiddenUiBackground = uiBackground;
        hiddenUiPlayerPortrait = uiPlayerPortrait;
        hiddenUiEnemyPortrait = uiEnemyPortrait;

        if (hiddenUiBackground != null)
        {
            uiBackgroundWasEnabled = hiddenUiBackground.enabled;
            hiddenUiBackground.enabled = false;
        }
        if (hiddenUiPlayerPortrait != null)
            hiddenUiPlayerPortrait.enabled = false;
        if (hiddenUiEnemyPortrait != null)
            hiddenUiEnemyPortrait.enabled = false;
    }

    public void ShowTarget(Sprite sprite)
    {
        if (!isStageActive) return;
        ApplyActorSprite(monsterRenderer, sprite, isBossEncounter ? bossTargetHeight : monsterTargetHeight,
            flipX: !monsterSpriteFacesLeftByDefault);
    }

    public void HideEncounterStage()
    {
        isStageActive = false;
        if (playerActionRoutine != null) { StopCoroutine(playerActionRoutine); playerActionRoutine = null; }
        if (monsterActionRoutine != null) { StopCoroutine(monsterActionRoutine); monsterActionRoutine = null; }
        playerActionOffset = Vector3.zero;
        monsterActionOffset = Vector3.zero;

        if (stageRoot != null)
            stageRoot.SetActive(false);

        RestoreHiddenUi();
    }

    public void PlayPlayerActionLunge()
    {
        if (!isStageActive || playerVisualRoot == null) return;
        if (playerActionRoutine != null) StopCoroutine(playerActionRoutine);
        playerActionRoutine = StartCoroutine(LungeRoutine(isPlayer: true));
    }

    public void PlayMonsterActionLunge()
    {
        if (!isStageActive || monsterVisualRoot == null) return;
        if (monsterActionRoutine != null) StopCoroutine(monsterActionRoutine);
        monsterActionRoutine = StartCoroutine(LungeRoutine(isPlayer: false));
    }

    public void PlayPlayerHitRecoil()
    {
        if (!isStageActive || playerRenderer == null) return;
        if (playerActionRoutine != null) StopCoroutine(playerActionRoutine);
        playerActionRoutine = StartCoroutine(RecoilRoutine(isPlayer: true));
    }

    public void PlayMonsterHitRecoil()
    {
        if (!isStageActive || monsterRenderer == null) return;
        if (monsterActionRoutine != null) StopCoroutine(monsterActionRoutine);
        monsterActionRoutine = StartCoroutine(RecoilRoutine(isPlayer: false));
    }

    private void Update()
    {
        if (!isStageActive) return;

        float t = Time.time;
        if (playerVisualRoot != null)
        {
            float bob = Mathf.Sin(t * idleBobSpeed) * idleBobAmplitude;
            playerVisualRoot.position = playerAnchor + new Vector3(0f, bob, 0f) + playerActionOffset;
        }

        if (monsterVisualRoot != null)
        {
            float bob = Mathf.Sin(t * (idleBobSpeed * 0.9f) + 1.4f) * (idleBobAmplitude * 1.15f);
            monsterVisualRoot.position = monsterAnchor + new Vector3(0f, bob, 0f) + monsterActionOffset;
        }
    }

    private void OnDestroy()
    {
        RestoreHiddenUi();
        if (stageRoot != null)
            Destroy(stageRoot);
    }

    private void EnsureStageBuilt()
    {
        if (stageRoot != null) return;

        stageRoot = new GameObject("BattleSideViewStage");
        stageRoot.transform.SetParent(transform, false);

        // 1) 사이드뷰 원경 배경
        var bgGo = new GameObject("StageBackdrop");
        bgGo.transform.SetParent(stageRoot.transform, false);
        bgGo.transform.position = new Vector3(0f, 0.25f, 4f);
        backdropRenderer = bgGo.AddComponent<SpriteRenderer>();
        backdropRenderer.sortingOrder = -50;
        backdropRenderer.color = stageBackgroundTint;

        // 2) 사이드뷰 바닥 & 지평선 강조 라인
        var floorGo = new GameObject("StageFloor");
        floorGo.transform.SetParent(stageRoot.transform, false);
        floorGo.transform.position = new Vector3(0f, -3.55f, 1.5f);
        floorGo.transform.localScale = new Vector3(32f, 3.6f, 1f);
        var floorSr = floorGo.AddComponent<SpriteRenderer>();
        floorSr.sprite = GetSolidSprite();
        floorSr.color = floorColor;
        floorSr.sortingOrder = -20;

        var horizonGo = new GameObject("StageHorizonLine");
        horizonGo.transform.SetParent(stageRoot.transform, false);
        horizonGo.transform.position = new Vector3(0f, -1.75f, 1.2f);
        horizonGo.transform.localScale = new Vector3(32f, 0.08f, 1f);
        var horizonSr = horizonGo.AddComponent<SpriteRenderer>();
        horizonSr.sprite = GetSolidSprite();
        horizonSr.color = floorAccentColor;
        horizonSr.sortingOrder = -15;

        // 3) 플레이어 & 몬스터 발밑 그림자
        CreateShadow("PlayerShadow", new Vector3(playerAnchor.x, -1.88f, 0.5f), new Vector3(2.4f, 0.52f, 1f));
        CreateShadow("MonsterShadow", new Vector3(monsterAnchor.x, -1.88f, 0.5f), new Vector3(2.9f, 0.62f, 1f));

        // 4) 플레이어 월드 액터
        var playerGo = new GameObject("PlayerStageActor");
        playerGo.transform.SetParent(stageRoot.transform, false);
        playerGo.transform.position = playerAnchor;
        playerVisualRoot = playerGo.transform;
        var playerSpriteGo = new GameObject("Sprite");
        playerSpriteGo.transform.SetParent(playerVisualRoot, false);
        playerRenderer = playerSpriteGo.AddComponent<SpriteRenderer>();
        playerRenderer.sortingOrder = 10;

        // 5) 몬스터 월드 액터
        var monsterGo = new GameObject("MonsterStageActor");
        monsterGo.transform.SetParent(stageRoot.transform, false);
        monsterGo.transform.position = monsterAnchor;
        monsterVisualRoot = monsterGo.transform;
        var monsterSpriteGo = new GameObject("Sprite");
        monsterSpriteGo.transform.SetParent(monsterVisualRoot, false);
        monsterRenderer = monsterSpriteGo.AddComponent<SpriteRenderer>();
        monsterRenderer.sortingOrder = 10;
    }

    private void CreateShadow(string objectName, Vector3 pos, Vector3 scale)
    {
        var go = new GameObject(objectName);
        go.transform.SetParent(stageRoot.transform, false);
        go.transform.position = pos;
        go.transform.localScale = scale;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = GetShadowSprite();
        sr.color = new Color(0.01f, 0.01f, 0.03f, 0.68f);
        sr.sortingOrder = -5;
    }

    private void ApplyBackdropSprite(Sprite sprite)
    {
        if (backdropRenderer == null) return;
        backdropRenderer.sprite = sprite != null ? sprite : GetSolidSprite();
        backdropRenderer.color = sprite != null ? stageBackgroundTint : new Color(0.07f, 0.06f, 0.13f, 1f);

        Vector2 size = backdropRenderer.sprite.bounds.size;
        float targetWidth = 26f;
        float targetHeight = 14f;
        float scaleX = size.x > 0.001f ? targetWidth / size.x : 26f;
        float scaleY = size.y > 0.001f ? targetHeight / size.y : 14f;
        float uniform = Mathf.Max(scaleX, scaleY);
        backdropRenderer.transform.localScale = new Vector3(uniform, uniform, 1f);
    }

    private static void ApplyActorSprite(SpriteRenderer sr, Sprite sprite, float targetHeight, bool flipX)
    {
        if (sr == null) return;
        sr.sprite = sprite;
        sr.enabled = sprite != null;
        sr.flipX = flipX;
        if (sprite == null) return;

        float h = Mathf.Max(0.01f, sprite.bounds.size.y);
        float scale = targetHeight / h;
        sr.transform.localScale = new Vector3(scale, scale, 1f);
        // 스프라이트 피벗과 관계없이 중심 높이를 앵커에 자연스럽게 맞춤
        sr.transform.localPosition = new Vector3(0f, -sprite.bounds.center.y * scale, 0f);
    }

    private void RestoreHiddenUi()
    {
        if (hiddenUiBackground != null)
        {
            hiddenUiBackground.enabled = uiBackgroundWasEnabled;
            hiddenUiBackground = null;
        }
        hiddenUiPlayerPortrait = null;
        hiddenUiEnemyPortrait = null;
    }

    private IEnumerator LungeRoutine(bool isPlayer)
    {
        float dir = isPlayer ? 1f : -1f;
        float forwardDur = 0.11f;
        float returnDur = 0.22f;

        for (float t = 0f; t < forwardDur; t += Time.deltaTime)
        {
            float p = Mathf.Clamp01(t / forwardDur);
            float ease = 1f - (1f - p) * (1f - p);
            Vector3 offset = new Vector3(dir * 0.95f * ease, Mathf.Sin(p * Mathf.PI) * 0.18f, 0f);
            if (isPlayer) playerActionOffset = offset;
            else monsterActionOffset = offset;
            yield return null;
        }

        for (float t = 0f; t < returnDur; t += Time.deltaTime)
        {
            float p = Mathf.Clamp01(t / returnDur);
            float ease = 1f - p;
            Vector3 offset = new Vector3(dir * 0.95f * ease * ease, 0f, 0f);
            if (isPlayer) playerActionOffset = offset;
            else monsterActionOffset = offset;
            yield return null;
        }

        if (isPlayer) { playerActionOffset = Vector3.zero; playerActionRoutine = null; }
        else { monsterActionOffset = Vector3.zero; monsterActionRoutine = null; }
    }

    private IEnumerator RecoilRoutine(bool isPlayer)
    {
        SpriteRenderer sr = isPlayer ? playerRenderer : monsterRenderer;
        float dir = isPlayer ? -1f : 1f;
        float dur = 0.24f;

        for (float t = 0f; t < dur; t += Time.deltaTime)
        {
            float p = Mathf.Clamp01(t / dur);
            float decay = 1f - p;
            Vector3 offset = new Vector3(dir * 0.42f * decay + Mathf.Sin(t * 70f) * 0.08f * decay, 0f, 0f);
            if (isPlayer) playerActionOffset = offset;
            else monsterActionOffset = offset;

            if (sr != null)
                sr.color = Color.Lerp(new Color(1f, 0.42f, 0.42f, 1f), Color.white, p);
            yield return null;
        }

        if (sr != null) sr.color = Color.white;
        if (isPlayer) { playerActionOffset = Vector3.zero; playerActionRoutine = null; }
        else { monsterActionOffset = Vector3.zero; monsterActionRoutine = null; }
    }

    private static Sprite GetSolidSprite()
    {
        if (cachedSolidSprite != null) return cachedSolidSprite;
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        tex.SetPixels32(new[]
        {
            new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255),
            new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255)
        });
        tex.Apply();
        cachedSolidSprite = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 2f);
        return cachedSolidSprite;
    }

    private static Sprite GetShadowSprite()
    {
        if (cachedShadowSprite != null) return cachedShadowSprite;
        const int size = 64;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[size * size];
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - d);
                a *= a;
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        cachedShadowSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        return cachedShadowSprite;
    }
}
