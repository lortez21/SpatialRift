using System;
using UnityEngine;
using TMPro;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>First calibration: ordered anchors, then a moving target. Independent of portal state.</summary>
public sealed class PhaseCalibrationNetwork : MonoBehaviour
{
    public const int AnchorCount = 2;
    public const int CoreIndex = AnchorCount;
    public Material energyMaterial;
    public Material particleMaterial;
    public Material barrierMaterial;
    public TMP_FontAsset guidanceFont;
    public Color color=new Color(.025f,.52f,.8f);
    public float anchorHoldSeconds=.85f;
    public float coreHoldSeconds=1.8f;
    public int CompletedAnchors { get; private set; }
    public int CalibrationCount { get; private set; }
    public bool BarrierOpen { get; private set; }
    public bool Calibrated => CalibrationCount==1;
    public bool Ready => root;
    public float AnchorProgress { get; private set; }
    public float CoreProgress { get; private set; }
    public Vector3 CorePosition => core?core.transform.position:Vector3.zero;
    public int LineCount => CompletedAnchors;
    public event Action CalibratedOnce;
    public event Action PresentationChanged;
    public Pose AnomalyPose => center ? new Pose(center.position,center.rotation) : default;
    public bool CorrectAnchorHovered => Ready && CompletedAnchors<AnchorCount && Aimed(CompletedAnchors);
    public bool CoreHovered => Ready && BarrierOpen && Aimed(CoreIndex);
    public bool PanelHasClearance(Pose panel)
    {
        if(anchors==null)return true;
        foreach(var anchor in anchors)
        {
            var p=Quaternion.Inverse(panel.rotation)*(anchor.transform.position-panel.position);
            if(Mathf.Abs(p.x)<MRGuidancePanel.WorldSize.x*.5f+.22f&&Mathf.Abs(p.y)<MRGuidancePanel.WorldSize.y*.5f+.225f&&Mathf.Abs(p.z)<.35f)return false;
        }
        return true;
    }
    int publishedCount=-1;
    float publishedAnchor=-1,publishedCore=-1;
    bool publishedHover,publishedBarrier,publishedCalibration;
    public string Feedback { get; private set; }
    GameObject root;
    Transform center;
    PhaseCalibrationTarget[] anchors;
    PhaseCalibrationTarget core;
    LineRenderer[] rings,progressRings,lines;
    LineRenderer barrier,centerRing,coreProgress;
    Renderer barrierSurface;
    LineRenderer[] centerLinks;
    ParticleSystem particles;
    MaterialPropertyBlock block;
    float openedAt=-1,wonAt=-1,wrongUntil;
    bool accepting;
    const int Segments=48;
#if UNITY_EDITOR
    bool qaInput;
    int qaTarget=-1;
    bool qaHeld;
    GameObject editorSurfaces;
    public void EditorInput(int target,bool held){qaInput=true;qaTarget=target;qaHeld=held;}
    public void EditorReleaseInput(){qaInput=false;}
    public PhaseCalibrationTarget EditorTarget(int index)=>index==CoreIndex?core:anchors[index];
    public void EditorCreateRoomPreview(Transform eye)
    {
        if(editorSurfaces)return;
        editorSurfaces=new GameObject("EditorOnly_TestRoomSurfaces");editorSurfaces.tag="EditorOnly";editorSurfaces.transform.SetParent(transform,false);
        Vector3 f=Vector3.ProjectOnPlane(eye.forward,Vector3.up).normalized,r=Vector3.Cross(Vector3.up,f);
        Vector3 floor=eye.position-Vector3.up*1.65f;
        EditorWall("Front test wall",floor+f*2.43f+Vector3.up*1.25f,-f,new Vector2(4.9f,2.5f),.065f);
        EditorWall("Right test wall",floor+r*2.23f+Vector3.up*1.25f,-r,new Vector2(4.9f,2.5f),.055f);
        EditorWall("Left test wall",floor-r*2.23f+Vector3.up*1.25f,r,new Vector2(4.9f,2.5f),.045f);
        EditorWall("Test floor",floor,Vector3.up,new Vector2(4.9f,4.9f),.032f);
    }
    void EditorWall(string name,Vector3 position,Vector3 normal,Vector2 size,float brightness)
    {
        var go=GameObject.CreatePrimitive(PrimitiveType.Quad);go.name=name;go.tag="EditorOnly";go.transform.SetParent(editorSurfaces.transform,false);
        go.transform.SetPositionAndRotation(position,Quaternion.LookRotation(normal,Mathf.Abs(normal.y)>.8f?Vector3.forward:Vector3.up));go.transform.localScale=new Vector3(size.x,size.y,1);
        var collider=go.GetComponent<Collider>();collider.enabled=false;Destroy(collider);
        var renderer=go.GetComponent<Renderer>();renderer.sharedMaterial=energyMaterial;Tint(renderer,new Color(brightness*.7f,brightness*.9f,brightness));
    }
#endif
    public void Spawn(Pose[] poses)
    {
        if(Ready||Calibrated||poses==null||poses.Length!=AnchorCount+1)return;
        root=new GameObject("Calibration network (runtime)");root.transform.SetParent(transform,false);
        var centerGO=new GameObject("Central anomaly");center=centerGO.transform;center.SetParent(root.transform,false);center.SetPositionAndRotation(poses[0].position,poses[0].rotation);
        block=new MaterialPropertyBlock();
        centerRing=Circle("Anomaly boundary",center,.4f,.012f);
        barrier=Circle("Barrier",center,.30f,.055f);
        var shield=GameObject.CreatePrimitive(PrimitiveType.Quad);shield.name="Energy barrier membrane";shield.transform.SetParent(center,false);shield.transform.localScale=Vector3.one*.69f;
        Destroy(shield.GetComponent<Collider>());barrierSurface=shield.GetComponent<Renderer>();barrierSurface.sharedMaterial=barrierMaterial;
        centerLinks=new LineRenderer[AnchorCount];
        for(int i=0;i<AnchorCount;i++)
        { centerLinks[i]=Circle("Connection segment "+(i+1),center,.35f,.025f);SetArc(centerLinks[i],.35f,.4f);centerLinks[i].transform.localRotation=Quaternion.Euler(0,0,i*180); }
        // Stage 3 puts the count inside the compact guidance panel.
        anchors=new PhaseCalibrationTarget[AnchorCount];rings=new LineRenderer[AnchorCount];progressRings=new LineRenderer[AnchorCount];lines=new LineRenderer[AnchorCount];
        for(int i=0;i<AnchorCount;i++)
        {
            var go=new GameObject("Phase anchor "+(i+1));go.transform.SetParent(root.transform,false);go.transform.SetPositionAndRotation(poses[i+1].position,poses[i+1].rotation);
            var hit=go.AddComponent<SphereCollider>();hit.radius=.20f;
            go.AddComponent<XRSimpleInteractable>();anchors[i]=go.AddComponent<PhaseCalibrationTarget>();
            rings[i]=Circle("Anchor bezel",go.transform,.145f,.014f);
            progressRings[i]=Circle("Charge",go.transform,.172f,.012f);
            lines[i]=Line("Energy conduit "+(i+1),root.transform,.009f);lines[i].useWorldSpace=true;lines[i].positionCount=2;lines[i].enabled=false;
        }
        var coreGO=GameObject.CreatePrimitive(PrimitiveType.Sphere);coreGO.name="Moving calibration core";coreGO.transform.SetParent(center,false);coreGO.transform.localPosition=new Vector3(0,0,.08f);coreGO.transform.localScale=Vector3.one*.16f;
        var collider=coreGO.GetComponent<SphereCollider>();collider.radius=1.15f;
        coreGO.GetComponent<Renderer>().sharedMaterial=energyMaterial;
        coreGO.AddComponent<XRSimpleInteractable>();core=coreGO.AddComponent<PhaseCalibrationTarget>();coreGO.SetActive(false);
        coreProgress=Circle("Stabilization",center,.37f,.018f);
        Feedback="Найдите яркий якорь 1. Наведите луч и удерживайте Trigger.";
        accepting=true;UpdateVisuals();
    }
    bool Held(int target)
    {
#if UNITY_EDITOR
        if(qaInput)return qaHeld&&qaTarget==target;
#endif
        return target==CoreIndex?core&&core.IsHeld:anchors[target].IsHeld;
    }
    bool Aimed(int target)
    {
#if UNITY_EDITOR
        if(qaInput)return qaTarget==target;
#endif
        return target==CoreIndex?core&&core.IsAimed:anchors[target].IsAimed;
    }
    void Update()
    {
        if(!Ready||!root.activeInHierarchy)return;
        float dt=Time.deltaTime;
        if(accepting&&!Calibrated)
        {
            if(CompletedAnchors<AnchorCount)
            {
                bool held=Held(CompletedAnchors);
                AnchorProgress=Mathf.MoveTowards(AnchorProgress,held?1:0,dt/(held?anchorHoldSeconds:1.4f));
                for(int i=0;i<AnchorCount;i++)if(i!=CompletedAnchors&&Held(i))
                { wrongUntil=Time.time+1;Feedback=i<CompletedAnchors?"Этот якорь уже подключён.":"Следуйте порядку: сейчас светится якорь "+(CompletedAnchors+1)+"."; }
                if(AnchorProgress>=1)CompleteAnchor();
            }
            else if(!BarrierOpen&&Time.time-openedAt>=.7f)
            {
                BarrierOpen=true;barrier.enabled=false;barrierSurface.enabled=false;core.gameObject.SetActive(true);
                Feedback="Барьер открыт. Удерживайте луч и Trigger на движущемся ядре.";
            }
            else if(BarrierOpen)
            {
                bool held=Held(CoreIndex);
                CoreProgress=Mathf.MoveTowards(CoreProgress,held?1:0,dt/(held?coreHoldSeconds:3.2f));
                if(CoreProgress>=1)CompleteCalibration();
            }
        }
        if(BarrierOpen&&!Calibrated)
        {
            float t=(Time.time-openedAt)*.7f;
            core.transform.localPosition=new Vector3(Mathf.Sin(t)*.19f,Mathf.Sin(t*1.35f)*.13f,.09f);
        }
        UpdateVisuals();
    }
    void CompleteAnchor()
    {
        if(CompletedAnchors>=AnchorCount||Calibrated)return;
        int index=CompletedAnchors++;
        AnchorProgress=0;lines[index].enabled=true;
        Burst(anchors[index].transform.position,16);
        Feedback=CompletedAnchors<AnchorCount?"Связь "+CompletedAnchors+"/"+AnchorCount+". Найдите якорь "+(CompletedAnchors+1)+".":"Сеть восстановлена. Снимается защитный барьер…";
        if(CompletedAnchors==AnchorCount){openedAt=Time.time;Burst(center.position,28);}
    }
    void CompleteCalibration()
    {
        if(Calibrated||!BarrierOpen)return;
        CalibrationCount=1;wonAt=Time.time;accepting=false;
        core.SetInteractable(false);foreach(var anchor in anchors)anchor.SetInteractable(false);
        Feedback="Калибровка получена. Вернитесь в лабораторию.\nУдерживайте X.";
        Burst(center.position,40);CalibratedOnce?.Invoke();
    }
    void UpdateVisuals()
    {
        float retract=Calibrated?Mathf.SmoothStep(0,1,(Time.time-wonAt)/.8f):0;
        for(int i=0;i<AnchorCount;i++)
        {
            Tint(centerLinks[i],color*(i<CompletedAnchors?.8f:.08f)*(1-retract));
            bool active=i==CompletedAnchors;
            float glow=i<CompletedAnchors?.38f:active?.7f+Mathf.Sin(Time.time*3)*.15f:.11f;
            Tint(rings[i],color*glow*(1-retract));
            SetArc(progressRings[i],.172f,active?AnchorProgress:0);
            Tint(progressRings[i],color);
            if(i<CompletedAnchors)
            {
                lines[i].SetPosition(0,Vector3.Lerp(anchors[i].transform.position,center.position,retract));lines[i].SetPosition(1,center.position);
                float pulse=CompletedAnchors==AnchorCount&&!BarrierOpen?1.2f:.4f;
                Tint(lines[i],color*pulse*(1-retract));
            }
        }
        if(wrongUntil>0&&Time.time>wrongUntil&&CompletedAnchors<AnchorCount){wrongUntil=0;Feedback="Якорь "+(CompletedAnchors+1)+" / "+AnchorCount+": луч + удержание Trigger.";}
        Tint(centerRing,color*(.18f+CompletedAnchors*.16f)*(1-retract));
        Tint(barrier,color*(.16f+CompletedAnchors*.1f));
        if(CompletedAnchors==AnchorCount&&!BarrierOpen)barrier.transform.localScale=Vector3.one*(1+Mathf.Sin((Time.time-openedAt)*30)*.045f);
        SetArc(coreProgress,.37f,BarrierOpen?CoreProgress*(1-retract):0);Tint(coreProgress,color);
        if(core.gameObject.activeSelf)
        {
            core.transform.localScale=Vector3.one*.16f*(1-retract);
            Tint(core.GetComponent<Renderer>(),color*(.7f+CoreProgress*.3f));
        }
        if(retract>=1){root.SetActive(false);}
        bool hover=CorrectAnchorHovered;
        if(publishedCount!=CompletedAnchors||publishedAnchor!=AnchorProgress||publishedCore!=CoreProgress||publishedHover!=hover||publishedBarrier!=BarrierOpen||publishedCalibration!=Calibrated)
        {
            publishedCount=CompletedAnchors;publishedAnchor=AnchorProgress;publishedCore=CoreProgress;publishedHover=hover;publishedBarrier=BarrierOpen;publishedCalibration=Calibrated;
            PresentationChanged?.Invoke();
        }
    }
    public void SetVisible(bool value)
    {
#if UNITY_EDITOR
        if(editorSurfaces)editorSurfaces.SetActive(value);
#endif
        accepting=value&&!Calibrated;
        if(root)root.SetActive(value&&!Calibrated);
    }
    LineRenderer Line(string name,Transform parent,float width)
    {
        var go=new GameObject(name);go.transform.SetParent(parent,false);
        var line=go.AddComponent<LineRenderer>();line.sharedMaterial=energyMaterial;line.widthMultiplier=width;line.useWorldSpace=false;line.numCapVertices=2;line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;line.receiveShadows=false;return line;
    }
    LineRenderer Circle(string name,Transform parent,float radius,float width)
    {var line=Line(name,parent,width);SetArc(line,radius,1);return line;}
    void SetArc(LineRenderer line,float radius,float fraction)
    {
        line.enabled=fraction>.001f;int count=Mathf.Max(2,Mathf.CeilToInt(Segments*fraction)+1);line.positionCount=count;
        for(int i=0;i<count;i++){float a=(float)i/(count-1)*Mathf.PI*2*fraction;line.SetPosition(i,new Vector3(Mathf.Sin(a)*radius,Mathf.Cos(a)*radius,.015f));}
    }
    void Tint(Renderer r,Color tint){block.Clear();block.SetColor("_BaseColor",Color.black);block.SetColor("_EmissionColor",tint);r.SetPropertyBlock(block);}
    TextMeshPro Label(string text,Transform parent,Vector3 local,float size)
    {
        var go=new GameObject("Label");go.transform.SetParent(parent,false);go.transform.localPosition=local;go.transform.localRotation=Quaternion.Euler(0,180,0);
        var label=go.AddComponent<TextMeshPro>();label.font=guidanceFont;label.text=text;label.fontSize=size;label.alignment=TextAlignmentOptions.Center;label.color=new Color(.6f,.85f,.92f);label.rectTransform.sizeDelta=new Vector2(1,.3f);return label;
    }
    void Burst(Vector3 point,int count)
    {
        if(!particles)
        {
            var go=new GameObject("Calibration particles");go.transform.SetParent(transform,false);particles=go.AddComponent<ParticleSystem>();particles.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=particles.main;main.loop=false;main.playOnAwake=false;main.maxParticles=96;main.simulationSpace=ParticleSystemSimulationSpace.World;
            var emission=particles.emission;emission.enabled=false;var shape=particles.shape;shape.enabled=false;particles.GetComponent<ParticleSystemRenderer>().sharedMaterial=particleMaterial;
            var size=particles.sizeOverLifetime;size.enabled=true;size.size=new ParticleSystem.MinMaxCurve(1,AnimationCurve.Linear(0,1,1,0));
        }
        for(int i=0;i<count;i++)particles.Emit(new ParticleSystem.EmitParams{position=point+UnityEngine.Random.insideUnitSphere*.12f,velocity=UnityEngine.Random.onUnitSphere*.18f,startSize=.016f,startLifetime=.65f,startColor=color},1);
    }
}
