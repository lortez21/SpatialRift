using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>Snapshots presentation and collision, not the gameplay hierarchy.
/// Coroutines, shard identity, door state and portal progress survive a shift.</summary>
public sealed class LabPhaseDissolve : MonoBehaviour
{
    public Transform labRoot;
    public Shader dissolveShader;
    public Material particleMaterial;
    public Color phaseColor = new Color(.04f,.68f,.9f);
    struct Visual { public Renderer renderer; public Material[] original, phase; public bool enabled; }
    readonly List<Visual> visuals = new List<Visual>();
    readonly Dictionary<Material,Material> materials = new Dictionary<Material,Material>();
    Collider[] colliders; bool[] colliderStates;
    XRBaseInteractable[] interactables; bool[] interactionStates;
    Light[] lights; bool[] lightStates;
    AudioSource[] audioSources; float[] audioVolumes;
    Animator[] animators; float[] animatorSpeeds;
    bool[] animatorEnabled, animatorKeepState, animatorWriteDefaults;
    bool animatorWritersSuspended;
    ParticleSystem particles;
    Vector3 waveOrigin;
    float maxRadius, lastRadius;
    bool captured;
    public bool Hidden { get; private set; }
    public int VisibleColliderCount
    {
        get { int count=0; if(colliders!=null)foreach(var c in colliders)if(c&&c.enabled&&c.gameObject.activeInHierarchy)count++;return count; }
    }

    /// <summary>Phase tint for the next transition (edge colour + particle material). Blue values are the serialized defaults.</summary>
    public void SetPhaseStyle(Color color,Material particles)
    {
        phaseColor=color;
        if(particles)particleMaterial=particles;
        if(this.particles)this.particles.GetComponent<ParticleSystemRenderer>().sharedMaterial=particleMaterial;
    }
    public void Capture(Vector3 origin, Transform presentationExclusion = null, bool suspendAnimatorWriters = false)
    {
        if(captured) return;
        captured=true; waveOrigin=origin; maxRadius=1;
        foreach(var r in labRoot.GetComponentsInChildren<Renderer>(true))
        {
            if(presentationExclusion && r.transform.IsChildOf(presentationExclusion))continue;
            if(!(r is MeshRenderer)&&!(r is SkinnedMeshRenderer))
            { visuals.Add(new Visual{renderer=r,enabled=r.enabled});continue; }
            var source=r.sharedMaterials;
            var phase=new Material[source.Length];
            for(int i=0;i<source.Length;i++)
            {
                if(!source[i])continue;
                if(!materials.TryGetValue(source[i],out var material))
                {
                    // Only the monitor atlas retains its unlit, vertex-coloured shader during the wave.
                    // The flag belongs to this disposable clone, never to the original material.
                    bool atlas=source[i].shader&&source[i].shader.name=="SpatialRift/MonitorAtlas"
                        &&source[i].HasProperty("_AtlasPhaseDissolve");
                    material=atlas?new Material(source[i]):new Material(dissolveShader);
                    material.name=source[i].name+" (runtime phase)";
                    if(!atlas)material.CopyPropertiesFromMaterial(source[i]);
                    material.renderQueue=2000;
                    if(atlas)material.SetFloat("_AtlasPhaseDissolve",1f);
                    else
                    {
                        if(!source[i].HasProperty("_BaseMap")&&source[i].HasProperty("_MainTex"))material.SetTexture("_BaseMap",source[i].GetTexture("_MainTex"));
                        if(!source[i].HasProperty("_BaseColor")&&source[i].HasProperty("_Color"))material.SetColor("_BaseColor",source[i].GetColor("_Color"));
                    }
                    materials.Add(source[i],material);
                }
                phase[i]=material;
            }
            visuals.Add(new Visual{renderer=r,original=source,phase=phase,enabled=r.enabled});
            if(r.gameObject.activeInHierarchy&&r.enabled)maxRadius=Mathf.Max(maxRadius,Vector3.Distance(origin,r.bounds.center)+r.bounds.extents.magnitude);
        }
        colliders=labRoot.GetComponentsInChildren<Collider>(true); colliderStates=new bool[colliders.Length];
        for(int i=0;i<colliders.Length;i++){colliderStates[i]=colliders[i].enabled;colliders[i].enabled=false;}
        interactables=labRoot.GetComponentsInChildren<XRBaseInteractable>(true);interactionStates=new bool[interactables.Length];
        for(int i=0;i<interactables.Length;i++){interactionStates[i]=interactables[i].enabled;interactables[i].enabled=false;}
        lights=labRoot.GetComponentsInChildren<Light>(true);lightStates=new bool[lights.Length];
        for(int i=0;i<lights.Length;i++){lightStates[i]=lights[i].enabled;lights[i].enabled=false;}
        audioSources=labRoot.GetComponentsInChildren<AudioSource>(true);audioVolumes=new float[audioSources.Length];
        for(int i=0;i<audioSources.Length;i++){audioVolumes[i]=audioSources[i].volume;audioSources[i].volume=0;}
        animators=labRoot.GetComponentsInChildren<Animator>(true);animatorSpeeds=new float[animators.Length];
        animatorWritersSuspended=suspendAnimatorWriters;
        animatorEnabled=new bool[animators.Length]; animatorKeepState=new bool[animators.Length];
        animatorWriteDefaults=new bool[animators.Length];
        for(int i=0;i<animators.Length;i++)
        {
            var animator=animators[i];
            animatorSpeeds[i]=animator.speed; animatorEnabled[i]=animator.enabled;
            animatorKeepState[i]=animator.keepAnimatorStateOnDisable;
            animatorWriteDefaults[i]=animator.writeDefaultValuesOnDisable;
            animator.speed=0;
            if(suspendAnimatorWriters)
            {
                // A paused Animator still evaluates PPtr material curves (vendor PC screens).
                // The terminal wave owns those slots; preserve playback state for rollback.
                animator.keepAnimatorStateOnDisable=true;
                animator.writeDefaultValuesOnDisable=false;
                animator.enabled=false;
            }
        }
        lastRadius=-1;
        PrepareVisuals();
    }
    public void PrepareVisuals()
    {
        foreach(var item in visuals)if(item.renderer)
        {
            item.renderer.enabled=item.enabled && item.phase!=null;
            if(item.phase!=null)item.renderer.sharedMaterials=item.phase;
        }
    }
    public void SetProgress(float hiddenFraction)
    {
        float radius=Mathf.Lerp(-1,maxRadius+1,Mathf.SmoothStep(0,1,hiddenFraction));
        Shader.SetGlobalVector("_RiftPhaseOrigin",waveOrigin);
        Shader.SetGlobalColor("_RiftPhaseColor",phaseColor);
        Shader.SetGlobalFloat("_RiftPhaseRadius",radius);
        int budget=12;
        foreach(var item in visuals)
        {
            if(budget<=0)break;
            var r=item.renderer;
            if(!r||!item.enabled||!r.gameObject.activeInHierarchy||r is ParticleSystemRenderer)continue;
            float distance=Vector3.Distance(waveOrigin,r.bounds.center);
            if(distance<Mathf.Min(radius,lastRadius)||distance>Mathf.Max(radius,lastRadius))continue;
            Emit(r.bounds.ClosestPoint(waveOrigin),4);budget-=4;
        }
        lastRadius=radius;
    }
    public void Hide()
    {
        foreach(var item in visuals)if(item.renderer)item.renderer.enabled=false;
        Hidden=true;
    }
    public void Restore()
    {
        foreach(var item in visuals)if(item.renderer){if(item.original!=null)item.renderer.sharedMaterials=item.original;item.renderer.enabled=item.enabled;}
        for(int i=0;i<colliders.Length;i++)if(colliders[i])colliders[i].enabled=colliderStates[i];
        for(int i=0;i<interactables.Length;i++)if(interactables[i])interactables[i].enabled=interactionStates[i];
        for(int i=0;i<lights.Length;i++)if(lights[i])lights[i].enabled=lightStates[i];
        for(int i=0;i<audioSources.Length;i++)if(audioSources[i])audioSources[i].volume=audioVolumes[i];
        for(int i=0;i<animators.Length;i++)if(animators[i])
        {
            animators[i].speed=animatorSpeeds[i];
            if(animatorWritersSuspended)
            {
                animators[i].enabled=animatorEnabled[i];
                animators[i].keepAnimatorStateOnDisable=animatorKeepState[i];
                animators[i].writeDefaultValuesOnDisable=animatorWriteDefaults[i];
            }
        }
        animatorWritersSuspended=false;
        Hidden=false;
        ClearMaterials(); captured=false; visuals.Clear();
    }
    void Emit(Vector3 point,int count)
    {
        if(!particles)
        {
            var go=new GameObject("Phase edge particles");go.transform.SetParent(transform,false);
            particles=go.AddComponent<ParticleSystem>();particles.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=particles.main;main.loop=false;main.playOnAwake=false;main.maxParticles=96;main.simulationSpace=ParticleSystemSimulationSpace.World;
            var emission=particles.emission;emission.enabled=false;var shape=particles.shape;shape.enabled=false;
            particles.GetComponent<ParticleSystemRenderer>().sharedMaterial=particleMaterial;
        }
        for(int i=0;i<count;i++)particles.Emit(new ParticleSystem.EmitParams{position=point+Random.insideUnitSphere*.12f,velocity=Vector3.up*.16f+Random.insideUnitSphere*.1f,startLifetime=.5f,startSize=.012f,startColor=phaseColor},1);
    }
    void ClearMaterials(){foreach(var m in materials.Values)if(m)Destroy(m);materials.Clear();}
    void OnDestroy(){ClearMaterials();}
}
