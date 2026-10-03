#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Unity.XR.CoreUtils;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;

// Runtime-only diagnostic: uses the existing locomotion provider, not transform teleportation.
public sealed class QuestStartupPlayProbe : MonoBehaviour
{
    public bool gatewayRoute;
    readonly HashSet<Collider> contacts = new HashSet<Collider>();
    static string Path(Transform t) => t.parent ? Path(t.parent)+"/"+t.name : t.name;
    void OnControllerColliderHit(ControllerColliderHit hit)
    {
        if(contacts.Add(hit.collider))
            Debug.Log($"[QuestWalk] CONTACT {Path(hit.transform)} {hit.collider.GetType().Name} point={hit.point:F4} normal={hit.normal:F3} direction={hit.moveDirection:F3}");
    }
    IEnumerator Start()
    {
        var origin=GetComponent<XROrigin>();
        var move=GetComponentInChildren<ContinuousMoveProvider>();
        var left=move.leftHandMoveInput;var right=move.rightHandMoveInput;
        var lm=left.inputSourceMode;var rm=right.inputSourceMode;
        var lv=left.manualValue;var rv=right.manualValue;
        Debug.Log($"[QuestWalk] BEGIN origin={transform.position:F4} head={origin.Camera.transform.position:F4}");
        try
        {
            left.inputSourceMode=right.inputSourceMode=XRInputValueReader.InputSourceMode.ManualValue;
            right.manualValue=Vector2.zero;left.manualValue=new Vector2(0,.4f);
            Vector3[] targets=gatewayRoute ? new[]{new Vector3(-2.7365f,0,-21.684f),new Vector3(-2.7365f,0,-12f)} : new[]{new Vector3(3,0,-21.684f)};
            float log=0;
            foreach(var target in targets)
            {
                float end=Time.time+12;
                while(Time.time<end && transform.position.y>-.5f)
                {
                    var delta=target-transform.position;delta.y=0;if(delta.magnitude<.06f)break;
                    var f=origin.Camera.transform.forward;f.y=0;f.Normalize();var r=Vector3.Cross(Vector3.up,f);
                    left.manualValue=new Vector2(Vector3.Dot(delta.normalized,r),Vector3.Dot(delta.normalized,f))*.4f;
                    if(Time.time>=log){log=Time.time+.5f;Debug.Log($"[QuestWalk] POSE origin={transform.position:F4} head={origin.Camera.transform.position:F4} cc={GetComponent<CharacterController>().bounds}");}
                    yield return null;
                }
            }
        }
        finally
        {
            left.manualValue=lv;right.manualValue=rv;left.inputSourceMode=lm;right.inputSourceMode=rm;
            Debug.Log($"[QuestWalk] END origin={transform.position:F4} head={origin.Camera.transform.position:F4}");
        }
    }
}
#endif
