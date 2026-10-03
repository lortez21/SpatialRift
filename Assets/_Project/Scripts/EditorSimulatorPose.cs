#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using Unity.XR.CoreUtils;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

/// <summary>No XR input subsystem means XROrigin never applies CameraYOffset.
/// Give only the desktop simulator a floor offset; real HMD tracking is untouched.</summary>
public sealed class EditorSimulatorPose : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Initialize()
    {
        if (!FindFirstObjectByType<XRInteractionSimulator>()) return;
        var origin = FindFirstObjectByType<XROrigin>();
        if (origin) origin.gameObject.AddComponent<EditorSimulatorPose>().hideFlags = HideFlags.DontSave;
    }

    IEnumerator Start()
    {
        yield return null; // Let XROrigin and the simulator initialize first.
        var subsystems = new List<XRInputSubsystem>();
        SubsystemManager.GetSubsystems(subsystems);
        if (subsystems.Exists(s => s.running)) yield break;
        if (UnityEngine.XR.InputDevices.GetDeviceAtXRNode(XRNode.Head).isValid) yield break;
        var origin = GetComponent<XROrigin>();
        var offset = origin.CameraFloorOffsetObject.transform;
        var position = offset.localPosition;
        position.y = 1.65f;
        offset.localPosition = position;
        Debug.Log("[RealityPose] Editor simulator floor offset = 1.650m; no XR input subsystem. Quest poses are not modified.");
    }
}
#endif
