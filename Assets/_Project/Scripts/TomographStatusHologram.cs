using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using TMPro;

/// <summary>World-locked status feedback. All puzzle changes arrive as events.</summary>
public sealed class TomographStatusHologram : MonoBehaviour
{
    public enum Status { Locked, Unlocking, Calibrated, Completed }
    public RingPuzzleController puzzle;
    public RealityShiftController reality;
    public Material lineMaterial,glassMaterial,particleMaterial;
    public TMP_FontAsset font;
    public Status State {get;private set;}
    public int DenialCount {get;private set;}
    public int UnlockCount {get;private set;}
    public bool IsFaded=>State==Status.Completed&&opacity<=0;
    public Transform Display=>display;
    public string StatusText=>label?label.text:"";
    Transform display,lockRoot;
    LineRenderer triangle,seal,check,scan;
    LineRenderer[] nodes,links;
    Renderer[] lockParts;
    Mesh emitterMesh;
    TextMeshPro label;
    ParticleSystem particles;
    MaterialPropertyBlock block;
    AudioSource audioSource;
    AudioClip negative,positive;
    XRBaseInputInteractor lastInput;
    float reaction,elapsed,opacity=1;
    void OnEnable(){puzzle.LockedInteractionAttempted+=Denied;puzzle.CalibrationRestored+=Unlock;puzzle.StateChanged+=CycleChanged;}
    void OnDisable(){puzzle.LockedInteractionAttempted-=Denied;puzzle.CalibrationRestored-=Unlock;puzzle.StateChanged-=CycleChanged;}
    void Start()
    {
        block=new MaterialPropertyBlock();
        var emitter=PhaseVisuals.Plate("Tomograph phase emitter",transform,glassMaterial,.075f,.045f,.008f);
        emitterMesh=emitter.GetComponent<MeshFilter>().sharedMesh;
        emitter.transform.localRotation=Quaternion.Euler(90,0,0);PhaseVisuals.Tint(emitter,block,new Color(.025f,.07f,.085f));
        var bracket=PhaseVisuals.Line("Console emitter support",transform,lineMaterial,.009f,Vector3.zero,new Vector3(0,-.025f,0),new Vector3(-.22f,-.045f,.22f));PhaseVisuals.Tint(bracket,block,new Color(.065f,.08f,.09f));
        var emitterRing=PhaseVisuals.Line("Emitter aperture",transform,lineMaterial,.0012f);PhaseVisuals.Arc(emitterRing,.016f,1);emitterRing.transform.localRotation=Quaternion.Euler(90,0,0);emitterRing.transform.localPosition=Vector3.up*.002f;PhaseVisuals.Tint(emitterRing,block,PhaseVisuals.Cyan*.3f);
        display=PhaseVisuals.Child("Projected status",transform).transform;display.localPosition=Vector3.up*.25f;
        display.localScale=Vector3.one*MRGuidancePanel.PresentationScale;
        triangle=PhaseVisuals.Line("Warning triangle",display,lineMaterial,.0024f,new Vector3(0,.12f),new Vector3(.12f,-.082f),new Vector3(-.12f,-.082f),new Vector3(0,.12f));
        lockRoot=PhaseVisuals.Child("Closed lock",display).transform;
        PhaseVisuals.Line("Lock body",lockRoot,lineMaterial,.0025f,new Vector3(-.026f,.004f),new Vector3(.026f,.004f),new Vector3(.026f,-.039f),new Vector3(-.026f,-.039f),new Vector3(-.026f,.004f));
        var shackle=PhaseVisuals.Line("Lock shackle",lockRoot,lineMaterial,.003f);PhaseVisuals.Arc(shackle,.02f,.5f);shackle.transform.localRotation=Quaternion.Euler(0,0,90);shackle.transform.localPosition=Vector3.up*.005f;
        PhaseVisuals.Line("Key slot",lockRoot,lineMaterial,.003f,new Vector3(0,-.01f),new Vector3(0,-.027f));lockParts=lockRoot.GetComponentsInChildren<Renderer>();
        seal=PhaseVisuals.Line("Calibrated seal",display,lineMaterial,.0027f);PhaseVisuals.Arc(seal,.106f,1);seal.enabled=false;
        check=PhaseVisuals.Line("Confirmed check",display,lineMaterial,.006f,new Vector3(-.042f,0),new Vector3(-.012f,-.028f),new Vector3(.046f,.035f));check.enabled=false;
        nodes=new LineRenderer[3];links=new LineRenderer[2];
        for(int i=0;i<3;i++){nodes[i]=PhaseVisuals.Line("Calibration node "+i,display,lineMaterial,.002f);PhaseVisuals.Arc(nodes[i],.007f,1);nodes[i].transform.localPosition=new Vector3((i-1)*.044f,-.06f,-.004f);}
        for(int i=0;i<2;i++)links[i]=PhaseVisuals.Line("Calibration link "+i,display,lineMaterial,.0014f,new Vector3(-.037f+i*.044f,-.06f),new Vector3(-.007f+i*.044f,-.06f));
        scan=PhaseVisuals.Line("Local scanning line",display,lineMaterial,.001f,new Vector3(-.095f,0,-.004f),new Vector3(.095f,0,-.004f));
        label=PhaseVisuals.Text("Status only",display,font,"Калибровка недоступна.",.18f,new Vector2(.32f,.047f));label.transform.localPosition=new Vector3(0,-.122f,-.006f);
        particles=PhaseVisuals.Particles(transform,particleMaterial,24);
        audioSource=gameObject.AddComponent<AudioSource>();audioSource.playOnAwake=false;audioSource.spatialBlend=1;audioSource.volume=.12f;audioSource.minDistance=.4f;audioSource.maxDistance=4;
        negative=Tone("Local negative",260,180,.13f);positive=Tone("Local confirmation",680,950,.24f);
        if(puzzle.CalibrationGranted)Unlock();
    }
    static AudioClip Tone(string name,float from,float to,float seconds)
    {
        int rate=22050,count=Mathf.RoundToInt(rate*seconds);var clip=AudioClip.Create(name,count,1,rate,false);var values=new float[count];float phase=0;
        for(int i=0;i<count;i++){float t=i/(float)count;phase+=Mathf.Lerp(from,to,t)*Mathf.PI*2/rate;values[i]=Mathf.Sin(phase)*Mathf.Sin(Mathf.PI*t)*.2f;}clip.SetData(values,0);return clip;
    }
    void Denied(XRBaseInputInteractor input)
    {
        if(State!=Status.Locked||!display)return;DenialCount++;reaction=.32f;lastInput=input;
        audioSource.PlayOneShot(negative);if(input)input.SendHapticImpulse(.08f,.045f);
        PhaseVisuals.Burst(particles,display.position,PhaseVisuals.Orange,3);
    }
    void Unlock()
    {
        if(State!=Status.Locked||!display)return;State=Status.Unlocking;elapsed=0;UnlockCount++;
        audioSource.PlayOneShot(positive);
        if(lastInput)lastInput.SendHapticImpulse(.11f,.07f);
        else
        {
            // Return is requested with left X; confirmation must not depend on
            // having tried a locked ring earlier. Do not warn on absent devices.
            var device=UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.LeftHand);
            if(device.isValid&&device.TryGetHapticCapabilities(out var capabilities)&&capabilities.supportsImpulse)
                device.SendHapticImpulse(0,.11f,.07f);
        }
    }
    void CycleChanged(RingPuzzleController.CycleState state)
    {if(state==RingPuzzleController.CycleState.Scanning){State=Status.Completed;elapsed=0;}}
    void Update()
    {
        if(!display)return;
        // Do not re-enable any renderers while the lab dissolve owns visibility.
        if(reality&&reality.Layer!=RealityShiftController.RealityLayer.Laboratory)return;
        elapsed+=Time.deltaTime;reaction=Mathf.Max(0,reaction-Time.deltaTime);
        Color color=State==Status.Locked?PhaseVisuals.Orange:State==Status.Unlocking?Color.Lerp(PhaseVisuals.Orange,PhaseVisuals.Cyan,Mathf.Clamp01(elapsed/.7f)):PhaseVisuals.Green;
        if(State==Status.Unlocking)
        {
            if(elapsed>.28f&&lockRoot.gameObject.activeSelf){lockRoot.gameObject.SetActive(false);PhaseVisuals.Burst(particles,display.position,PhaseVisuals.Cyan,16);}
            if(elapsed>=.7f){State=Status.Calibrated;label.text="Калибровка подтверждена.";triangle.enabled=false;seal.enabled=true;check.enabled=true;}
        }
        if(State==Status.Completed){float s=Mathf.Lerp(1,.18f,Mathf.SmoothStep(0,1,elapsed/.7f));display.localScale=Vector3.one*(s*MRGuidancePanel.PresentationScale);opacity=1-Mathf.InverseLerp(1.1f,2.1f,elapsed);}
        float jitter=(State==Status.Unlocking||reaction>0)?Mathf.Sin(Time.time*73)*.0017f:Mathf.Sin(Time.time*1.6f)*.0003f;
        display.localPosition=new Vector3(jitter,.25f,0);
        scan.enabled=State==Status.Locked||State==Status.Unlocking;scan.transform.localPosition=Vector3.up*(State==Status.Unlocking?Mathf.Lerp(-.085f,.12f,elapsed/.7f):Mathf.Sin(Time.time*.65f)*.065f);
        PhaseVisuals.Tint(scan,block,State==Status.Unlocking?PhaseVisuals.Cyan:color*.35f,opacity);
        PhaseVisuals.Tint(triangle,block,color*(.7f+reaction),opacity);
        foreach(var r in lockParts)PhaseVisuals.Tint(r,block,color*(.85f+reaction),opacity);
        PhaseVisuals.Tint(seal,block,color,opacity);PhaseVisuals.Tint(check,block,color,opacity);
        for(int i=0;i<3;i++)PhaseVisuals.Tint(nodes[i],block,color*.6f,opacity);
        foreach(var link in links){link.enabled=State!=Status.Locked;PhaseVisuals.Tint(link,block,color*.5f,opacity);}
        label.color=new Color(.78f,.94f,.95f,opacity);
        if(IsFaded)display.gameObject.SetActive(false);
    }
    void OnDestroy(){if(negative)Destroy(negative);if(positive)Destroy(positive);if(emitterMesh)Destroy(emitterMesh);}
}
