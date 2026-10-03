using UnityEngine;

public class TomographAnimationEventRelay : MonoBehaviour
{
    [SerializeField]
    private RingPuzzleController ringPuzzleController;

    [SerializeField]
    private Animator tomographAnimator;

    [SerializeField]
    private string scanStateName = "Tomograph_Scan";

    // 8 секунд из общей длины клипа 20.5 секунды.
    [SerializeField, Range(0f, 1f)]
    private float disintegrationMoment = 0.39025f;

    private int scanStateHash;
    private bool eventSent;

    private void Awake()
    {
        if (tomographAnimator == null)
            tomographAnimator = GetComponent<Animator>();

        scanStateHash = Animator.StringToHash(scanStateName);
    }

    private void Update()
    {
        if (eventSent ||
            tomographAnimator == null ||
            ringPuzzleController == null)
        {
            return;
        }

        AnimatorStateInfo state =
            tomographAnimator.GetCurrentAnimatorStateInfo(0);

        bool scanIsActive =
            state.shortNameHash == scanStateHash;

        if (!scanIsActive)
            return;

        if (state.normalizedTime < disintegrationMoment)
            return;

        eventSent = true;

        Debug.Log(
            "Доска достигла положения внутри томографа. " +
            "Запускается распад колец."
        );

        ringPuzzleController
            .BeginDisintegrationFromAnimationEvent();
    }
}