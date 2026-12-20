using AlmaAscention.Combat;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace CNF.Data
{
    // 패턴 풀에서 다음 의도 뽑는 방식임. 일반 풀에만 적용되고, 특수 패턴은 그냥 항상 우선순위로 먼저 뽑음.
    public enum EPatternSelectionMode
    {
        Sequential,
        WeightedRandom
    }

    /// <summary>
    /// 몬스터의 개별 행동 패턴(Intent) 데이터 구조체.
    /// AI 담당 팀원이 이 데이터를 읽어 다음 턴 의도(SelectNextIntent)를 결정합니다.
    /// </summary>
    [Serializable]
    public class MonsterSkillPatternData
    {
        public string PatternID;
        public string PatternName;
        public EMonsterIntentType IntentType = EMonsterIntentType.Attack;

        [Header("행동 수치")]
        [Tooltip("실제 공격 전에 충전할 적 행동 횟수")]
        [Min(0)] public int ChargeTurns;
        public int BaseDamage = 8;
        public int HitCount = 1;
        public int BlockGain = 0;
        [StatusIdSelector]
        public string InflictStatusID;
        public int StatusStacks = 0;
        public bool ApplyStatusToSelf = false;
        public string SummonMonsterID;
        [Tooltip("기본 공격, 방어, 상태 부여 후 순서대로 실행")]
        public List<EnemyEffectSO> Effects = new();
        [Min(0)] public int MaxUsesPerBattle;
        [Range(0, 1)] public float MinHPRatioCondition;
        [Min(0)] public int FirstOpportunity;
        public bool RequireLastSurvivor;

        [Header("AI 선택 조건 (언리얼 CNF_AIController 조건부 패턴 데이터)")]
        public float SelectionWeight = 1.0f;
        public int CooldownTurns = 0;
        [Tooltip("0이면 연속 사용 제한 없음, 1 이상이면 최대 연속 사용 횟수 제한")]
        public int MaxConsecutiveUses = 0;
        [Tooltip("특정 턴 주기마다 발동할 경우 설정 (0이면 무관). 예: 3이면 3·6·9번째 행동 기회에만 조건 통과.")]
        public int TurnModulo = 0;
        [Tooltip("체력 비율이 이 값 이하일 때만 활성화 (1.0이면 상시)")]
        [Range(0f, 1f)] public float MaxHPRatioCondition = 1.0f;

        [Header("특수 패턴 분류 (EnemyBrain)")]
        [Tooltip("true면 일반 랜덤/순차 풀이 아닌 '특수 패턴' 후보로 취급되어, 조건을 만족할 경우 우선순위에 따라 일반 풀보다 먼저 선택됩니다.")]
        public bool IsSpecialPattern = false;
        [Tooltip("조건을 만족하는 특수 패턴이 여러 개일 때, 값이 높을수록 먼저 선택됩니다.")]
        public int SpecialPriority = 0;

        [Header("연출 데이터")]
        public string AnimTriggerName = "Attack";
    }

    // 보스처럼 페이즈 여러 개 있는 몬스터용 패턴 묶음.
    [Serializable]
    public class MonsterPhaseData
    {
        public string PhaseID;
        public string PhaseName;
        [Tooltip("현재 체력 비율이 이 값 이하로 내려가면 이 페이즈로 전환됩니다. 0번 페이즈는 보통 1.0(상시)로 둡니다.")]
        [Range(0f, 1f)] public float HPRatioThreshold = 1.0f;
        public EPatternSelectionMode SelectionMode = EPatternSelectionMode.WeightedRandom;
        public List<MonsterSkillPatternData> Patterns = new();
    }

    /// <summary>
    /// 언리얼 FMonsterDataRow를 대체하는 순수 몬스터 데이터 컨테이너.
    /// </summary>
    [CreateAssetMenu(fileName = "Monster_", menuName = "CNF/Data/MonsterDataSO")]
    public class MonsterDataSO : CustomParamContainerSO
    {
        // 에디터와 테스트에서 같은 규칙으로 몬스터별 설정을 검사한다.
        public List<string> ValidateConfiguration()
        {
            var errors = new List<string>();
            var phases = GetEffectivePhases();
            var patternIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            float previousThreshold = 1f;
            for (int i = 0; i < phases.Count; i++)
            {
                var phase = phases[i];
                if (phase == null) { errors.Add($"페이즈 {i + 1}이 비어 있습니다."); continue; }
                if (i == 0 && phase.HPRatioThreshold != 1f)
                    errors.Add("첫 페이즈의 체력 기준은 1이어야 합니다.");
                if (phase.HPRatioThreshold > previousThreshold || phase.HPRatioThreshold < 0f)
                    errors.Add($"{phase.PhaseName}: 체력 기준은 이전 페이즈 이하이고 0 이상이어야 합니다.");
                previousThreshold = phase.HPRatioThreshold;
                if (Passive) continue;
                if (phase.Patterns == null || phase.Patterns.Count == 0)
                {
                    errors.Add($"{phase.PhaseName}: 패턴이 없습니다.");
                    continue;
                }

                foreach (var pattern in phase.Patterns)
                {
                    if (pattern == null) { errors.Add($"{phase.PhaseName}: 빈 패턴이 있습니다."); continue; }
                    if (pattern.MinHPRatioCondition > pattern.MaxHPRatioCondition)
                        errors.Add($"{pattern.PatternID}: 체력 조건 범위가 잘못되었습니다.");
                    if (string.IsNullOrWhiteSpace(pattern.PatternID) || !patternIds.Add(pattern.PatternID))
                        errors.Add($"{phase.PhaseName}: 패턴 ID가 비었거나 중복됩니다 ({pattern.PatternID}).");
                }
            }
            return errors;
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            if (string.IsNullOrEmpty(MonsterID)) return;
            foreach (var error in ValidateConfiguration())
                Debug.LogWarning($"몬스터 '{MonsterID}': {error}", this);
        }
#endif
        [Header("1. 기본 식별 정보")]
        public string MonsterID;
        [Header("행동 및 기믹")]
        public EnemyBehaviorSO Behavior;
        public List<EnemyMechanicSO> Mechanics = new();
        [Tooltip("장치, 자판기 등 스스로 행동하지 않는 개체")]
        public bool Passive;
        [Tooltip("전투 시작 시 함께 배치할 개체. 중복 등록 가능")]
        public List<MonsterDataSO> Companions = new();
        [Header("몬스터 정보")]
        public string MonsterName;
        public EMonsterGrade Grade = EMonsterGrade.Normal;
        public int StageAppearance = 1;

        [Header("2. 기본 스탯")]
        public int MinHP = 40;
        public int MaxHP = 46;
        public int InitialBlock = 0;

        [Header("3. 외형 및 프리팹 참조")]
        public GameObject CharacterPrefab;
        public Sprite PortraitOrSprite;

        [Header("4. AI 행동 패턴 목록 (페이즈 미사용 몬스터의 기본/호환 경로)")]
        public List<MonsterSkillPatternData> Patterns = new();

        [Header("5. 보스 페이즈 목록 (설정 시 Patterns 대신 사용됨)")]
        [Tooltip("비어 있으면 Patterns를 체력 비율 1.0짜리 단일 페이즈로 취급합니다 (기존 에셋 호환 경로).")]
        public List<MonsterPhaseData> Phases = new();

        [NonSerialized] private List<MonsterPhaseData> _fallbackPhaseCache;

        // Phases 있으면 그거 그대로 쓰고, 없으면 기존 Patterns를 페이즈 하나로 감싸서 돌려줌.
        // (페이즈 없는 옛날 에셋 호환용임)
        public IReadOnlyList<MonsterPhaseData> GetEffectivePhases()
        {
            if (Phases != null && Phases.Count > 0)
                return Phases;

            if (_fallbackPhaseCache == null || _fallbackPhaseCache.Count == 0)
            {
                _fallbackPhaseCache = new List<MonsterPhaseData>(1) { new MonsterPhaseData() };
            }

            var fallback = _fallbackPhaseCache[0];
            fallback.PhaseID = "Default";
            fallback.PhaseName = MonsterName;
            fallback.HPRatioThreshold = 1.0f;
            fallback.SelectionMode = EPatternSelectionMode.WeightedRandom;
            fallback.Patterns = Patterns ??= new List<MonsterSkillPatternData>();

            return _fallbackPhaseCache;
        }
    }
}
