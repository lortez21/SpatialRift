using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>Read-only presentation of Reality/Network state. Never awards game progress.</summary>
public sealed class MRGuidancePanel : MonoBehaviour
{
    public const float PresentationScale = 1.35f;
    public static Vector2 WorldSize => new Vector2(.32f, .21f) * PresentationScale;
    public enum PanelState { Hidden, Searching, Holding, Core, Calibrated, MissingRoom }
    public RealityShiftController reality;
    public PhaseCalibrationNetwork network;
    public TMP_FontAsset font;
    public Sprite phaseAnchors,holdTrigger,stabilizeCore;
    public Material glassMaterial,lineMaterial;
    public PanelState State {get;private set;}
    public PhasePanelPlacement.Side PlacementSide {get;private set;}
    public Transform PanelRoot=>root;
    public float DisplayedProgress {get;private set;}
    public int CompletedNodes {get;private set;}
    public int NodeUpdates {get;private set;}
    public string MainText=>label?label.text:"";
    public Sprite CurrentSprite {get;private set;}
    public bool XBadgeVisible=>badge&&badge.activeSelf;
    public bool IsVisible=>root&&root.gameObject.activeSelf;
    Transform root;
    CanvasGroup canvasGroup;
    Image illustration,previous;
    TextMeshProUGUI label;
    Image[] nodes;
    GameObject badge,success,warning;
    LineRenderer frame,progress;
    MeshRenderer plate;
    Renderer[] successRenderers,warningRenderers;
    ParticleSystem particles;
    MaterialPropertyBlock block;
    float fade,swap=1,flash,nextParticle;
    bool placedForNetwork,shouldShow;
#if UNITY_EDITOR
    public bool EditorForceLeft;
    public void EditorReposition(){placedForNetwork=false;Sync();}
#endif
    void OnEnable(){reality.StateChanged+=Sync;network.PresentationChanged+=Sync;reality.HoldChanged+=OnHold;}
    void Start()
    {
        Build();
        var setup=gameObject.AddComponent<MRRoomSetupPanel>();
        setup.reality=reality;setup.font=font;setup.glassMaterial=glassMaterial;setup.lineMaterial=lineMaterial;
        Sync();
    }
    void OnDisable(){reality.StateChanged-=Sync;network.PresentationChanged-=Sync;reality.HoldChanged-=OnHold;}
    void OnHold(float value){if(State==PanelState.Calibrated||State==PanelState.MissingRoom)SetProgress(value);}
    RectTransform Rect(string name,Transform parent,Vector2 position,Vector2 size)
    {
        var g=new GameObject(name,typeof(RectTransform));g.transform.SetParent(parent,false);var r=(RectTransform)g.transform;
        r.anchorMin=r.anchorMax=r.pivot=new Vector2(.5f,.5f);r.anchoredPosition=position;r.sizeDelta=size;return r;
    }
    Image Img(string name,Transform parent,Vector2 position,Vector2 size)
    {var r=Rect(name,parent,position,size);var i=r.gameObject.AddComponent<Image>();i.raycastTarget=false;return i;}
    TextMeshProUGUI Txt(string name,Transform parent,Vector2 position,Vector2 size,string value,float textSize)
    {
        var r=Rect(name,parent,position,size);var t=r.gameObject.AddComponent<TextMeshProUGUI>();t.font=font;t.text=value;t.fontSize=textSize;
        t.color=new Color(.8f,.94f,.96f);t.alignment=TextAlignmentOptions.Center;t.raycastTarget=false;return t;
    }
    void Build()
    {
        block=new MaterialPropertyBlock();root=PhaseVisuals.Child("MR guidance — world locked",transform).transform;
        root.localScale=Vector3.one*PresentationScale;
        plate=PhaseVisuals.Plate("Chamfered glass",root,glassMaterial,.32f,.21f);
        frame=PhaseVisuals.Line("Cyan edge",root,lineMaterial,.0008f,new Vector3(-.148f,.104f,-.001f),new Vector3(.148f,.104f,-.001f),new Vector3(.159f,.093f,-.001f),new Vector3(.159f,-.093f,-.001f),new Vector3(.148f,-.104f,-.001f),new Vector3(-.148f,-.104f,-.001f),new Vector3(-.159f,-.093f,-.001f),new Vector3(-.159f,.093f,-.001f),new Vector3(-.148f,.104f,-.001f));
        var canvasGO=new GameObject("World Space contents",typeof(RectTransform),typeof(Canvas),typeof(CanvasGroup));canvasGO.transform.SetParent(root,false);
        canvasGO.transform.localPosition=new Vector3(0,0,-.003f);canvasGO.transform.localScale=Vector3.one*.001f;
        var canvas=canvasGO.GetComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;canvas.worldCamera=reality.origin.Camera;
        // Keep glass behind UI even when removing the illustration changes canvas bounds.
        // This does not override depth testing against opaque world geometry.
        canvas.overrideSorting=true;canvas.sortingOrder=10;
        ((RectTransform)canvasGO.transform).sizeDelta=new Vector2(320,210);canvasGroup=canvasGO.GetComponent<CanvasGroup>();canvasGroup.interactable=false;canvasGroup.blocksRaycasts=false;
        previous=Img("Previous illustration",canvasGO.transform,new Vector2(-65,12),new Vector2(152,152));previous.preserveAspect=true;
        illustration=Img("Guidance illustration",canvasGO.transform,new Vector2(-65,12),new Vector2(152,152));illustration.preserveAspect=true;
        label=Txt("Instruction",canvasGO.transform,new Vector2(76,7),new Vector2(132,120),"",15);
        nodes=new Image[PhaseCalibrationNetwork.AnchorCount];for(int i=0;i<nodes.Length;i++)nodes[i]=Img("Connection "+(i+1),canvasGO.transform,new Vector2(-78+i*26,-82),new Vector2(16,3));
        badge=Rect("Controller X badge",canvasGO.transform,new Vector2(77,-63),new Vector2(25,25)).gameObject;
        var badgeImage=badge.AddComponent<Image>();badgeImage.raycastTarget=false;badgeImage.color=new Color(.06f,.23f,.17f,.9f);
        Txt("X",badge.transform,Vector2.zero,new Vector2(25,25),"X",18);
        success=PhaseVisuals.Child("Green completion seal",root);success.transform.localPosition=new Vector3(-.066f,.01f,-.008f);
        var seal=PhaseVisuals.Line("Seal",success.transform,lineMaterial,.0017f);PhaseVisuals.Arc(seal,.047f,1);PhaseVisuals.Tint(seal,block,PhaseVisuals.Green);
        var check=PhaseVisuals.Line("Check",success.transform,lineMaterial,.004f,new Vector3(-.022f,0),new Vector3(-.006f,-.016f),new Vector3(.025f,.022f));PhaseVisuals.Tint(check,block,PhaseVisuals.Green);
        warning=PhaseVisuals.Child("Room warning",root);warning.transform.localPosition=new Vector3(-.066f,.01f,-.008f);
        var triangle=PhaseVisuals.Line("Warning triangle",warning.transform,lineMaterial,.002f,new Vector3(0,.049f),new Vector3(.049f,-.036f),new Vector3(-.049f,-.036f),new Vector3(0,.049f));PhaseVisuals.Tint(triangle,block,PhaseVisuals.Orange);
        var mark=PhaseVisuals.Line("Warning mark",warning.transform,lineMaterial,.004f,new Vector3(0,.024f),new Vector3(0,-.009f));PhaseVisuals.Tint(mark,block,PhaseVisuals.Orange);
        progress=PhaseVisuals.Line("Actual gameplay hold",root,lineMaterial,.0016f);progress.transform.localPosition=new Vector3(-.065f,.012f,-.009f);
        successRenderers=success.GetComponentsInChildren<Renderer>(true);warningRenderers=warning.GetComponentsInChildren<Renderer>(true);
        particles=PhaseVisuals.Particles(root,network.particleMaterial,8);
        root.gameObject.SetActive(false);
    }
    void Sync()
    {
        if(!root)return;
        shouldShow=reality.Layer==RealityShiftController.RealityLayer.Reality&&network.Ready&&reality.ActivePhase==null;
        if(!shouldShow){if(reality.Layer==RealityShiftController.RealityLayer.Laboratory)State=PanelState.Hidden;return;}
        root.gameObject.SetActive(true);
        bool missing=reality.RoomUnavailable;
        if(network.Ready&&!placedForNetwork)
        {
            Pose pose;PhasePanelPlacement.Side side;
            if(reality.HasGuidancePose){pose=reality.GuidancePose;side=PhasePanelPlacement.Side.Right;}
            else
            {
#if UNITY_EDITOR
            side=EditorForceLeft?PhasePanelPlacement.Side.Left:PhasePanelPlacement.Side.Right;pose=PhasePanelPlacement.Beside(network.AnomalyPose,!EditorForceLeft);
#else
            if(!PhasePanelPlacement.TryPlace(network.AnomalyPose,reality.roomUtility.GetCurrentRoom(),out pose,out side,network.PanelHasClearance))
                pose=PhasePanelPlacement.Failure(reality.origin.Camera.transform);
#endif
            }
            root.SetPositionAndRotation(pose.position,pose.rotation);PlacementSide=side;placedForNetwork=true;
        }
        else if(!network.Ready&&State!=PanelState.MissingRoom)
        {var pose=PhasePanelPlacement.Failure(reality.origin.Camera.transform);root.SetPositionAndRotation(pose.position,pose.rotation);PlacementSide=PhasePanelPlacement.Side.Unavailable;}
        var next=missing?PanelState.MissingRoom:network.Calibrated?PanelState.Calibrated:network.BarrierOpen?PanelState.Core:(network.CorrectAnchorHovered||network.AnchorProgress>0)?PanelState.Holding:PanelState.Searching;
        State=next;
        string text=next==PanelState.MissingRoom?"Требуется настройка комнаты.":next==PanelState.Calibrated?"Удерживайте X, чтобы вернуться.":next==PanelState.Core?"Стабилизируйте ядро.":"Активируйте фазовые якоря.";
        if(label.text!=text)label.text=text;
        var sprite=next==PanelState.Searching?phaseAnchors:next==PanelState.Holding?holdTrigger:next==PanelState.Core?stabilizeCore:null;
        if(CurrentSprite!=sprite){previous.sprite=CurrentSprite;illustration.sprite=sprite;CurrentSprite=sprite;swap=0;}
        success.SetActive(next==PanelState.Calibrated);badge.SetActive(next==PanelState.Calibrated);warning.SetActive(next==PanelState.MissingRoom);
        if(CompletedNodes!=network.CompletedAnchors){CompletedNodes=network.CompletedAnchors;NodeUpdates++;flash=.35f;}
        for(int i=0;i<nodes.Length;i++){nodes[i].gameObject.SetActive(next==PanelState.Searching||next==PanelState.Holding||next==PanelState.Core);nodes[i].color=i<CompletedNodes?PhaseVisuals.Cyan:new Color(.12f,.27f,.3f);}
        SetProgress(next==PanelState.Core?network.CoreProgress:next==PanelState.Holding?network.AnchorProgress:0);
    }
    void SetProgress(float value){DisplayedProgress=value;if(progress)PhaseVisuals.Arc(progress,.072f,value);}
    void Update()
    {
        if(!root)return;fade=Mathf.MoveTowards(fade,shouldShow?1:0,Time.unscaledDeltaTime/.35f);swap=Mathf.MoveTowards(swap,1,Time.unscaledDeltaTime/.22f);flash=Mathf.Max(0,flash-Time.deltaTime);
        canvasGroup.alpha=fade;previous.enabled=previous.sprite&&swap<1;previous.color=new Color(1,1,1,1-swap);illustration.enabled=CurrentSprite;illustration.color=new Color(1,1,1,swap);
        Color tint=State==PanelState.Calibrated?PhaseVisuals.Green:State==PanelState.MissingRoom?PhaseVisuals.Orange:PhaseVisuals.Cyan;
        PhaseVisuals.Tint(frame,block,tint*(1+flash*.3f),fade);PhaseVisuals.Tint(plate,block,new Color(.012f,.026f,.038f,.88f),fade,1-fade);PhaseVisuals.Tint(progress,block,tint,fade);
        foreach(var r in successRenderers)PhaseVisuals.Tint(r,block,PhaseVisuals.Green,fade);
        foreach(var r in warningRenderers)PhaseVisuals.Tint(r,block,PhaseVisuals.Orange,fade);
        if(shouldShow&&fade>.9f&&Time.unscaledTime>nextParticle)
        {
            nextParticle=Time.unscaledTime+.9f;
            particles.Emit(new ParticleSystem.EmitParams{position=root.TransformPoint(new Vector3(Random.Range(-.14f,.14f),-.095f,-.012f)),velocity=root.up*.012f,startSize=.0015f,startLifetime=.7f,startColor=new Color(tint.r*.2f,tint.g*.2f,tint.b*.2f,.3f)},1);
        }
        if(fade==0&&!shouldShow)root.gameObject.SetActive(false);
    }
    void OnDestroy(){if(plate&&plate.GetComponent<MeshFilter>().sharedMesh)Destroy(plate.GetComponent<MeshFilter>().sharedMesh);}
}
