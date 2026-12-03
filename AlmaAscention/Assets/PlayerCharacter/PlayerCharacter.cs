using CNF.AbilitySystem;
using UnityEngine;

/// <summary>Shared player identity, presentation and combat state for terminal and battle scenes.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(StatusController), typeof(PlayerCharacterController))]
public sealed class PlayerCharacter : MonoBehaviour
{
    [SerializeField] private SpriteRenderer spriteRenderer;

    public StatusController Status => GetComponent<StatusController>();
    public Sprite Portrait => spriteRenderer != null ? spriteRenderer.sprite : null;

    public void SetMovementEnabled(bool enabled)
    {
        GetComponent<PlayerCharacterController>().enabled = enabled;
        if (!enabled && TryGetComponent<PlayerCharacterAnimation>(out var animation))
            animation.SetMovement(Vector2.zero, 0);
    }

    public void PrepareForBattle(int currentHP, int maxHP, int maxMana = 3)
    {
        SetMovementEnabled(false);
        // Battle presents this character through the HUD portrait rather than a world sprite.
        if (spriteRenderer != null) spriteRenderer.enabled = false;
        Status.TeamID = 0;
        Status.ClearBattleStatuses();
        Status.InitializeStats(currentHP, maxHP, maxMana);
    }
}
