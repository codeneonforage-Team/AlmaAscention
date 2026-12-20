using CNF.AbilitySystem;
using CNF.Data;
using UnityEngine;

namespace AlmaAscention.Combat
{
    [CreateAssetMenu(menuName = "CNF/Combat/Mechanics/Device Armor")]
    public sealed class DeviceArmorSO : EnemyMechanicSO
    {
        public MonsterDataSO Device;
        [Min(0)] public int DamageLimit = 1;
        [Min(1)] public int ExposedRounds = 2;
        public string CleansePlayerStatus;
        public override EnemyMechanic CreateRuntime() => new Armor(this);

        private sealed class Armor : EnemyMechanic
        {
            private readonly DeviceArmorSO config;
            private EnemyRuntime device;
            private int recoveryRound;

            public Armor(DeviceArmorSO config) => this.config = config;
            private bool Protected => device != null && device.Status.IsAlive;
            public override string Description => Protected
                ? $"피해 상한 {config.DamageLimit} · {device.Data.MonsterName} 파괴" : "장갑 해제";

            public override void OnSpawn()
            {
                if (config.Device != null && config.Device != Owner.Data)
                    device = Battle.Summon(config.Device);
            }

            public override int ModifyHit(StatusController attacker, int damage) =>
                Protected ? Mathf.Min(config.DamageLimit, damage) : damage;

            public override void OnDeath(EnemyRuntime victim, StatusController killer)
            {
                if (victim == Owner && Protected)
                {
                    device.Status.TakeDirectDamage(device.Status.CurrentHP);
                    return;
                }
                if (victim != device) return;
                recoveryRound = Battle.RoundNumber + config.ExposedRounds;
                Owner.Status.AddStatus(StatusKeys.Stunned, 1);
                if (!string.IsNullOrWhiteSpace(config.CleansePlayerStatus))
                    Battle.Player.SetStatus(config.CleansePlayerStatus, 0);
            }

            public override void OnRoundStart(int round)
            {
                if (!Protected && round >= recoveryRound) OnSpawn();
            }
        }
    }
}
