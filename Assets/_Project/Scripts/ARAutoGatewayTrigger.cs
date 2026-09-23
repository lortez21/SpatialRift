using UnityEngine;

public class ARAutoGatewayTrigger : MonoBehaviour
{
    [Header("Settings")]
    [SerializeField] private Transform playerCamera;
    [SerializeField] private float activationDistance = 2.5f;

    [Range(1, 3)]
    [SerializeField] private int animatorAction = 1;

    [Header("Runtime Debug")]
    [SerializeField] private bool scriptRunning;
    [SerializeField] private bool actionControllerFound;
    [SerializeField] private float currentDistance;
    [SerializeField] private bool commandSent;

    private ActionController actionController;
    private Animator targetAnimator;

    private void Awake()
    {
        scriptRunning = true;

        actionController = GetComponent<ActionController>();
        actionControllerFound = actionController != null;

        if (actionController != null)
            targetAnimator = actionController.m_Animator;
    }

    private void Update()
    {
        if (playerCamera == null)
            return;

        Vector3 cameraPosition = playerCamera.position;
        Vector3 triggerPosition = transform.position;

        cameraPosition.y = 0f;
        triggerPosition.y = 0f;

        currentDistance =
            Vector3.Distance(cameraPosition, triggerPosition);

        if (!commandSent && currentDistance <= activationDistance)
        {
            commandSent = true;

            if (targetAnimator != null)
            {
                targetAnimator.ResetTrigger("Action_1");
                targetAnimator.ResetTrigger("Action_2");
                targetAnimator.ResetTrigger("Action_3");

                targetAnimator.SetTrigger(
                    "Action_" + animatorAction
                );
            }
        }
    }
}