using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class Interactable : MonoBehaviour
{
    public enum RangeShape { Circle, Rectangle }

    [SerializeField] private RangeShape shape;
    [SerializeField] private Vector2 offset;
    [SerializeField, Min(0)] private float radius = 1.5f;
    [SerializeField] private Vector2 size = new Vector2(2, 1);
    [SerializeField] private bool canInteract = true;

    public event Action<PlayerCharacter> OnInteract;
    private static readonly List<Interactable> active = new List<Interactable>();
    private Vector2 Center => (Vector2)transform.position + offset;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRegistry() => active.Clear();

    private void OnEnable() => active.Add(this);
    private void OnDisable() => active.Remove(this);
    public void SetInteractable(bool value) => canInteract = value;

    public bool IsInRange(Vector2 position)
    {
        if (!canInteract || !isActiveAndEnabled) return false;
        Vector2 delta = position - Center;
        return shape == RangeShape.Circle
            ? delta.sqrMagnitude <= radius * radius
            : Mathf.Abs(delta.x) <= size.x * .5f && Mathf.Abs(delta.y) <= size.y * .5f;
    }

    public static Interactable FindNearest(Vector2 position)
    {
        Interactable nearest = null;
        float best = float.PositiveInfinity;
        foreach (var target in active)
        {
            if (target.OnInteract == null || !target.IsInRange(position)) continue;
            float distance = (target.Center - position).sqrMagnitude;
            if (distance >= best) continue;
            best = distance;
            nearest = target;
        }
        return nearest;
    }

    public void Interact(PlayerCharacter player)
    {
        if (player != null && IsInRange(player.transform.position))
            OnInteract?.Invoke(player);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        if (shape == RangeShape.Circle) Gizmos.DrawWireSphere(Center, radius);
        else Gizmos.DrawWireCube(Center, size);
    }
}
