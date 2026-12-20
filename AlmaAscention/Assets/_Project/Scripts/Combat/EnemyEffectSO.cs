using UnityEngine;

namespace AlmaAscention.Combat
{
    public abstract class EnemyEffectSO : ScriptableObject
    {
        public abstract void Execute(EnemyRuntime owner);
    }
}
