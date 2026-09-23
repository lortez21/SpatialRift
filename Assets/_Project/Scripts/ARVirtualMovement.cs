using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
public class ARVirtualMovement : MonoBehaviour
{
    [SerializeField] private Transform viewCamera;
    [SerializeField] private float moveSpeed = 2f;

    private CharacterController characterController;

    private void Awake()
    {
        characterController = GetComponent<CharacterController>();

        if (viewCamera == null && Camera.main != null)
            viewCamera = Camera.main.transform;
    }

    private void Update()
    {
        Vector2 input = Vector2.zero;

        // Будущий экранный джойстик
        if (Gamepad.current != null)
            input = Gamepad.current.leftStick.ReadValue();

#if UNITY_EDITOR
        // В редакторе проверяем движение стрелками
        if (Keyboard.current != null)
        {
            Vector2 keyboardInput = Vector2.zero;

            if (Keyboard.current.leftArrowKey.isPressed)
                keyboardInput.x -= 1;

            if (Keyboard.current.rightArrowKey.isPressed)
                keyboardInput.x += 1;

            if (Keyboard.current.downArrowKey.isPressed)
                keyboardInput.y -= 1;

            if (Keyboard.current.upArrowKey.isPressed)
                keyboardInput.y += 1;

            if (keyboardInput.sqrMagnitude > 0)
                input = keyboardInput.normalized;
        }
#endif

        if (viewCamera == null)
            return;

        Vector3 forward = viewCamera.forward;
        Vector3 right = viewCamera.right;

        forward.y = 0;
        right.y = 0;

        forward.Normalize();
        right.Normalize();

        Vector3 direction = forward * input.y + right * input.x;

        if (direction.sqrMagnitude > 1)
            direction.Normalize();

        characterController.Move(
            direction * moveSpeed * Time.deltaTime
        );
    }
}