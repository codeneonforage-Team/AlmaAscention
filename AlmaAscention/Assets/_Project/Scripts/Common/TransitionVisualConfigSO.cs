using UnityEngine;

public enum ETransitionEffectType
{
    FloorAscend = 1,     // 1. 층 이동 (옆면 계단이 내려가며 올라가는 느낌)
    BattleStart = 2,     // 2. 일반 전투 시작 (연극 커튼 좌우 개방 + 줌인)
    EventStart = 3,      // 3. 이벤트 시작 (? 와 ! 띠용 튀어나와 충돌)
    RestStart = 4,       // 4. 휴식 시작 (텐트 펴짐 + 모닥불 점화)
    BossBattleStart = 5, // 5. 챕터 보스 전투 돌입 (커튼 개방 + 뿔 달린 보라색 머리 입 속으로 줌인)
    BattleEnd = 6,       // 6. 전투 종료 (열려 있던 좌우 커튼 닫힘)
    NextChapter = 7      // 7. 다음 장 이동 (정면 원근 계단을 올라가는 느낌)
}

/// <summary>
/// 7종 화면 전환 연출의 스프라이트·효과음·속도를 커스터마이징하는 설정 에셋.
/// Resources/GameData/TransitionVisualConfig 위치에 에셋을 생성해 두면 자동 적용되며,
/// 비어 있는 슬롯은 내장 프로시저럴 비주얼로 자동 대체됩니다.
/// </summary>
[CreateAssetMenu(fileName = "TransitionVisualConfig", menuName = "CNF/Transitions/TransitionVisualConfigSO")]
public sealed class TransitionVisualConfigSO : ScriptableObject
{
    [Header("공통 속도 배율 (1.0 = 기본 속도)")]
    [Min(0.25f)] public float DurationScale = 1f;

    [Header("1. 층 이동 (옆면 계단)")]
    public Sprite SideStairsSprite;
    public AudioClip FloorAscendSFX;

    [Header("2 & 6. 연극 커튼 (전투 시작 / 종료)")]
    public Sprite LeftCurtainSprite;
    public Sprite RightCurtainSprite;
    public Sprite CurtainValanceSprite;
    public AudioClip CurtainOpenSFX;
    public AudioClip CurtainCloseSFX;

    [Header("3. 이벤트 시작 (? 와 ! 충돌)")]
    public Sprite EventQuestionSprite;
    public Sprite EventExclamationSprite;
    public AudioClip EventCollideSFX;

    [Header("4. 휴식 시작 (텐트 & 모닥불)")]
    public Sprite TentSprite;
    public Sprite CampfireSprite;
    public AudioClip RestCampfireSFX;

    [Header("5. 챕터 보스 돌입 (뿔 달린 보라색 머리)")]
    public Sprite BossHeadUpperSprite;
    public Sprite BossHeadJawSprite;
    public AudioClip BossRoarZoomSFX;

    [Header("7. 다음 장 이동 (정면 계단)")]
    public Sprite FrontStairsSprite;
    public AudioClip NextChapterSFX;
}
