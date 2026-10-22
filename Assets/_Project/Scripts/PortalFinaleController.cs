using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>Explicit final activation only. Never grants shards, moves the rig, auto-opens,
/// or enters passthrough. Entry is a separate subsequent gate.</summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(180)]
public sealed class PortalFinaleController : MonoBehaviour
{
    public enum State { Dormant, Ready, Converging, Opening, Open }
    public State Current { get; private set; }
    public float Clock { get; private set; }
    public float Convergence { get; private set; }
    public float Opening { get; private set; }
    // Only the inactive panel dissolves. The structural frame and its sockets stay intact.
    public float Dissolution { get; private set; }
    public int ActivationCount { get; private set; }
    public int DeniedCount { get; private set; }
    public string LastDenial { get; private set; } = "";
    public XRSimpleInteractable ActivationNode { get; private set; }
    public PortalFinaleVisuals Visuals { get; private set; }
    public PortalFinaleAssetPresenter AssetPresenter { get; private set; }
    public bool CameraTextureRestorePending => cameraTexturesOwned;
    public bool IsOpen => Current == State.Open;
    public bool IsRunning => Current == State.Converging || Current == State.Opening;
    public bool LegacyPortalVisible => legacyPortal && legacyPortal.activeSelf;
    public bool FrameCollidersDisabled { get; private set; }
    public int FrameRendererCount => housing == null ? 0 : housing.Length;
    public int FrameVisibleCount { get { int n = 0; if (housing != null) foreach (var r in housing) if (r && r.enabled && r.gameObject.activeInHierarchy) n++; return n; } }
    public bool PanelCollidersDisabled { get; private set; }
    public int PanelRendererCount => panelRenderers == null ? 0 : panelRenderers.Length;
    public int PanelVisibleCount { get { int n = 0; if (panelRenderers != null) foreach (var r in panelRenderers) if (r && r.enabled && r.gameObject.activeInHierarchy) n++; return n; } }
    public bool CanBegin => initialized && isActiveAndEnabled && owner && owner.isActiveAndEnabled && owner.AllReactionsSettled
        && !IsRunning && !IsOpen && reality && reality.Layer == RealityShiftController.RealityLayer.Laboratory
        && (!bootstrap || bootstrap.CanInteract);
    public event Action Opened;
    public const float OpenSeconds = 6.4f;

    static readonly Vector3 ApertureCenter = new Vector3(0, 1.58f, .15f);
    static readonly Vector2 ApertureSize = new Vector2(1.82f, 3.5f);
    PortalProgressController owner;
    RealityShiftController reality;
    QuestTrackingBootstrap bootstrap;
    Camera eye;
    UniversalAdditionalCameraData finaleCameraData;
    CameraOverrideOption originalColorOption, originalDepthOption;
    bool cameraTexturesOwned, cameraDataCreated;
    GameObject legacyPortal, inactiveSurface, nodeRoot;
    SpriteRenderer[] cracks;
    Transform[] anchors;
    Renderer[] housing;
    Collider[] frameColliders;
    bool[] colliderStates;
    Renderer[] panelRenderers;
    Collider[] panelColliders;
    bool[] panelColliderStates;
    bool initialized, triggerLatched;
    XRBaseInputInteractor initiatingHand;
    readonly List<Material> nodeMaterials = new List<Material>();
    Mesh nodeMesh;
    BoxCollider nodeCollider;
    Renderer nodeRenderer;
    TextMeshPro nodeLabel;
    MaterialPropertyBlock nodeBlock;
    Light[] lights;
    AudioSource chargeAudio, openingAudio, loopAudio;
    GameObject feedbackRoot;
    bool openingCue;
    bool returnOwnsPresentation;
    float approachResponse;

    public void Initialize(PortalProgressController portal, GameObject legacy, GameObject inactivePanel, SpriteRenderer[] boundCracks, Transform[] boundAnchors)
    {
        if (initialized) return;
        owner = portal; legacyPortal = legacy; inactiveSurface = inactivePanel; cracks = boundCracks; anchors = boundAnchors;
        reality = FindFirstObjectByType<RealityShiftController>();
        if (!reality || !reality.origin || !reality.origin.Camera) return;
        eye = reality.origin.Camera;
        bootstrap = reality.origin.GetComponent<QuestTrackingBootstrap>();
        initialized = true;
        var exit = reality.GetComponent<PortalReturnController>();
        if (!exit) exit = reality.gameObject.AddComponent<PortalReturnController>();
        exit.Initialize(this, reality);
    }

    void Update()
    {
        if (!initialized) return;
        if (returnOwnsPresentation) return;
        if (!owner || !owner.isActiveAndEnabled)
        {
            if (IsRunning || IsOpen) ResetPresentation();
            SetNodeVisible(false);
            return;
        }
        if (!IsRunning && !IsOpen)
        {
            Current = CanBegin ? State.Ready : State.Dormant;
            if (CanBegin && !nodeRoot) BuildNode();
            SetNodeVisible(Current == State.Ready);
            // A fresh edge on either hand is independent of the other hand being held.
            if (Current == State.Ready && ActivationNode)
                foreach (var hover in ActivationNode.interactorsHovering)
                    if (hover is XRBaseInputInteractor input && input.activateInput.ReadWasPerformedThisFrame())
                    {
                        initiatingHand = input;
                        if (owner.TryActivatePortal()) break;
                    }
            if (nodeRenderer)
            {
                nodeBlock.Clear();
                nodeBlock.SetColor("_EmissionColor", (ActivationNode && ActivationNode.isHovered ? new Color(.5f,.7f,.85f) : new Color(.09f,.16f,.20f)));
                nodeRenderer.SetPropertyBlock(nodeBlock);
            }
            return;
        }
        // Lost tracking pauses presentation; it must not finish while the player cannot see it.
        if (bootstrap && !bootstrap.CanInteract) return;
        // Never advance a paused game; a long load cannot skip whole presentation beats.
        Clock += Mathf.Min(Time.deltaTime, .06f);
        Convergence = Smooth(0, 2.4f, Clock);
        Opening = Smooth(2.0f, OpenSeconds, Clock);
        Dissolution = Smooth(2.5f, 5.6f, Clock);
        Visuals?.Evaluate(Convergence, Opening, Dissolution, Clock);
        AssetPresenter?.Evaluate(Clock);
        // The steady purchased Loop has no scene-colour distortion layer.
        // Release the extra opaque copy once the one-shot reveal has handed off.
        if (cameraTexturesOwned && finaleCameraData && AssetPresenter != null
            && AssetPresenter.IsVisible && !AssetPresenter.OriginalVisible)
            finaleCameraData.requiresColorOption = originalColorOption;
        UpdateFeedback();
        if (Clock >= 2 && Current == State.Converging) Current = State.Opening;
        if (!openingCue && Clock >= 2.0f)
        {
            openingCue = true; if (openingAudio && openingAudio.clip) openingAudio.Play();
            PhaseHaptics.Pulse(initiatingHand, .14f, .14f);
        }
        if (Dissolution >= 1 && !PanelCollidersDisabled) ClearPanelColliders();
        if (!IsOpen && Clock >= OpenSeconds && AssetPresenter != null && AssetPresenter.IsStable)
        {
            Current = State.Open;
            owner.SetFinaleOpen(true);
            PhaseHaptics.Pulse(initiatingHand, .20f, .12f);
            Opened?.Invoke();
            Debug.Log("[PortalFinale] Open. Awaiting voluntary entry; no automatic camera/rig movement.");
        }
    }

    public bool TryBegin()
    {
        if (!CanBegin) return Deny("Нужны три доставленных осколка и завершённая синхронизация.");
        var localEye = transform.InverseTransformPoint(eye.transform.position);
        if (localEye.z < .05f || Vector3.Distance(eye.transform.position, transform.TransformPoint(ApertureCenter)) > 3.4f)
            return Deny("Подойдите к центральному узлу портала.");
        foreach (var r in cracks) if (!r || !r.sharedMaterial) return Deny("Каналы портала не связаны.");
        foreach (var a in anchors) if (!a) return Deny("Узел портала не связан.");
        if (!inactiveSurface || inactiveSurface == gameObject || !inactiveSurface.transform.IsChildOf(transform))
            return Deny("Внутренняя поверхность портала не связана.");
        CollectHousing();
        AssetPresenter = new PortalFinaleAssetPresenter(transform, legacyPortal);
        if (!AssetPresenter.Valid) { AssetPresenter.Dispose(); AssetPresenter = null; return Deny("Исходный эффект портала недоступен."); }
        // Never hand structural frame/socket/shard renderers to the dissolve presenter.
        Visuals = new PortalFinaleVisuals(transform, ApertureCenter, ApertureSize, anchors, panelRenderers, cracks);
        if (!Visuals.Valid) { Visuals.Dispose(); Visuals = null; AssetPresenter.Dispose(); AssetPresenter = null; return Deny("Визуальная система портала недоступна."); }
        PrepareCameraTextures();
        Clock = Convergence = Opening = Dissolution = 0;
        openingCue = false; FrameCollidersDisabled = false; PanelCollidersDisabled = false;
        Current = State.Converging; ActivationCount++; LastDenial = "";
        SetNodeVisible(false);
        BuildFeedback();
        if (chargeAudio && chargeAudio.clip) chargeAudio.Play();
        if (loopAudio && loopAudio.clip) loopAudio.Play();
        PhaseHaptics.Pulse(initiatingHand, .10f, .09f);
        Debug.Log("[PortalFinale] Explicit activation accepted at settled 3/3.");
        return true;
    }

    bool Deny(string reason) { LastDenial = reason; DeniedCount++; return false; }
    static float Smooth(float a, float b, float t) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, t));

    void CollectHousing()
    {
        var renderers = new List<Renderer>();
        foreach (var r in GetComponentsInChildren<MeshRenderer>(true))
            if (r.enabled && r.gameObject.activeInHierarchy && (!nodeRoot || !r.transform.IsChildOf(nodeRoot.transform))
                && (!legacyPortal || !r.transform.IsChildOf(legacyPortal.transform))
                && (!inactiveSurface || !r.transform.IsChildOf(inactiveSurface.transform))) renderers.Add(r);
        housing = renderers.ToArray();
        var colliders = new List<Collider>();
        foreach (var c in GetComponentsInChildren<Collider>(true))
            if ((!nodeRoot || !c.transform.IsChildOf(nodeRoot.transform)) && (!legacyPortal || !c.transform.IsChildOf(legacyPortal.transform))
                && (!inactiveSurface || !c.transform.IsChildOf(inactiveSurface.transform))) colliders.Add(c);
        frameColliders = colliders.ToArray(); colliderStates = new bool[frameColliders.Length];
        for (int i = 0; i < frameColliders.Length; i++) colliderStates[i] = frameColliders[i].enabled;
        panelRenderers = inactiveSurface.GetComponentsInChildren<MeshRenderer>(true);
        panelColliders = inactiveSurface.GetComponentsInChildren<Collider>(true);
        panelColliderStates = new bool[panelColliders.Length];
        for (int i = 0; i < panelColliders.Length; i++) panelColliderStates[i] = panelColliders[i].enabled;
    }

    void ClearPanelColliders()
    {
        // The current authored panel has no collider. If one is added later, clear
        // only that aperture blocker, never the retained structural frame.
        if (panelColliders != null) foreach (var c in panelColliders) if (c) c.enabled = false;
        PanelCollidersDisabled = true;
    }

    void BuildNode()
    {
        nodeRoot = new GameObject("PortalFinale_CentralNode (runtime)");
        nodeRoot.transform.SetParent(transform, false);
        nodeRoot.transform.localPosition = new Vector3(0, 1.8f, .32f);
        nodeCollider = nodeRoot.AddComponent<BoxCollider>(); nodeCollider.size = new Vector3(.32f,.30f,.12f);
        ActivationNode = nodeRoot.AddComponent<XRSimpleInteractable>();
        ActivationNode.colliders.Clear(); ActivationNode.colliders.Add(nodeCollider);
        ActivationNode.interactionManager = FindFirstObjectByType<XRInteractionManager>();
        nodeMesh = new Mesh { name = "PortalFinale_Node_Diamond (owned)" };
        nodeMesh.vertices = new[] { new Vector3(0,.09f,0), new Vector3(.075f,0,0), new Vector3(0,-.09f,0), new Vector3(-.075f,0,0),
            new Vector3(0,.057f,0), new Vector3(.043f,0,0), new Vector3(0,-.057f,0), new Vector3(-.043f,0,0) };
        nodeMesh.subMeshCount = 3;
        nodeMesh.SetTriangles(new[] { 0,1,4,1,5,4 },0); nodeMesh.SetTriangles(new[] { 1,2,5,2,6,5 },1);
        nodeMesh.SetTriangles(new[] { 2,3,6,3,7,6,3,0,7,0,4,7 },2);
        nodeMesh.RecalculateNormals(); nodeMesh.RecalculateBounds();
        var filter = nodeRoot.AddComponent<MeshFilter>(); filter.sharedMesh = nodeMesh;
        nodeRenderer = nodeRoot.AddComponent<MeshRenderer>(); nodeRenderer.shadowCastingMode = ShadowCastingMode.Off;
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        foreach (var color in new[] {new Color(.02f,.60f,.9f),new Color(.65f,.22f,.9f),new Color(.8f,.03f,.07f)})
        {
            var mat = new Material(shader) { name = "Finale activation facet (runtime)" };
            mat.SetColor("_BaseColor",color); mat.SetColor("_EmissionColor",color*.35f); mat.EnableKeyword("_EMISSION"); mat.SetFloat("_Cull",0);
            nodeMaterials.Add(mat);
        }
        nodeRenderer.sharedMaterials = nodeMaterials.ToArray(); nodeBlock = new MaterialPropertyBlock();
        var label = new GameObject("Trigger label"); label.transform.SetParent(nodeRoot.transform,false);
        label.transform.localPosition = new Vector3(0,-1.31f,.015f); label.transform.localRotation = Quaternion.Euler(0,180,0);
        nodeLabel = label.AddComponent<TextMeshPro>(); nodeLabel.text = "СИНХРОНИЗАЦИЯ\n<color=#8FA5AD>Наведите луч на узел · Trigger</color>";
        if (reality.guidanceFont) nodeLabel.font = reality.guidanceFont;
        nodeLabel.fontSize = .48f; nodeLabel.alignment = TextAlignmentOptions.Center; nodeLabel.color = new Color(.85f,.9f,.94f);
        nodeLabel.rectTransform.sizeDelta = new Vector2(1.55f,.18f);
        nodeLabel.textWrappingMode = TextWrappingModes.NoWrap;
    }

    void SetNodeVisible(bool value)
    {
        if (!nodeRoot) return;
        if (nodeRoot.activeSelf != value) nodeRoot.SetActive(value);
        if (ActivationNode) ActivationNode.enabled = value;
        if (nodeCollider) nodeCollider.enabled = value;
    }

    void BuildFeedback()
    {
        feedbackRoot = new GameObject("PortalFinale_Feedback (runtime)"); feedbackRoot.transform.SetParent(transform,false);
        feedbackRoot.transform.localPosition = ApertureCenter;
        lights = new Light[3];
        var colors = new[] { new Color(.05f,.55f,1),new Color(.65f,.2f,1),new Color(1,.035f,.07f) };
        for(int i=0;i<3;i++)
        {
            var go = new GameObject("Portal response "+i); go.transform.SetParent(feedbackRoot.transform,false);
            go.transform.localPosition = new Vector3((i-1)*.48f, i==2?.65f:0,.65f);
            lights[i]=go.AddComponent<Light>(); lights[i].type=LightType.Point; lights[i].range=3.2f;
            lights[i].shadows=LightShadows.None; lights[i].color=colors[i]; lights[i].intensity=0;
        }
        var sound = Resources.Load<PortalFinaleAudioSet>("PortalFinale/AudioSet");
        chargeAudio = Source("Convergence", sound ? sound.charge : null, .20f, false);
        openingAudio = Source("Aperture opening", sound ? sound.opening : null, .32f, false);
        loopAudio = Source("Open aperture", sound ? sound.loop : null, 0, true);
    }
    AudioSource Source(string label, AudioClip clip, float volume, bool loop)
    {
        var go = new GameObject(label); go.transform.SetParent(feedbackRoot.transform,false);
        var source=go.AddComponent<AudioSource>(); source.playOnAwake=false; source.clip=clip; source.volume=volume; source.loop=loop;
        source.spatialBlend=1; source.dopplerLevel=0; source.rolloffMode=AudioRolloffMode.Linear; source.minDistance=.7f; source.maxDistance=9;
        SpatialRiftAudioRouter.Current?.RouteSfx(source); return source;
    }
    void UpdateFeedback()
    {
        if(lights!=null) for(int i=0;i<lights.Length;i++) if(lights[i])
        {
            lights[i].intensity = Mathf.Lerp(.8f*Convergence,.24f,Opening) + approachResponse*.32f;
            lights[i].color=Color.Lerp(i==0?new Color(.05f,.55f,1):i==1?new Color(.65f,.2f,1):new Color(1,.035f,.07f),new Color(.42f,.53f,1),Opening*.6f);
        }
        if(loopAudio) { loopAudio.volume=(.14f+approachResponse*.09f)*Opening; loopAudio.pitch=1+approachResponse*.035f; }
        if(chargeAudio) chargeAudio.volume=.20f*(1-Opening);
    }

    public void SetApproachResponse(float value) => approachResponse = Mathf.Clamp01(value);
    public void BeginReturnPresentation()
    {
        returnOwnsPresentation = true;
        if (chargeAudio) chargeAudio.Stop();
        if (openingAudio) openingAudio.Stop();
        if (loopAudio) loopAudio.Stop();
        if (lights != null) foreach (var light in lights) if (light) light.intensity = 0;
        RestoreCameraTextures();
    }
    public void ResumeAfterReturnFailure()
    {
        returnOwnsPresentation = false;
        // CommitReturn released these copies while retreating to passthrough. Reacquire
        // the visible portal's depth; Update still releases the steady loop's colour copy.
        if (IsOpen && eye && !cameraTexturesOwned) PrepareCameraTextures();
        if (loopAudio && loopAudio.clip) loopAudio.Play();
    }

    void OnDisable() => ResetPresentation();
    void PrepareCameraTextures()
    {
        // The purchased distortion reads URP scene colour/depth. Scope the copy to
        // this presentation instead of changing the project's pipeline settings.
        finaleCameraData = eye.GetComponent<UniversalAdditionalCameraData>();
        cameraDataCreated = !finaleCameraData;
        if (!finaleCameraData) finaleCameraData = eye.gameObject.AddComponent<UniversalAdditionalCameraData>();
        originalColorOption = finaleCameraData.requiresColorOption;
        originalDepthOption = finaleCameraData.requiresDepthOption;
        finaleCameraData.requiresColorOption = CameraOverrideOption.On;
        finaleCameraData.requiresDepthOption = CameraOverrideOption.On;
        cameraTexturesOwned = true;
    }
    void RestoreCameraTextures()
    {
        if (!cameraTexturesOwned) return;
        if (finaleCameraData)
        {
            finaleCameraData.requiresColorOption = originalColorOption;
            finaleCameraData.requiresDepthOption = originalDepthOption;
            if (cameraDataCreated) Destroy(finaleCameraData);
        }
        cameraTexturesOwned = cameraDataCreated = false;
        finaleCameraData = null;
    }
    void ResetPresentation()
    {
        returnOwnsPresentation = false; approachResponse = 0;
        RestoreCameraTextures();
        AssetPresenter?.Dispose(); AssetPresenter=null;
        Visuals?.Dispose(); Visuals=null;
        if(panelColliders!=null) for(int i=0;i<panelColliders.Length;i++) if(panelColliders[i]) panelColliders[i].enabled=panelColliderStates[i];
        FrameCollidersDisabled=false;
        PanelCollidersDisabled=false;
        if(feedbackRoot) { foreach(var source in feedbackRoot.GetComponentsInChildren<AudioSource>()) source.Stop(); Destroy(feedbackRoot); }
        lights=null; Current=State.Dormant; Clock=Convergence=Opening=Dissolution=0;
        if(owner) owner.SetFinaleOpen(false);
        SetNodeVisible(false);
    }
    void OnDestroy()
    {
        RestoreCameraTextures();
        AssetPresenter?.Dispose();
        Visuals?.Dispose();
        if(nodeRoot) Destroy(nodeRoot);
        if(nodeMesh) Destroy(nodeMesh);
        foreach(var mat in nodeMaterials) if(mat) Destroy(mat);
    }
#if UNITY_EDITOR
    /// <summary>Synthetic Trigger edge; bypasses hover only, not proximity/progress/phase/tracking gates.</summary>
    public bool EditorTrigger(bool held)
    {
        bool rising=held&&!triggerLatched; triggerLatched=held;
        return rising && owner && owner.TryActivatePortal();
    }
#endif
}
