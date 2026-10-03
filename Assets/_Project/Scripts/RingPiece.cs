using System;
using System.Collections;
using UnityEngine;

public class RingPiece : MonoBehaviour
{
    [SerializeField] private float stepAngle = 45f;
    [SerializeField] private float rotationSpeed = 360f;

    private Quaternion solvedRotation;
    private int currentStep;
    private int stepsCount;
    private bool isRotating;
    private bool interactionEnabled = true;
    private RingPuzzleController controller;

    public bool IsSolved => currentStep == 0 && !isRotating;
    public bool IsRotating => isRotating;
    public int CurrentStep => currentStep;
    public int StepsCount => stepsCount;
    public bool CanInteract => interactionEnabled && !isRotating && isActiveAndEnabled && (!controller || controller.InteractionEnabled);
    public void SetInteractionEnabled(bool value) => interactionEnabled = value;
    public event Action<RingPiece> Rotated;

    private void Awake()
    {
        controller = GetComponentInParent<RingPuzzleController>();
        // Текущее выровненное положение считается правильным
        solvedRotation = transform.localRotation;
        stepsCount = Mathf.RoundToInt(360f / stepAngle);
    }

    private void Start()
    {
        Scramble();
    }
    public void RotateOneStep(int direction) => TryRotateOneStep(direction);

    public bool TryRotateOneStep(int direction)
    {
        if (!CanInteract || direction == 0)
            return false;

        currentStep += direction > 0 ? 1 : -1;
        currentStep = (currentStep % stepsCount + stepsCount) % stepsCount;

        Quaternion targetRotation =
            solvedRotation * Quaternion.Euler(0f, currentStep * stepAngle, 0f);

        isRotating = true;
        StartCoroutine(RotateSmoothly(targetRotation));
        return true;
    }

    private void Scramble()
    {
        // От 1 до 7 — кольцо точно не останется в правильном положении
        currentStep = UnityEngine.Random.Range(1, stepsCount);

        transform.localRotation =
            solvedRotation * Quaternion.Euler(0f, currentStep * stepAngle, 0f);
    }

    private IEnumerator RotateSmoothly(Quaternion targetRotation)
    {
        isRotating = true;

        Quaternion startRotation = transform.localRotation;
        float angle = Quaternion.Angle(startRotation, targetRotation);
        float duration = angle / rotationSpeed;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;

            transform.localRotation = Quaternion.Slerp(
                startRotation,
                targetRotation,
                Mathf.SmoothStep(0f, 1f, elapsed / Mathf.Max(0.02f, duration))
            );

            yield return null;
        }

        transform.localRotation = targetRotation;
        isRotating = false;

        Rotated?.Invoke(this);
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        if (isRotating)
            transform.localRotation = solvedRotation * Quaternion.Euler(0f, currentStep * stepAngle, 0f);
        isRotating = false;
    }
}
