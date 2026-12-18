using UnityEngine;
using UnityEngine.Events;

[DisallowMultipleComponent]
[RequireComponent(typeof(Interactable))]
public sealed class TerminalNpc : MonoBehaviour
{
    [SerializeField] private UnityEvent<PlayerCharacter> onInteract = new UnityEvent<PlayerCharacter>();
    private Interactable interactable;

    private void Awake() => interactable = GetComponent<Interactable>();
    private void OnEnable() => interactable.OnInteract += onInteract.Invoke;
    private void OnDisable() => interactable.OnInteract -= onInteract.Invoke;
}
