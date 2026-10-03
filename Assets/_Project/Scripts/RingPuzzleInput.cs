using UnityEngine;
using UnityEngine.InputSystem;

public class RingPuzzleInput : MonoBehaviour
{
    [SerializeField] private Camera playerCamera;
    [SerializeField] private float swipeThreshold = 40f;

    private RingPiece selectedRing;
    private Vector2 pointerStart;

    private void Awake()
    {
        if (playerCamera == null)
            playerCamera = Camera.main;
    }

    private void Update()
    {
#if UNITY_EDITOR
        if (Touchscreen.current != null)
        {
            var touch = Touchscreen.current.primaryTouch;

            if (touch.press.wasPressedThisFrame)
            {
                BeginPointer(touch.position.ReadValue());
                return;
            }

            if (touch.press.wasReleasedThisFrame)
            {
                EndPointer(touch.position.ReadValue());
                return;
            }
        }

        if (Mouse.current != null)
        {
            if (Mouse.current.leftButton.wasPressedThisFrame)
                BeginPointer(Mouse.current.position.ReadValue());

            if (Mouse.current.leftButton.wasReleasedThisFrame)
                EndPointer(Mouse.current.position.ReadValue());
        }
#endif
    }

    private void BeginPointer(Vector2 screenPosition)
    {
        pointerStart = screenPosition;
        selectedRing = null;

        if (playerCamera == null)
            return;

        Ray ray = playerCamera.ScreenPointToRay(screenPosition);
        RaycastHit[] hits = Physics.RaycastAll(ray, 30f, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in hits)
        {
            RingPiece ring = hit.collider.GetComponent<RingPiece>();

            if (ring == null)
                ring = hit.collider.GetComponentInParent<RingPiece>();

            if (ring != null && ring.CanInteract)
            {
                var xr = ring.GetComponent<RingXRInput>();
                if (xr && xr.IsXRHovered) return;
                selectedRing = ring;
                break;
            }
            // An opaque collider blocks the pointer, just as it blocks an XR ray.
            break;
        }
    }

    private void EndPointer(Vector2 screenPosition)
    {
        if (selectedRing == null)
            return;

        float horizontalMovement = screenPosition.x - pointerStart.x;
        int direction;

        if (Mathf.Abs(horizontalMovement) < swipeThreshold)
            direction = 1;
        else
            direction = horizontalMovement > 0f ? 1 : -1;

        var xr = selectedRing.GetComponent<RingXRInput>();
        if (!xr || !xr.IsXRHovered) selectedRing.TryRotateOneStep(direction);
        selectedRing = null;
    }

    private void OnDisable() => selectedRing = null;
}
