using UnityEngine;

public class ARAutoDoor : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Transform playerCamera;
    [SerializeField] private Animator doorAnimator;

    [Header("Distances")]
    [SerializeField] private float openDistance = 2.2f;
    [SerializeField] private float closeDistance = 3f;

    private bool isOpen;

    private static readonly int OpenTrigger =
        Animator.StringToHash("Action_1");

    private static readonly int CloseTrigger =
        Animator.StringToHash("Action_2");

    private void Awake()
    {
        if (doorAnimator == null)
            doorAnimator = GetComponent<Animator>();

        if (playerCamera == null && Camera.main != null)
            playerCamera = Camera.main.transform;
    }

    private void Update()
    {
        if (doorAnimator == null)
            return;

        if (playerCamera == null)
        {
            if (Camera.main == null)
                return;

            playerCamera = Camera.main.transform;
        }

        Vector3 playerPosition = playerCamera.position;
        Vector3 doorPosition = transform.position;

        // Высота не влияет на расстояние
        playerPosition.y = doorPosition.y;

        float distance = Vector3.Distance(playerPosition, doorPosition);

        if (!isOpen && distance <= openDistance)
        {
            doorAnimator.ResetTrigger(CloseTrigger);
            doorAnimator.SetTrigger(OpenTrigger);
            isOpen = true;
        }
        else if (isOpen && distance >= closeDistance)
        {
            doorAnimator.ResetTrigger(OpenTrigger);
            doorAnimator.SetTrigger(CloseTrigger);
            isOpen = false;
        }
    }
}