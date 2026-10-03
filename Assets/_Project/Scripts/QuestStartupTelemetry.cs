#if UNITY_ANDROID && !UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.XR;
using Unity.XR.CoreUtils;

/// <summary>Bounded read-only startup diagnostics for the standalone height/door test.</summary>
public sealed class QuestStartupTelemetry : MonoBehaviour
{
    readonly HashSet<Collider> contacts=new HashSet<Collider>();
    float expires;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Initialize()
    {
        var origin=FindFirstObjectByType<XROrigin>();
        if(origin && origin.gameObject.scene.name=="Maingame_MR")origin.gameObject.AddComponent<QuestStartupTelemetry>();
    }
    static string Path(Transform t)=>t.parent?Path(t.parent)+"/"+t.name:t.name;
    IEnumerator Start()
    {
        expires=Time.realtimeSinceStartup+180;
        var origin=GetComponent<XROrigin>();
        foreach(var d in UnityEngine.InputSystem.InputSystem.devices)Debug.Log($"[QuestStartup] INPUT_DEVICE name={d.name} layout={d.layout} usages={d.usages}");
        int simulators=0;
        foreach(var b in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            if(b && b.GetType().Name.Contains("Simulator"))simulators++;
        Debug.Log($"[QuestStartup] simulatorComponents={simulators} cameraComponents={string.Join(",",System.Array.ConvertAll(origin.Camera.GetComponents<Component>(), c=>c?c.GetType().Name:"MISSING"))}");
        while(Time.realtimeSinceStartup<expires)
        {
            var s=new StringBuilder($"[QuestStartup] scene={gameObject.scene.name} origin={transform.position:F3} scale={transform.lossyScale:F3} requested={origin.RequestedTrackingOriginMode} current={origin.CurrentTrackingOriginMode} offset={origin.CameraFloorOffsetObject.transform.localPosition:F3} headLocal={origin.Camera.transform.localPosition:F3} headWorld={origin.Camera.transform.position:F3}");
            var subs=new List<XRInputSubsystem>();SubsystemManager.GetSubsystems(subs);
            foreach(var sub in subs)s.Append($" subsystem={sub.subsystemDescriptor.id} running={sub.running} mode={sub.GetTrackingOriginMode()} supported={sub.GetSupportedTrackingOriginModes()}");
            foreach(var node in new[]{XRNode.Head,XRNode.LeftHand,XRNode.RightHand})
            {
                var d=InputDevices.GetDeviceAtXRNode(node);d.TryGetFeatureValue(CommonUsages.isTracked,out bool tracked);d.TryGetFeatureValue(CommonUsages.devicePosition,out Vector3 p);d.TryGetFeatureValue(CommonUsages.deviceRotation,out Quaternion q);
                s.Append($" {node} device={d.name} valid={d.isValid} tracked={tracked} rawGrip={p:F3} rot={q.eulerAngles:F1}");
            }
            foreach(var t in origin.GetComponentsInChildren<Transform>(true))
                if(t.name=="Left Controller"||t.name=="Right Controller")s.Append($" {t.name} local={t.localPosition:F3} rot={t.localEulerAngles:F1}");
            var cc=GetComponent<CharacterController>();s.Append($" ccHeight={cc.height:F3} center={cc.center:F3} grounded={cc.isGrounded}");
            var ray=origin.Camera.transform.position;
            foreach(var hit in Physics.RaycastAll(ray,Vector3.down,5,~0,QueryTriggerInteraction.Ignore))
                if(!hit.transform.IsChildOf(transform))s.Append($" floor={Path(hit.transform)} y={hit.point.y:F3} eyeHeight={ray.y-hit.point.y:F3}");
            Debug.Log(s.ToString());
            yield return new WaitForSecondsRealtime(Time.realtimeSinceStartup<expires-170?.25f:5);
        }
        Destroy(this);
    }
    void OnControllerColliderHit(ControllerColliderHit hit)
    {
        if(contacts.Count<32 && contacts.Add(hit.collider))Debug.Log($"[QuestStartup] CONTACT {Path(hit.transform)} {hit.collider.GetType().Name} point={hit.point:F3} normal={hit.normal:F3}");
    }
}
#endif
