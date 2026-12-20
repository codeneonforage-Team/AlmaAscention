using System;
using UnityEngine;
using CNF.Data;
using CNF.AbilitySystem;

namespace AlmaAscention.Combat
{
    [RequireComponent(typeof(StatusController))]
    public class EnemyRuntime : MonoBehaviour
    {
        public sealed class Snapshot
        {
            internal EnemyBrain.Snapshot Brain;
            internal MonsterSkillPatternData Intent;
            internal string[] SeenPatternIds;
            internal EnemyMechanic[] Mechanics;
            internal int FirstActionRound, RemainingCharge;
            internal MonsterSkillPatternData ChargedAction;
        }

        public Snapshot CaptureSnapshot() => new Snapshot
        {
            Brain = _brain.CaptureSnapshot(),
            Intent = CurrentIntent,
            Mechanics = Array.ConvertAll(_mechanics, mechanic => mechanic.Copy()),
            FirstActionRound = FirstActionRound,
            RemainingCharge = _remainingCharge,
            ChargedAction = _chargedAction,
            SeenPatternIds = new System.Collections.Generic.List<string>(_seenPatternIds).ToArray()
        };

        public void RestoreSnapshot(Snapshot snapshot)
        {
            _brain.RestoreSnapshot(snapshot.Brain);
            CurrentIntent = snapshot.Intent;
            _mechanics = Array.ConvertAll(snapshot.Mechanics, mechanic => mechanic.Copy());
            foreach (var mechanic in _mechanics) mechanic.Bind(this);
            FirstActionRound = snapshot.FirstActionRound;
            _remainingCharge = snapshot.RemainingCharge;
            _chargedAction = snapshot.ChargedAction;
            _seenPatternIds.Clear();
            foreach (var id in snapshot.SeenPatternIds) _seenPatternIds.Add(id);
            OnIntentChanged?.Invoke(this);
        }
        public MonsterDataSO Data { get; private set; }
        public StatusController Status { get; private set; }
        public MonsterSkillPatternData CurrentIntent { get; private set; }

        public BattleFlow Battle { get; internal set; }
        public int FirstActionRound { get; internal set; }
        private EnemyMechanic[] _mechanics = Array.Empty<EnemyMechanic>();
        public System.Collections.Generic.IReadOnlyList<EnemyMechanic> Mechanics => _mechanics;

        private int FilterHit(StatusController attacker, int damage)
        {
            foreach (var mechanic in _mechanics)
            {
                damage = mechanic.ModifyHit(attacker, damage);
                if (damage <= 0) return 0;
            }
            return damage;
        }

        private MonsterSkillPatternData _chargedAction;
        private int _remainingCharge;

        private void AdvanceCharge()
        {
            if (_remainingCharge <= 0)
            {
                CurrentIntent = _chargedAction;
                _chargedAction = null;
                return;
            }
            CurrentIntent = new MonsterSkillPatternData
            {
                PatternID = _chargedAction.PatternID + "_Charge",
                PatternName = $"{_chargedAction.PatternName} 충전 · {_remainingCharge}턴",
                IntentType = EMonsterIntentType.Buff,
                BaseDamage = 0,
                HitCount = 0
            };
            _remainingCharge--;
        }

        public void ReplaceIntent(MonsterSkillPatternData intent)
        {
            _chargedAction = null;
            _remainingCharge = 0;
            CurrentIntent = intent;
            OnIntentChanged?.Invoke(this);
        }

        private EnemyBrain _brain;
        private StatusController _previewTarget;
        private readonly System.Collections.Generic.HashSet<string> _seenPatternIds = new(StringComparer.OrdinalIgnoreCase);

        // 의도가 (다시) 선택될 때마다 발생함. UI는 이 이벤트로만 다음 의도 받아가야 하고, 자기가 알아서 재추첨 걸면 안 됨.
        public event Action<EnemyRuntime> OnIntentChanged;

        public MonsterPhaseData CurrentPhase => _brain?.CurrentPhase;
        public int ActionOpportunityNumber => _brain?.ActionOpportunityNumber ?? 0;
        public string LastPatternID => _brain?.LastPatternID;
        public int ConsecutiveUseCount => _brain?.ConsecutiveUseCount ?? 0;

        public void Initialize(MonsterDataSO data, StatusController status, StatusController previewTarget, System.Random random)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (status == null) throw new ArgumentNullException(nameof(status));

            Data = data;
            Status = status;
            _previewTarget = previewTarget;
            _brain = new EnemyBrain(data, random, this);
            var mechanics = new System.Collections.Generic.List<EnemyMechanic>();
            foreach (var config in data.Mechanics)
            {
                if (config == null) continue;
                var mechanic = config.CreateRuntime();
                mechanic.Bind(this);
                mechanics.Add(mechanic);
            }
            _mechanics = mechanics.ToArray();
            status.IncomingHitFilter = FilterHit;
            _seenPatternIds.Clear();
            _chargedAction = null;
            _remainingCharge = 0;
            CurrentIntent = null;
        }

        public int GetCooldownRemaining(string patternId) => _brain?.GetCooldownRemaining(patternId) ?? 0;

        // 현재 체력 비율로 다음 의도 고르고 예고(announce)함.
        // 전투 시작하고 첫 의도 뽑을 때랑, 매 행동 끝나고 다음 의도 뽑을 때 둘 다 이거 씀.
        public void SelectAndAnnounceNextIntent()
        {
            if (_brain == null || Status == null) return;

            // 8번 쐐기 말뚝 연동: LockNextIntentOnce 상태가 걸려 있으면 이번 턴 행동을 다음 턴에도 그대로 반복
            int lockStacks = Status.GetStatus(StatusKeys.LockNextIntentOnce);
            if (CurrentIntent != null && lockStacks > 0)
            {
                Status.SetStatus(StatusKeys.LockNextIntentOnce, lockStacks - 1);
                string lockedKey = !string.IsNullOrEmpty(CurrentIntent.PatternID) ? CurrentIntent.PatternID : CurrentIntent.PatternName;
                if (!string.IsNullOrEmpty(lockedKey))
                    _seenPatternIds.Add(lockedKey);
                Status.SetStatus(StatusKeys.RepeatActionMark, 1);
                OnIntentChanged?.Invoke(this);
                return;
            }

            float ratio = Status.MaxHP > 0 ? (float)Status.CurrentHP / Status.MaxHP : 0f;
            var previous = CurrentPhase;
            if (_chargedAction != null)
                AdvanceCharge();
            else
            {
                CurrentIntent = _brain.SelectNextPattern(ratio);
                if (CurrentIntent != null && CurrentIntent.ChargeTurns > 0)
                {
                    _chargedAction = CurrentIntent;
                    _remainingCharge = CurrentIntent.ChargeTurns;
                    AdvanceCharge();
                }
            }
            if (previous != CurrentPhase)
                foreach (var mechanic in _mechanics) mechanic.OnPhaseEntered(CurrentPhase);

            // 14번 재액의 단안경 연동: 이번 전투에서 이미 한 번 선택/수행했던 행동을 다시 예고할 때 RepeatActionMark 부여
            if (CurrentIntent != null)
            {
                string patKey = !string.IsNullOrEmpty(CurrentIntent.PatternID) ? CurrentIntent.PatternID : CurrentIntent.PatternName;
                bool isRepeated = !string.IsNullOrEmpty(patKey) && !_seenPatternIds.Add(patKey);
                Status.SetStatus(StatusKeys.RepeatActionMark, isRepeated ? 1 : 0);
            }
            else
            {
                Status.SetStatus(StatusKeys.RepeatActionMark, 0);
            }

            OnIntentChanged?.Invoke(this);
        }

        public bool IsIntentAttacking()
        {
            if (CurrentIntent == null) return false;
            switch (CurrentIntent.IntentType)
            {
                case EMonsterIntentType.Attack:
                case EMonsterIntentType.MultiAttack:
                case EMonsterIntentType.AttackAndDefend:
                case EMonsterIntentType.AttackAndDebuff:
                    return true;
                default:
                    return false;
            }
        }

        // 지금 예고된 의도, 한 타당 최종 예상 피해임 (공격자/대상 상태이상 반영됨).
        public int GetPreviewDamagePerHit()
        {
            if (CurrentIntent == null || CurrentIntent.BaseDamage <= 0 || Status == null) return 0;
            return DamageCalculator.CalculateDamage(CurrentIntent.BaseDamage, Status, _previewTarget, ignoreStunCheck: true);
        }

        public int GetPreviewHitCount() => CurrentIntent != null ? Mathf.Max(0, CurrentIntent.HitCount) : 0;

        // 지금 예고된 의도의 예상 방어도 획득량 (민첩/손상 반영됨).
        public int GetPreviewBlock()
        {
            if (CurrentIntent == null || CurrentIntent.BlockGain <= 0 || Status == null) return 0;
            return DamageCalculator.CalculatePreviewBlock(CurrentIntent.BlockGain, Status);
        }

        private void OnDestroy()
        {
            if (Status != null && Status.IncomingHitFilter == FilterHit)
                Status.IncomingHitFilter = null;
            OnIntentChanged = null;
        }
    }
}
