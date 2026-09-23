using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

public class ARLabPlacement : MonoBehaviour
{
    [SerializeField] private ARRaycastManager raycastManager;
    [SerializeField] private GameObject labRoot;
    [SerializeField] private Transform playerStart;
    [SerializeField] private Camera arCamera;

    private static readonly List<ARRaycastHit> Hits = new();

    private void Awake()
    {
        labRoot.SetActive(false);
    }

    private void Update()
    {
        Vector2 screenPosition;

        if (Touchscreen.current != null &&
            Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
        {
            screenPosition =
                Touchscreen.current.primaryTouch.position.ReadValue();
        }
        else if (Mouse.current != null &&
                 Mouse.current.leftButton.wasPressedThisFrame)
        {
            screenPosition = Mouse.current.position.ReadValue();
        }
        else
        {
            return;
        }

        if (!raycastManager.Raycast(
                screenPosition,
                Hits,
                TrackableType.PlaneWithinPolygon))
        {
            return;
        }

        Pose floorPose = Hits[0].pose;

        Vector3 forward = Vector3.ProjectOnPlane(
            arCamera.transform.forward,
            Vector3.up).normalized;

        if (forward.sqrMagnitude < 0.001f)
        {
            forward = Vector3.forward;
        }

        Vector3 targetPosition = new Vector3(
            arCamera.transform.position.x,
            floorPose.position.y,
            arCamera.transform.position.z);

        Quaternion targetRotation =
            Quaternion.LookRotation(forward, Vector3.up);

        Quaternion rotationDifference =
            targetRotation * Quaternion.Inverse(playerStart.rotation);

        labRoot.transform.rotation =
            rotationDifference * labRoot.transform.rotation;

        labRoot.transform.position +=
            targetPosition - playerStart.position;

        labRoot.SetActive(true);
        enabled = false;
    }
}