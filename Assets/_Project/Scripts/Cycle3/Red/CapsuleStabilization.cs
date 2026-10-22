using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>Displayed values of the three coupled systems (0–100 scale).</summary>
[Serializable]
public struct StabilizationReadout
{
    public float power, cooling, pressure, heat;
    public bool PowerOk => power >= CapsuleStabilizationModel.PowerMin && power <= CapsuleStabilizationModel.PowerMax;
    public bool CoolingOk => cooling >= CapsuleStabilizationModel.CoolingMin && cooling <= CapsuleStabilizationModel.CoolingMax;
    public bool PressureOk => pressure >= CapsuleStabilizationModel.PressureMin && pressure <= CapsuleStabilizationModel.PressureMax;
    public bool AllOk => PowerOk && CoolingOk && PressureOk;
    public bool Overheat => heat > CapsuleStabilizationModel.OverheatAbove;
    public bool Overpressure => pressure > CapsuleStabilizationModel.OverpressureAbove;
}

/// <summary>
/// Deterministic coupling (spec §11.2): raising power increases stability but raises pressure and lowers effective
/// cooling; more cooling lowers heat and slightly lowers pressure; the pressure valve changes pressure directly, and a
/// strong release slightly reduces effective power. Controls are setpoints 0–100; the display follows with inertia.
/// Centre solution: power 65, cooling 56.25, release ≈ 45.9 → 65 / 51 / 58. Start 35 / 30 / 10 is out of all ranges.
/// </summary>
public static class CapsuleStabilizationModel
{
    public const float PowerMin = 62, PowerMax = 68, CoolingMin = 48, CoolingMax = 54, PressureMin = 55, PressureMax = 61;
    public const float OverheatAbove = 55, OverpressureAbove = 64;
    public const float HoldSeconds = 4f, DecayRate = .6f, Inertia = .8f;
    public const float StartPower = 35, StartCooling = 30, StartRelease = 10;

    public static StabilizationReadout Target(float power, float cooling, float release)
    {
        float pw = power - .15f * Mathf.Max(0, release - 60f);
        float cool = cooling - .35f * Mathf.Max(0, pw - 50f);
        float press = .6f * pw - .15f * cooling - .6f * release + 55f;
        float heat = .9f * pw - .8f * cooling + 25f;
        return new StabilizationReadout { power = Mathf.Clamp(pw, 0, 100), cooling = Mathf.Clamp(cool, 0, 100), pressure = Mathf.Clamp(press, 0, 100), heat = Mathf.Clamp(heat, 0, 100) };
    }

    /// <summary>One inertial step of the displayed values toward the target, with a small bounded fluctuation.</summary>
    public static StabilizationReadout Step(StabilizationReadout shown, StabilizationReadout target, float dt, float time, bool fluctuate)
    {
        float k = 1 - Mathf.Exp(-dt / Inertia);
        float n = fluctuate ? .35f : 0;
        return new StabilizationReadout
        {
            power = Mathf.Lerp(shown.power, target.power, k) + n * Mathf.Sin(time * 1.7f) * dt,
            cooling = Mathf.Lerp(shown.cooling, target.cooling, k) + n * Mathf.Sin(time * 1.3f + 1) * dt,
            pressure = Mathf.Lerp(shown.pressure, target.pressure, k) + n * Mathf.Sin(time * 2.1f + 2) * dt,
            heat = Mathf.Lerp(shown.heat, target.heat, k)
        };
    }

    public static float Hold(float hold, bool allOk, float dt) => allOk ? Mathf.Min(HoldSeconds, hold + dt) : Mathf.Max(0, hold - dt * DecayRate);

    /// <summary>Exhaustive grid sweep (QA): fraction of control space inside all ranges, and per-axis tolerance at the centre.</summary>
    public static string Sweep(float step, out int solutions, out float powerWidth, out float coolingWidth, out float releaseWidth)
    {
        solutions = 0; int total = 0;
        for (float p = 0; p <= 100; p += step)
            for (float c = 0; c <= 100; c += step)
                for (float r = 0; r <= 100; r += step)
                { total++; if (Target(p, c, r).AllOk) solutions++; }
        powerWidth = Width(v => Target(v, 56.25f, 45.9f).AllOk);
        coolingWidth = Width(v => Target(65f, v, 45.9f).AllOk);
        releaseWidth = Width(v => Target(65f, 56.25f, v).AllOk);
        return $"{solutions}/{total} grid points solve (step {step}); tolerance at centre: power {powerWidth:F1}, cooling {coolingWidth:F1}, release {releaseWidth:F1} units";
    }
    static float Width(Func<float, bool> ok) { float n = 0; for (float v = 0; v <= 100; v += .1f) if (ok(v)) n += .1f; return n; }
}

/// <summary>Diegetic capsule console. Presentation reads the capsule and three coupled systems; controls retain the live game model.</summary>
[DisallowMultipleComponent]
public sealed partial class CapsuleMonitor : MonoBehaviour
{
    public enum Screen { Off, Idle, Diagnostic, AwaitPhase, Stabilize, Complete, Released, Delivered }
    public RedKit kit;
    public RedAudio sfx;
    public CapsuleStateController capsule;
    public RealityShiftController reality;
    public Transform displayRoot;
    public GameObject hideWhileActive;
    public Vector2 size = new Vector2(.74f, .42f);
    [Header("Monitor visual design")]
    public TMP_FontAsset uiFont;
    public Material uiSurface;
    [Tooltip("Persistent typography and palette. Falls back to Resources/Cycle3/MonitorStyle.")]
    public CapsuleMonitorStyle style;

    public Screen Current { get; private set; } = Screen.Off;
    public StabilizationReadout Shown { get; private set; }
    public StabilizationReadout TargetReadout => CapsuleStabilizationModel.Target(Lab.power, Lab.cooling, Lab.release);
    public float Hold => Lab.holdSeconds;
    public bool Committed { get; private set; }
    public int CommitCount { get; private set; }
    public float[] Setpoints => new[] { Lab.power, Lab.cooling, Lab.release };
    public XRSimpleInteractable SliderInteractable(int i) => sliders != null && i >= 0 && i < 3 ? sliders[i].simple : null;
    public Vector3 SliderWorldPoint(int i, float value01) => sliders[i].track.TransformPoint(new Vector3(0, Mathf.Lerp(-TrackHalf, TrackHalf, value01), 0));
    public string BodyText => UsesAtlas && damageBody ? damageBody.text : body ? body.text : "";
    public string TitleText => UsesAtlas && damageTitle ? damageTitle.text.Replace("\n", " ") : title ? title.text : "";
    public string ActionText => UsesAtlas && damageAction ? damageAction.text : taskTitle ? taskTitle.text : "";
    public string SystemStatusText(int i) => UsesAtlas && damageValues != null && i >= 0 && i < damageValues.Length ? damageValues[i].text : summaryValues != null && i >= 0 && i < summaryValues.Length ? summaryValues[i].text : "";
    public string ActualValueText(int i) => sliders != null && i >= 0 && i < sliders.Length ? sliders[i].number.text : "";
    public string HoldText => holdLabel ? holdLabel.text : "";
    public string HintText => UsesAtlas && damageHint ? damageHint.text : hint ? hint.text : "";
    public string ReleasePhaseText => BodyText;
    RedLabProgress Lab => RedCycleSession.Lab;
    bool LabHidden => reality && reality.Layer != RealityShiftController.RealityLayer.Laboratory;

    const float TrackHalf = .052f;
    const float ReadoutX = -.052f;
    Color Ink => style ? style.background : new Color(.018f,.025f,.032f);
    Color Card => style ? style.panel : new Color(.032f,.044f,.055f);
    Color Raised => style ? style.raised : new Color(.053f,.068f,.081f);
    Color Edge => style ? style.line : new Color(.15f,.21f,.25f);
    Color Muted => style ? style.muted : new Color(.53f,.63f,.69f);
    Color White => style ? style.text : new Color(.89f,.94f,.97f);
    Color Accent => style ? style.accent : new Color(.78f,.025f,.065f);
    Color RedLight => style ? style.alert : new Color(.98f,.36f,.40f);
    Color Green => style ? style.success : new Color(.28f,.83f,.65f);
    static readonly string[] SystemNames = { "Питание", "Охлаждение", "Давление" };
    sealed class Slider
    {
        public Transform track, knob, fill, needle;
        public XRSimpleInteractable simple;
        public MeshRenderer value;
        public TextMeshPro number, setpoint, statusText;
        public IXRInteractor last;
    }
    Slider[] sliders;
    TextMeshPro title, body, hint, statusLabel, holdLabel, taskTitle, actionBadgeText, diagramCaption;
    TextMeshPro[] summaryValues, stepLabels;
    Transform uiRoot, standardRoot, overviewRoot, stabRoot, footerRoot, stabilityFill, scanLine;
    MeshRenderer stability, statusBadge, actionBadge;
    MeshRenderer[] summaryDots, diagramPorts, stepBars, circuitLinks;
    Material generatedSurface;
    MaterialPropertyBlock uiBlock;
    bool built;
    float diagStarted = -1, lastDragSound;
    int diagnosticStep = -1;
    readonly float[] lastSetpoint = new float[3];
    readonly Dictionary<Color, Material> palette = new Dictionary<Color, Material>();
    readonly List<Mesh> ownedMeshes = new List<Mesh>();

    void Build()
    {
        if (built || !displayRoot || !kit) return;
        built = true;
        if (!style) style = Resources.Load<CapsuleMonitorStyle>("Cycle3/MonitorStyle");
        uiBlock = new MaterialPropertyBlock();
        if (!uiSurface)
        {
            generatedSurface = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "C3 monitor runtime fallback" };
            uiSurface = generatedSurface;
        }
        uiRoot = RedShapes.Node("Monitor instrument · Review G", displayRoot, Vector3.zero);
        uiRoot.localScale = new Vector3(size.x / .74f, size.y / .42f, 1);
        standardRoot = RedShapes.Node("Existing screen families", uiRoot, Vector3.zero);
        // Instrument root preserves slider transforms; noninteractive states share the approved construction atlas.
        var monitorRoot = uiRoot;
        uiRoot = standardRoot;
        Panel("Display substrate", uiRoot, Vector2.zero, new Vector2(.74f, .42f), Ink, .008f);
        Panel("Header separator", uiRoot, new Vector2(0,.165f),new Vector2(.684f,.0008f),Edge);
        Label("Identity",uiRoot,"SPATIAL RIFT",.146f,new Vector2(.2f,.025f),new Vector2(-.240f,.184f),White);
        Label("Division",uiRoot,"СИСТЕМЫ УДЕРЖАНИЯ",.111f,new Vector2(.24f,.023f),new Vector2(-.005f,.184f),Muted);
        Label("Sector",uiRoot,"КОНТЕЙНЕР 03",.137f,new Vector2(.20f,.024f),new Vector2(.244f,.184f),White,TextAlignmentOptions.Right);
        title=Label("Title",uiRoot,"",.245f,new Vector2(.53f,.041f),new Vector2(-.075f,.143f),White);
        statusBadge=Panel("State badge",uiRoot,new Vector2(.26f,.141f),new Vector2(.16f,.027f),Raised);
        statusBadge.enabled=false;
        statusLabel=Label("State label",uiRoot,"",.132f,new Vector2(.16f,.027f),new Vector2(.26f,.141f),White,TextAlignmentOptions.Right);
        Panel("Instrument header rule",uiRoot,new Vector2(0,.121f),new Vector2(.684f,.0008f),Edge);

        overviewRoot = RedShapes.Node("Capsule overview", uiRoot, Vector3.zero);
        BuildOverview();
        stabRoot = RedShapes.Node("Live instruments", uiRoot, Vector3.zero);
        BuildAtlasInstruments();
        hint = Label("Current action hint", uiRoot, "", .155f, new Vector2(.676f, .021f), new Vector2(0, -.152f), Muted);

        footerRoot = RedShapes.Node("Cycle steps", uiRoot, Vector3.zero);
        stepBars = new MeshRenderer[4]; stepLabels = new TextMeshPro[4];
        var steps = new[] { "Проверка", "Ремонт", "Настройка", "Выпуск" };
        for (int i = 0; i < 4; i++)
        {
            float x = -.255f + i * .17f;
            stepBars[i] = Panel("Step " + i, footerRoot, new Vector2(x, -.184f), new Vector2(.154f,.0011f), Edge);
            stepLabels[i] = Label("Step label " + i, footerRoot, (i+1).ToString("00")+"  "+steps[i], .121f, new Vector2(.16f,.019f), new Vector2(x,-.195f), Muted, TextAlignmentOptions.Center);
        }
        uiRoot = monitorRoot;
        BuildDamageAtlas();
        Shown = CapsuleStabilizationModel.Target(Lab.power, Lab.cooling, Lab.release);
        SetScreen(Screen.Off, true);
    }

    void BuildOverview()
    {
        // Three indexed paths correspond literally to the system rows, not to invented capsule internals.
        var diagram = RedShapes.Node("Three system continuity paths", overviewRoot, new Vector3(-.232f,.016f,0));
        Panel("Continuity card",diagram,Vector2.zero,new Vector2(.208f,.195f),Card,.004f);
        Label("Continuity heading",diagram,"СВЯЗЬ С КОНТУРАМИ",.126f,new Vector2(.18f,.020f),new Vector2(0,.075f),Muted);
        diagramPorts=new MeshRenderer[3]; circuitLinks=new MeshRenderer[3];
        for(int i=0;i<3;i++)
        {
            float x=-.061f+i*.061f;
            Label("Circuit index "+i,diagram,(i+1).ToString("00"),.19f,new Vector2(.045f,.028f),new Vector2(x,.040f),White,TextAlignmentOptions.Center);
            Panel("Circuit bed "+i,diagram,new Vector2(x,-.014f),new Vector2(.031f,.060f),Ink,.002f);
            Stroke("Upper conductor "+i,diagram,Edge,.002f,new Vector2(x,.012f),new Vector2(x,.001f));
            Stroke("Lower conductor "+i,diagram,Edge,.002f,new Vector2(x,-.030f),new Vector2(x,-.040f));
            circuitLinks[i]=Panel("Continuity link "+i,diagram,new Vector2(x,-.014f),new Vector2(.003f,.040f),Muted,-.003f);
            diagramPorts[i]=Panel("Circuit contact "+i,diagram,new Vector2(x,-.014f),new Vector2(.015f,.006f),Muted,-.004f);
        }
        scanLine=RedShapes.Node("Diagnostic scan",diagram,new Vector3(0,0,-.004f));
        Stroke("Scan cursor",scanLine,White,.0015f,new Vector2(-.090f,0),new Vector2(.090f,0));
        diagramCaption=Label("Continuity verdict",diagram,"",.14f,new Vector2(.19f,.021f),new Vector2(0,-.073f),Muted,TextAlignmentOptions.Center);
        summaryValues=new TextMeshPro[3]; summaryDots=new MeshRenderer[3];
        for(int i=0;i<3;i++)
        {
            float y=.085f-i*.063f;
            Panel("System status card "+i,overviewRoot,new Vector2(.116f,y),new Vector2(.438f,.056f),Card,.003f);
            summaryDots[i]=Panel("System status marker "+i,overviewRoot,new Vector2(-.101f,y),new Vector2(.002f,.038f),Muted);
            Label("System index "+i,overviewRoot,(i+1).ToString("00"),.14f,new Vector2(.038f,.023f),new Vector2(-.069f,y),Muted);
            Label("System name "+i,overviewRoot,SystemNames[i],.205f,new Vector2(.185f,.028f),new Vector2(.046f,y+.008f),White);
            Label("System kind "+i,overviewRoot,i==0?"Энергетический контур":i==1?"Тепловой контур":"Контур герметизации",
                .122f,new Vector2(.24f,.021f),new Vector2(.074f,y-.013f),Muted);
            summaryValues[i]=Label("System readout "+i,overviewRoot,"",.15f,new Vector2(.136f,.025f),new Vector2(.252f,y+.007f),Muted,TextAlignmentOptions.Right);
        }
        Panel("Action rail",overviewRoot,new Vector2(0,-.113f),new Vector2(.676f,.052f),Raised,.003f);
        actionBadge=Panel("Action badge",overviewRoot,new Vector2(-.308f,-.113f),new Vector2(.039f,.037f),Accent);
        actionBadgeText=Label("Action key",overviewRoot,"",.22f,new Vector2(.036f,.031f),new Vector2(-.308f,-.113f),White,TextAlignmentOptions.Center);
        taskTitle=Label("Main task",overviewRoot,"",.225f,new Vector2(.59f,.031f),new Vector2(.019f,-.105f),White);
        body=Label("Task detail",overviewRoot,"",.137f,new Vector2(.59f,.023f),new Vector2(.019f,-.126f),Muted);
    }

    void BuildInstruments()
    {
        var ranges=new[]{(CapsuleStabilizationModel.PowerMin,CapsuleStabilizationModel.PowerMax),
            (CapsuleStabilizationModel.CoolingMin,CapsuleStabilizationModel.CoolingMax),
            (CapsuleStabilizationModel.PressureMin,CapsuleStabilizationModel.PressureMax)};
        sliders=new Slider[3];
        for(int i=0;i<3;i++)
        {
            var s=new Slider();
            var col=RedShapes.Node(SystemNames[i],stabRoot,new Vector3(-.229f+i*.229f,0,0));
            Panel("Instrument card",col,new Vector2(0,-.003f),new Vector2(.215f,.243f),Card,.003f);
            Label("Name",col,(i+1).ToString("00")+"  "+SystemNames[i],.18f,new Vector2(.191f,.027f),new Vector2(0,.102f),White);
            s.number=Label("Actual number",col,"",.45f,new Vector2(.099f,.060f),new Vector2(-.042f,.062f),White);
            s.statusText=Label("Actual status",col,"",.127f,new Vector2(.095f,.030f),new Vector2(.057f,.071f),Muted,TextAlignmentOptions.Center);
            Label("Target range",col,$"Норма {ranges[i].Item1:0}–{ranges[i].Item2:0}",.14f,new Vector2(.100f,.022f),new Vector2(.051f,.045f),Muted,TextAlignmentOptions.Center);
            Panel("Instrument separator",col,new Vector2(0,.025f),new Vector2(.186f,.001f),Edge);
            var readout=RedShapes.Node("Actual scale",col,new Vector3(ReadoutX,-.052f,0));
            Panel("Readout channel",readout,Vector2.zero,new Vector2(.027f,TrackHalf*2),Ink);
            s.fill=RedShapes.Node("Measured level",readout,new Vector3(0,-TrackHalf,-.0005f));
            s.value=Panel("Measured fill",s.fill,new Vector2(0,.5f),new Vector2(.013f,1),Accent);
            s.fill.localScale=new Vector3(1,.01f,1);
            float y0=Mathf.Lerp(-TrackHalf,TrackHalf,ranges[i].Item1/100f),y1=Mathf.Lerp(-TrackHalf,TrackHalf,ranges[i].Item2/100f);
            Panel("Green target band",readout,new Vector2(0,(y0+y1)*.5f),new Vector2(.045f,Mathf.Max(.0065f,y1-y0)),new Color(.055f,.22f,.16f),-.0007f);
            Panel("Range upper edge",readout,new Vector2(0,y1),new Vector2(.045f,.0015f),Green,-.001f);
            Panel("Range lower edge",readout,new Vector2(0,y0),new Vector2(.045f,.0015f),Green,-.001f);
            s.needle=RedShapes.Node("Actual value pointer",readout,Vector3.zero);
            Panel("Actual value tick",s.needle,Vector2.zero,new Vector2(.037f,.0023f),White,-.003f);
            for(int n=0;n<=4;n++)Panel("Scale tick "+n,readout,new Vector2(-.023f,Mathf.Lerp(-TrackHalf,TrackHalf,n/4f)),new Vector2(.004f,.001f),Muted);
            Label("Actual label",col,"ФАКТ",.119f,new Vector2(.075f,.02f),new Vector2(ReadoutX,-.114f),Muted,TextAlignmentOptions.Center);
            // Live input geometry deliberately unchanged: vertical track, ray plane, hit box and setpoint scale.
            s.track=RedShapes.Node("Setpoint track",col,new Vector3(.056f,-.052f,-.001f));
            Panel("Slider well",s.track,Vector2.zero,new Vector2(.061f,TrackHalf*2+.012f),Ink);
            Panel("Slider track",s.track,Vector2.zero,new Vector2(.003f,TrackHalf*2),Muted,-.0003f);
            s.knob=RedShapes.Node("Knob",s.track,Vector3.zero);
            Panel("Slider thumb",s.knob,Vector2.zero,new Vector2(.051f,.019f),White,-.002f);
            Panel("Slider thumb inset",s.knob,Vector2.zero,new Vector2(.026f,.003f),Accent,-.0023f);
            s.setpoint=Label("Setpoint value",col,"",.126f,new Vector2(.088f,.02f),new Vector2(.055f,-.114f),White,TextAlignmentOptions.Center);
            var hit=new GameObject("Slider hit area");hit.transform.SetParent(s.track,false);hit.SetActive(false);
            var bc=hit.AddComponent<BoxCollider>();bc.size=new Vector3(.09f,TrackHalf*2+.035f,.03f);bc.center=new Vector3(0,0,-.018f);
            s.simple=hit.AddComponent<XRSimpleInteractable>();s.simple.colliders.Clear();s.simple.colliders.Add(bc);hit.SetActive(true);sliders[i]=s;
        }
        holdLabel=Label("Hold duration",stabRoot,"",.156f,new Vector2(.452f,.023f),new Vector2(-.112f,-.136f),White);
        Panel("Stability track",stabRoot,new Vector2(.228f,-.136f),new Vector2(.216f,.004f),Edge);
        stabilityFill=RedShapes.Node("Stability fill",stabRoot,new Vector3(.12f,-.136f,-.002f));
        stability=Panel("Stability progress",stabilityFill,new Vector2(.5f,0),new Vector2(1,.004f),Green);
    }

    MeshRenderer Panel(string name, Transform parent, Vector2 at, Vector2 dimensions, Color color, float z=.001f)
    {
        var r=PhaseVisuals.Plate(name,parent,Palette(color),dimensions.x,dimensions.y,Mathf.Min(.003f,Mathf.Min(dimensions.x,dimensions.y)*.2f));
        r.transform.localPosition=new Vector3(at.x,at.y,z);
        ownedMeshes.Add(r.GetComponent<MeshFilter>().sharedMesh);
        return r;
    }

    MeshRenderer Stroke(string name,Transform parent,Color color,float width,params Vector2[] points)
    {
        var vertices=new List<Vector3>();var indices=new List<int>();
        for(int i=0;i+1<points.Length;i++)
        {
            var delta=points[i+1]-points[i];
            if(delta.sqrMagnitude<.00000001f)continue;
            var normal=new Vector2(-delta.y,delta.x).normalized*width*.5f;
            int n=vertices.Count;
            foreach(var p in new[]{points[i]+normal,points[i]-normal,points[i+1]-normal,points[i+1]+normal})vertices.Add(new Vector3(p.x,p.y,-.002f));
            indices.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});
        }
        var mesh=new Mesh{name=name};mesh.SetVertices(vertices);mesh.SetTriangles(indices,0);mesh.RecalculateBounds();mesh.RecalculateNormals();ownedMeshes.Add(mesh);
        return RedShapes.Mesh(name,parent,mesh,Palette(color),Vector3.zero);
    }

    Material Palette(Color color)
    {
        if(palette.TryGetValue(color,out var material))return material;
        material=new Material(uiSurface){name="C3 monitor palette "+ColorUtility.ToHtmlStringRGB(color)};
        material.SetColor("_BaseColor",color);material.SetColor("_Color",color);palette.Add(color,material);BindPalette(material,color);return material;
    }
    void Paint(Renderer r,Color color)
    {
        uiBlock.Clear();uiBlock.SetColor("_BaseColor",color);uiBlock.SetColor("_Color",color);r.SetPropertyBlock(uiBlock);
    }
    TextMeshPro Label(string name,Transform parent,string value,float fontSize,Vector2 bounds,Vector2 at,Color color,TextAlignmentOptions alignment=TextAlignmentOptions.Left)
    {
        var t=RedShapes.Text(name,parent,style&&style.font?style.font:uiFont?uiFont:kit.font,value,fontSize,bounds,new Vector3(at.x,at.y,-.007f),color);
        t.fontStyle=FontStyles.Normal;t.alignment=alignment;t.textWrappingMode=TextWrappingModes.NoWrap;
        t.overflowMode=TextOverflowModes.Ellipsis;t.enableAutoSizing=false;t.margin=Vector4.zero;
        RegisterTypography(t,fontSize);return t;
    }

    void OnDestroy()
    {
        foreach(var m in palette.Values)if(m)Destroy(m);palette.Clear();
        foreach(var m in ownedMeshes)if(m)Destroy(m);ownedMeshes.Clear();
        if(generatedSurface)Destroy(generatedSurface);
        if(atlasSurface)Destroy(atlasSurface);
    }
    void Awake()=>Build();
    void OnEnable(){Build();RedCycleSession.Hook();}

    public void SetScreen(Screen s,bool force=false)
    {
        if(!built)Build();
        if(!built||(s==Current&&!force))return;
        Current=s;
        standardRoot.gameObject.SetActive(s == Screen.Stabilize);
        damageRoot.gameObject.SetActive(UsesAtlas);
        bool on=s!=Screen.Off, instrument=s==Screen.Stabilize;
        displayRoot.gameObject.SetActive(on);
        if(hideWhileActive)hideWhileActive.SetActive(!on);
        overviewRoot.gameObject.SetActive(!instrument);
        stabRoot.gameObject.SetActive(instrument);
        footerRoot.gameObject.SetActive(true);
        hint.transform.localPosition=new Vector3(0,-.162f,-.007f);
        foreach(var sl in sliders)sl.simple.enabled=instrument&&!Committed;
        RefreshTexts();
        releasePhaseKey=null;
        shardPresentationKey=null;
        DrawSteps();
        if(instrument)Draw();else DrawOverview();
        SyncAtlas();DrawAtlasMotion();
    }

    public void StartDiagnostic()
    {
        diagStarted=Time.time;diagnosticStep=-1;SetScreen(Screen.Diagnostic,true);TickDiagnostic();
    }

    void RefreshTexts()
    {
        hint.color=Muted;statusLabel.color=White;Paint(statusBadge,Raised);
        SetTypographySize(actionBadgeText,.22f);Paint(actionBadge,Edge);
        switch(Current)
        {
            case Screen.Idle:
                title.text="Контейнер 03";statusLabel.text="ОЖИДАНИЕ";
                Task("Подойдите к консоли","Автоматическая диагностика",">","Сектор 03 доступен");
                break;
            case Screen.Diagnostic:
                title.text="Проверка систем";statusLabel.text="ДИАГНОСТИКА";
                Task("Проверка контейнера","Чтение состояния систем","…","Автоматическая проверка · Дождитесь результата");
                break;
            case Screen.AwaitPhase:
                title.text="Контейнер повреждён";statusLabel.text="НУЖЕН РЕМОНТ";statusLabel.color=RedLight;
                Task("Восстановите контейнер","Компоненты в другом слое","X","Удерживайте X для входа в Reality Mode");
                Paint(actionBadge,Accent);
                break;
            case Screen.Stabilize:
                title.text="Стабилизация контуров";statusLabel.text="Луч + Trigger";
                hint.text="Луч + Trigger · Перемещайте белые регуляторы";
                break;
            case Screen.Complete:
                title.text="Выпуск разрешён";statusLabel.text="СТАБИЛЬНО";statusLabel.color=Green;
                Task("Перейдите в камеру","Ручной выпуск разрешён",">","Удерживайте кнопку выпуска на установке");
                Paint(actionBadge,new Color(.04f,.24f,.15f));
                break;
            case Screen.Released:
                title.text="Капсула открыта";statusLabel.text="ДОСТУП ОТКРЫТ";statusLabel.color=Green;
                Task("Возьмите осколок","Удерживайте его 2 секунды","Grip","Осколок доступен в открытой капсуле");
                SetTypographySize(actionBadgeText,.14f);
                break;
            case Screen.Delivered:
                title.text="Сектор восстановлен";statusLabel.text="ПОРТАЛ 3/3";statusLabel.color=Green;
                Task("Вернитесь к порталу","Все три осколка установлены","3/3","Красный канал портала подключён");
                SetTypographySize(actionBadgeText,.18f);Paint(actionBadge,new Color(.04f,.24f,.15f));
                break;
        }
        SyncAtlas();
    }
    void Task(string task,string detail,string key,string footer)
    {
        taskTitle.text=task;body.text=detail;actionBadgeText.text=key;hint.text=footer;
    }

    void DrawOverview()
    {
        bool diagnostic=Current==Screen.Diagnostic, damaged=Current==Screen.AwaitPhase;
        bool complete=Current==Screen.Complete||Current==Screen.Released||Current==Screen.Delivered;
        scanLine.gameObject.SetActive(diagnostic);
        diagramCaption.text=diagnostic?"Последовательный опрос":damaged?"Связь прервана":complete?"Настройка сохранена":"Ожидание проверки";
        diagramCaption.color=damaged?RedLight:complete?Green:Muted;
        for(int i=0;i<3;i++)
        {
            bool revealed=damaged||diagnostic&&diagnosticStep>=i+1;
            bool scanning=diagnostic&&diagnosticStep==i;
            string state=complete?"Зафиксировано":revealed?"Недоступно":scanning?"Проверка…":"Нет данных";
            Color c=complete?Green:revealed?RedLight:scanning?White:Muted;
            summaryValues[i].text=state;summaryValues[i].color=c;Paint(summaryDots[i],c);Paint(diagramPorts[i],c);
            circuitLinks[i].gameObject.SetActive(complete);
            if(complete)Paint(circuitLinks[i],Green);
        }
        DrawSteps();
        SyncAtlas();
    }

    void DrawSteps()
    {
        int step=Current==Screen.Idle||Current==Screen.Diagnostic?0:Current==Screen.AwaitPhase?1:Current==Screen.Stabilize?2:3;
        for(int i=0;i<4;i++)
        {
            bool done=i<step||Current==Screen.Delivered;
            Paint(stepBars[i],done?Green:i==step?RedLight:Edge);
            stepLabels[i].color=i==step?White:Muted;
        }
    }

    void Update()
    {
        UpdateTypography();
        if(!built||LabHidden)return;
        if(Current==Screen.Diagnostic)TickDiagnostic();
        if(Current==Screen.Stabilize){TickStabilize(Time.deltaTime);if(Current==Screen.Stabilize)Draw();}
        if(Current==Screen.Complete)DrawRelease();
        if(Current==Screen.Released)DrawShardStatus();
        if(UsesAtlas){SyncAtlas();DrawAtlasMotion();}
    }

    void TickDiagnostic()
    {
        float elapsed=Mathf.Max(0,Time.time-diagStarted);
        int next=Mathf.Clamp(Mathf.FloorToInt(elapsed/.9f),0,4);
        if(next!=diagnosticStep)
        {
            diagnosticStep=next;
            body.text=next==0?"Чтение фазовой структуры":next<4?SystemNames[Mathf.Min(next-1,2)]+": контур недоступен":"Компоненты в другом слое";
            DrawOverview();
            if(next>0&&sfx)sfx.Play(RedAudio.Cue.DiagnosticCrank,displayRoot.position,1.6f,.4f);
        }
        scanLine.localPosition=new Vector3(0,Mathf.Lerp(.023f,-.047f,Mathf.Repeat(elapsed/.9f,1)),-.004f);
        if(elapsed>=3.6f){Lab.diagnosticShown=true;SetScreen(Screen.AwaitPhase);}
    }

    void TickStabilize(float dt)
    {
        if (!Committed)
            for (int i = 0; i < 3; i++)
            {
                var s = sliders[i];
                IXRInteractor holder = RedInput.TriggerHolder(s.simple);
                if (holder == null && s.simple.isSelected) holder = s.simple.interactorsSelecting[0];
                if (holder == null) continue;
                var ray = RedInput.RayOf(holder);
                var plane = new Plane(displayRoot.forward, s.track.position);
                if (!plane.Raycast(ray, out float d)) continue;
                var local = s.track.InverseTransformPoint(ray.GetPoint(d));
                float v = Mathf.Clamp01(Mathf.InverseLerp(-TrackHalf, TrackHalf, local.y)) * 100f;
                SetSetpoint(i, v);
                if (s.last != holder) { RedInput.Pulse(holder, .05f, .02f); s.last = holder; }
            }
        var target = TargetReadout;
        Shown = CapsuleStabilizationModel.Step(Shown, target, dt, Time.time, !Committed);
        if (Committed) return;
        Lab.holdSeconds = CapsuleStabilizationModel.Hold(Lab.holdSeconds, Shown.AllOk, dt);
        if (Lab.holdSeconds >= CapsuleStabilizationModel.HoldSeconds) Commit();
    }

    public void SetSetpoint(int i, float v)
    {
        v = Mathf.Clamp(v, 0, 100);
        if (i == 0) Lab.power = v; else if (i == 1) Lab.cooling = v; else Lab.release = v;
        if (Mathf.Abs(lastSetpoint[i] - v) > 2.5f && Time.time - lastDragSound > .06f) { lastSetpoint[i] = v; lastDragSound = Time.time; sfx?.Play(RedAudio.Cue.DiagnosticCrank, sliders[i].track.position, .8f + v / 200f, .35f); }
    }

    void Commit()
    {
        if (Committed || !capsule) return;
        // Results come from the held stable condition, never from raw slider positions.
        capsule.TrySetSubsystemStable(CapsuleSubsystem.Power, true);
        capsule.TrySetSubsystemStable(CapsuleSubsystem.Cooling, true);
        bool locked = capsule.TrySetSubsystemStable(CapsuleSubsystem.Pressure, true);
        if (capsule.CheckpointState >= CapsuleState.StableLocked)
        {
            Committed = true; CommitCount++; Lab.stabilized = true;
            foreach (var s in sliders) s.simple.enabled = false;
            sfx?.Play(RedAudio.Cue.ShardStabilize, displayRoot.position);
            SetScreen(Screen.Complete, true);
            Debug.Log("[CapsuleMonitor] stabilisation held 4 s → capsule StableLocked (" + locked + ")");
        }
    }

    /// <summary>Restores the committed / locked appearance after a reload or when the capsule is already stable.</summary>
    public void MarkCommitted()
    {
        Committed = true; Lab.stabilized = true; Lab.holdSeconds = CapsuleStabilizationModel.HoldSeconds;
        Shown = TargetReadout;
        if (sliders != null) foreach (var s in sliders) s.simple.enabled = false;
    }

    void Draw()
    {
        var r=Shown;var vals=new[]{r.power,r.cooling,r.pressure};var oks=new[]{r.PowerOk,r.CoolingOk,r.PressureOk};var sets=Setpoints;
        for(int i=0;i<3;i++)
        {
            var s=sliders[i];
            s.fill.localScale=new Vector3(1,Mathf.Max(.0001f,TrackHalf*2*Mathf.Clamp01(vals[i]/100f)),1);
            s.needle.localPosition=new Vector3(0,Mathf.Lerp(-TrackHalf,TrackHalf,Mathf.Clamp01(vals[i]/100f)),0);
            Paint(s.value,oks[i]?Green:Accent);
            s.knob.localPosition=new Vector3(0,Mathf.Lerp(-TrackHalf,TrackHalf,sets[i]/100f),0);
            string n=Mathf.RoundToInt(vals[i]).ToString();if(s.number.text!=n)s.number.text=n;
            s.number.color=oks[i]?Green:White;
            float min=i==0?CapsuleStabilizationModel.PowerMin:i==1?CapsuleStabilizationModel.CoolingMin:CapsuleStabilizationModel.PressureMin;
            s.statusText.text=oks[i]?"В НОРМЕ":vals[i]<min?"НИЖЕ НОРМЫ":"ВЫШЕ НОРМЫ";s.statusText.color=oks[i]?Green:Muted;
            s.setpoint.text=(i==2?"Сброс ":"Уст. ")+Mathf.RoundToInt(sets[i]);
        }
        float k=Mathf.Clamp01(Lab.holdSeconds/CapsuleStabilizationModel.HoldSeconds);
        stabilityFill.localScale=new Vector3(Mathf.Max(.0001f,.216f*k),1,1);
        holdLabel.text=$"Стабильность   {Lab.holdSeconds:0.0} / {CapsuleStabilizationModel.HoldSeconds:0.0} с";
        holdLabel.color=r.AllOk?Green:White;
        if(r.Overheat||r.Overpressure)
        {
            hint.text=r.Overheat&&r.Overpressure?"Перегрев · Давление выше нормы":r.Overheat?"Перегрев · Увеличьте охлаждение":"Давление выше нормы · Отрегулируйте сброс";
            hint.color=RedLight;
        }
        else{hint.text=r.AllOk?"Все контуры в норме · Сохраняйте настройки":"Луч + Trigger · Перемещайте белые регуляторы";hint.color=r.AllOk?Green:Muted;}
    }

#if UNITY_EDITOR
    public void EditorSetSetpoints(float p,float c,float r){Lab.power=p;Lab.cooling=c;Lab.release=r;}
#endif
}
