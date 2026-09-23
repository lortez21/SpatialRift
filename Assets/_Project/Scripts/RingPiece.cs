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

    public bool IsSolved => currentStep == 0;
    public event Action<RingPiece> Rotated;

    private void Awake()
    {
        // Текущее выровненное положение считается правильным
        solvedRotation = transform.localRotation;
        stepsCount = Mathf.RoundToInt(360f / stepAngle);
    }

    private void Start()
    {
        Scramble();
    }
     public void RotateOneStep(int direction)
    {
        if (isRotating)
            return;

        currentStep += direction;
        currentStep = (currentStep % stepsCount + stepsCount) % stepsCount;

        Quaternion targetRotation =
            solvedRotation * Quaternion.Euler(0f, currentStep * stepAngle, 0f);

        StartCoroutine(RotateSmoothly(targetRotation));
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
                elapsed / duration
            );

            yield return null;
        }

        transform.localRotation = targetRotation;
        isRotating = false;

        Rotated?.Invoke(this);
    }
}