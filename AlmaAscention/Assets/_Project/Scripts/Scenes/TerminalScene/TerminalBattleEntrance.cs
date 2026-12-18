using UnityEngine;

[RequireComponent(typeof(Interactable))]
public sealed class TerminalBattleEntrance : MonoBehaviour
{
    [SerializeField] private string battleScene = "BattleScene";
    private Interactable interactable;

    private void Awake() => interactable = GetComponent<Interactable>();
    private void OnEnable() => interactable.OnInteract += EnterBattle;
    private void OnDisable() => interactable.OnInteract -= EnterBattle;

    private void EnterBattle(PlayerCharacter player)
    {
        player.SetMovementEnabled(false);
        SceneFadeTransition.Go(battleScene);
    }
}
