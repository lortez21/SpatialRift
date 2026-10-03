using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>Our in-game setup assistance, not an imitation of Quest system permission UI.</summary>
public sealed class MRRoomSetupPanel : MonoBehaviour
{
    public RealityShiftController reality;
    public TMP_FontAsset font;
    public Material glassMaterial,lineMaterial;
    public Transform Root { get; private set; }
    TextMeshProUGUI status,actionLabel;
    MRRoomSetupAction primary;
    bool visible;
    void BuildFailureOnly()
    {
        Root=PhaseVisuals.Child("Spatial Rift — Room setup retry (failure only)",transform).transform;
        var block=new MaterialPropertyBlock();
        var plate=PhaseVisuals.Plate("Dark cyan glass",Root,glassMaterial,.72f,.32f);
        PhaseVisuals.Tint(plate,block,new Color(.012f,.025f,.04f,.97f));
        var frame=PhaseVisuals.Line("Phase frame",Root,lineMaterial,.002f,new Vector3(-.35f,.16f,-.002f),new Vector3(.35f,.16f,-.002f),new Vector3(.36f,.15f,-.002f),new Vector3(.36f,-.15f,-.002f),new Vector3(.35f,-.16f,-.002f),new Vector3(-.35f,-.16f,-.002f),new Vector3(-.36f,-.15f,-.002f),new Vector3(-.36f,.15f,-.002f),new Vector3(-.35f,.16f,-.002f));
        PhaseVisuals.Tint(frame,block,PhaseVisuals.Cyan*.65f);
        var canvasGO=new GameObject("Room setup — World Space Canvas",typeof(RectTransform),typeof(Canvas));
        canvasGO.transform.SetParent(Root,false);canvasGO.transform.localPosition=new Vector3(0,0,-.006f);canvasGO.transform.localScale=Vector3.one*.001f;
        var canvas=canvasGO.GetComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;canvas.worldCamera=reality.origin.Camera;canvas.overrideSorting=true;canvas.sortingOrder=11;
        ((RectTransform)canvasGO.transform).sizeDelta=new Vector2(720,320);
        status=Text(canvasGO.transform,"Room status",new Vector2(0,43),new Vector2(650,175),"",23,new Color(.84f,.94f,.98f));
        primary=Button(canvasGO.transform,"Room action",new Vector2(0,-102),reality.PerformRoomAction,out actionLabel);
        Root.gameObject.SetActive(false);
    }
    TextMeshProUGUI Text(Transform parent,string name,Vector2 pos,Vector2 size,string value,float sizeFont,Color color)
    {
        var go=new GameObject(name,typeof(RectTransform));go.transform.SetParent(parent,false);
        var rect=(RectTransform)go.transform;rect.sizeDelta=size;rect.anchoredPosition=pos;
        var t=go.AddComponent<TextMeshProUGUI>();t.font=font;t.fontSize=sizeFont;t.text=value;t.color=color;t.alignment=TextAlignmentOptions.Center;t.raycastTarget=false;return t;
    }
    MRRoomSetupAction Button(Transform parent,string name,Vector2 pos,System.Action callback,out TextMeshProUGUI label)
    {
        var go=new GameObject(name,typeof(RectTransform));go.transform.SetParent(parent,false);
        var rect=(RectTransform)go.transform;rect.sizeDelta=new Vector2(640,68);rect.anchoredPosition=pos;
        var image=go.AddComponent<Image>();image.color=new Color(.035f,.16f,.2f,.98f);image.raycastTarget=false;
        var hit=go.AddComponent<BoxCollider>();hit.size=new Vector3(640,68,18);hit.center=new Vector3(0,0,-10);
        go.AddComponent<XRSimpleInteractable>();var action=go.AddComponent<MRRoomSetupAction>();action.Callback=callback;
        label=Text(go.transform,"Action label",Vector2.zero,new Vector2(610,62),"",24,new Color(.78f,.94f,.97f));return action;
    }
    void Update()
    {
        // No Canvas at all during normal loading/capture/ready flow. Only a bounded
        // recovery affordance after a failed/cancelled system request or unsafe layout.
        bool show=reality.Layer==RealityShiftController.RealityLayer.Reality&&!reality.network.Ready&&reality.RoomUnavailable&&!reality.LoadingRoom;
        if(!Root){if(!show)return;BuildFailureOnly();}
        if(show&&!visible)
        {
            var pose=PhasePanelPlacement.Failure(reality.origin.Camera.transform);
            Root.SetPositionAndRotation(pose.position,pose.rotation);
        }
        visible=show;Root.gameObject.SetActive(show);if(!show)return;
        status.text=reality.RoomStatus??"Подготавливаем пространство…";
        actionLabel.text=reality.RoomActionLabel+"  ·  X";
    }
}

// Uses the same real XRI Activate reader as calibration targets. Grip is not required.
public sealed class MRRoomSetupAction : MonoBehaviour
{
    public System.Action Callback;
    XRSimpleInteractable target;
    bool previous;
    float enabledAt;
    void Awake()=>target=GetComponent<XRSimpleInteractable>();
    void OnEnable(){previous=true;enabledAt=Time.unscaledTime;}
    void Update()
    {
        bool held=false;
        foreach(var hover in target.interactorsHovering)
            if(hover is XRBaseInputInteractor input&&input.activateInput.ReadIsPerformed())held=true;
        if(held&&!previous&&Time.unscaledTime-enabledAt>.3f)Callback?.Invoke();
        previous=held;
        var background=GetComponent<Image>();
        if(background)background.color=target.isHovered?new Color(.06f,.31f,.37f,1):new Color(.035f,.16f,.2f,.98f);
    }
}
