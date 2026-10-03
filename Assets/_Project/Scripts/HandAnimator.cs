using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;

public class HandAnimator : MonoBehaviour
{
    [SerializeField] private XRInputValueReader<float> m_TriggerInput;
    [SerializeField] private XRInputValueReader<float> m_GripInput;
    [SerializeField] private Animator animator;

    private void Update()
    {
        if (animator == null)
            return;

        animator.SetFloat("Trigger", m_TriggerInput.ReadValue());
        animator.SetFloat("Grip", m_GripInput.ReadValue());
    }
}