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
    }

    private void BeginPointer(Vector2 screenPosition)
    {
        pointerStart = screenPosition;
        selectedRing = null;

        if (playerCamera == null)
            return;

        Ray ray = playerCamera.ScreenPointToRay(screenPosition);
        RaycastHit[] hits = Physics.RaycastAll(ray, 100f);

        foreach (RaycastHit hit in hits)
        {
            RingPiece ring = hit.collider.GetComponent<RingPiece>();

            if (ring == null)
                ring = hit.collider.GetComponentInParent<RingPiece>();

            if (ring != null)
            {
                selectedRing = ring;
                Debug.Log("Выбрано кольцо: " + ring.name);
                break;
            }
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

        selectedRing.RotateOneStep(direction);
        selectedRing = null;
    }
}