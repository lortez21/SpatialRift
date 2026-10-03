using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>World-space flight presentation. No camera or gameplay-state ownership.</summary>
[DisallowMultipleComponent]
public sealed class BlueShardFlightVFX : MonoBehaviour
{
    public Material energyMaterial;
    Transform root;
    MeshRenderer body;
    TrailRenderer trail;
    LineRenderer signal,halo;
    ParticleSystem sparks;
    AudioSource source,destinationSource;
    AudioClip chargeSound,flightSound,landingSound;
    XRBaseInputInteractor input;
    float nextSpark,fadeAt=-1,nextHaptic;
    bool flying,signaled;
    Vector3 destinationPosition;
    public bool TrailEmitting=>trail&&trail.emitting;
    public bool SignalVisible=>signal&&signal.enabled;
    public int ParticleCount=>sparks?sparks.particleCount:0;
    public bool EffectsIdle=>!flying&&!TrailEmitting&&!SignalVisible&&(!halo||!halo.enabled);
    public int LaunchCount {get;private set;}
    public int LandingCount {get;private set;}
    Vector3 Center=>body?body.bounds.center:transform.position;
    static readonly Color Blue=new Color(.12f,.67f,1f,.65f);

    void Build()
    {
        if(root)return;
        body=GetComponentInChildren<MeshRenderer>();
        root=new GameObject("Blue shard flight presentation").transform;
        root.position=Center;
        trail=root.gameObject.AddComponent<TrailRenderer>();
        trail.sharedMaterial=energyMaterial;trail.time=.24f;trail.minVertexDistance=.025f;
        trail.widthCurve=new AnimationCurve(new Keyframe(0,.022f),new Keyframe(.3f,.014f),new Keyframe(1,0));
        trail.colorGradient=new Gradient{colorKeys=new[]{new GradientColorKey(new Color(.42f,.92f,1),0),new GradientColorKey(new Color(.035f,.28f,.72f),1)},alphaKeys=new[]{new GradientAlphaKey(.8f,0),new GradientAlphaKey(0,1)}};
        trail.numCapVertices=2;trail.numCornerVertices=2;trail.emitting=false;
        trail.shadowCastingMode=ShadowCastingMode.Off;trail.receiveShadows=false;
        signal=PhaseVisuals.Line("Direction pulse on doorway route",root,energyMaterial,.009f);signal.useWorldSpace=true;signal.enabled=false;
        signal.startColor=new Color(.08f,.4f,.8f,0);signal.endColor=new Color(.25f,.85f,1,.7f);
        halo=PhaseVisuals.Line("Palm energy ring",root,energyMaterial,.004f);halo.startColor=halo.endColor=Blue;PhaseVisuals.Arc(halo,.08f,1);halo.enabled=false;
        halo.transform.localRotation=Quaternion.Euler(90,0,0);
        sparks=PhaseVisuals.Particles(root,energyMaterial,48);
        var r=sparks.GetComponent<ParticleSystemRenderer>();r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
        source=root.gameObject.AddComponent<AudioSource>();source.playOnAwake=false;source.spatialBlend=1;source.dopplerLevel=0;
        source.rolloffMode=AudioRolloffMode.Linear;source.minDistance=.5f;source.maxDistance=18;source.volume=.27f;
        destinationSource=PhaseVisuals.Child("Socket answering chime",root).AddComponent<AudioSource>();
        destinationSource.playOnAwake=false;destinationSource.spatialBlend=1;destinationSource.dopplerLevel=0;
        destinationSource.rolloffMode=AudioRolloffMode.Linear;destinationSource.minDistance=.5f;destinationSource.maxDistance=18;destinationSource.volume=.12f;
        chargeSound=Tone("Shard rising resonance",360,740,.95f,.35f);
        flightSound=Tone("Shard flight resonance",740,420,3.6f,.16f);
        landingSound=Tone("Shard socket chime",720,1080,.48f,.5f);
    }
    static AudioClip Tone(string name,float from,float to,float seconds,float gain)
    {
        const int rate=22050;var values=new float[Mathf.CeilToInt(seconds*rate)];float phase=0;
        for(int i=0;i<values.Length;i++)
        {
            float t=i/(float)values.Length;phase+=Mathf.Lerp(from,to,t)*Mathf.PI*2/rate;
            float envelope=Mathf.Min(1,t*15)*Mathf.Min(1,(1-t)*8);
            values[i]=(Mathf.Sin(phase)+.25f*Mathf.Sin(phase*1.5f))*gain*envelope;
        }
        var clip=AudioClip.Create(name,values.Length,1,rate,false);clip.SetData(values,0);return clip;
    }
    public void Begin(XRBaseInputInteractor interactor)
    {
        Build();ResetEffects();input=interactor;root.position=Center;
        source.PlayOneShot(chargeSound);nextHaptic=0;nextSpark=0;halo.enabled=true;
    }
    public void Charge(float t)
    {
        halo.enabled=true;halo.transform.localScale=Vector3.one*Mathf.Lerp(.65f,1.15f,t);
        halo.startColor=halo.endColor=new Color(.15f,.75f,1,.25f+.5f*t);
        if(Time.time>=nextHaptic){nextHaptic=Time.time+.12f;Haptic(Mathf.Lerp(.035f,.13f,t),.045f);}
        Emit(1,.07f);
    }
    public void Signal(Vector3[] route,float progress)
    {
        halo.enabled=false;signal.enabled=true;signal.positionCount=18;
        // A short travelling pulse follows the validated doorway route, with depth testing.
        Vector3 offset=Center-transform.position;
        if(progress>.65f&&!signaled)
        {
            signaled=true;destinationPosition=route[route.Length-1]+offset;destinationSource.transform.position=destinationPosition;destinationSource.PlayOneShot(landingSound);
        }
        for(int i=0;i<18;i++)
        {
            float f=Mathf.Clamp01(progress*1.15f-.15f+i/17f*.15f)*(route.Length-1);
            int n=Mathf.Min(route.Length-2,Mathf.FloorToInt(f));
            signal.SetPosition(i,Vector3.Lerp(route[n],route[n+1],f-n)+offset);
        }
    }
    public void StartFlight()
    {
        signal.enabled=false;halo.enabled=false;trail.Clear();trail.emitting=true;flying=true;LaunchCount++;
        source.Stop();source.PlayOneShot(flightSound);Haptic(.15f,.065f);
    }
    public void Flight(float progress)
    {trail.time=Mathf.Lerp(.27f,.16f,progress);Emit(2,.035f);}
    void Emit(int count,float radius)
    {
        if(Time.time<nextSpark)return;nextSpark=Time.time+.055f;
        for(int i=0;i<count;i++)sparks.Emit(new ParticleSystem.EmitParams{position=Center+Random.insideUnitSphere*radius,velocity=Random.insideUnitSphere*.08f,startLifetime=.32f,startSize=Random.Range(.003f,.009f),startColor=Blue},1);
    }
    public void Approach(){trail.emitting=false;flying=false;source.volume=.2f;}
    public void Land()
    {
        LandingCount++;trail.emitting=false;source.Stop();source.volume=.27f;source.PlayOneShot(landingSound);
        PhaseVisuals.Burst(sparks,Center,Blue,12);Haptic(.17f,.09f);fadeAt=Time.time+.6f;
    }
    void Haptic(float amplitude,float seconds)
    {
#if UNITY_EDITOR
        // Simulated controllers have no physical haptics; do not request unsupported capabilities.
        if(!UnityEngine.XR.XRSettings.isDeviceActive)return;
#endif
        if(input)input.SendHapticImpulse(amplitude,seconds);
    }
    void LateUpdate()
    {
        if(!root)return;root.position=Center;
        if(signaled)destinationSource.transform.position=destinationPosition;
        if(fadeAt>=0&&Time.time>=fadeAt){trail.Clear();sparks.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);fadeAt=-1;}
    }
    public void ResetEffects()
    {
        flying=false;signaled=false;fadeAt=-1;
        if(trail){trail.emitting=false;trail.Clear();}if(signal)signal.enabled=false;if(halo)halo.enabled=false;
        if(sparks)sparks.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);if(source)source.Stop();if(destinationSource)destinationSource.Stop();
    }
    void OnDisable()=>ResetEffects();
    void OnDestroy()
    {
        if(root)Destroy(root.gameObject);if(chargeSound)Destroy(chargeSound);if(flightSound)Destroy(flightSound);if(landingSound)Destroy(landingSound);
    }
}
