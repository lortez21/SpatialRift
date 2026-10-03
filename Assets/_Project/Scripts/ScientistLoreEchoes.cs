using UnityEngine;

/// <summary>Visual-only echoes. No collider, interaction, reward or game-state ownership.</summary>
public sealed class ScientistLoreEchoes : MonoBehaviour
{
    public RealityShiftController reality;
    public PhaseCalibrationNetwork network;
    public ScientistLorePropSet sourcePrefab;
    public Material echoMaterial,particleMaterial;
    public float brightness=.14f;
    public int ActiveCount {get;private set;}
    public bool Dissolved {get;private set;}
    public GameObject Instance=>instance?instance.gameObject:null;
    public Transform[] ActiveProps=>active;
    ScientistLorePropSet instance;
    Transform[] active;
    Vector3[] starts;
    Quaternion[] rotations;
    Renderer[][] renderers;
    MaterialPropertyBlock block;
    ParticleSystem particles;
    float age,successAt=-1;
    void OnEnable(){reality.StateChanged+=Sync;network.PresentationChanged+=Sync;network.CalibratedOnce+=Complete;}
    void OnDisable(){reality.StateChanged-=Sync;network.PresentationChanged-=Sync;network.CalibratedOnce-=Complete;}
    void Sync()
    {
        if(reality.Layer!=RealityShiftController.RealityLayer.Reality){if(instance)instance.gameObject.SetActive(false);ActiveCount=0;return;}
        if(!network.Ready||instance)return;
        instance=Instantiate(sourcePrefab,transform);instance.name="Scientist phase echoes (runtime)";
        var pose=network.AnomalyPose;instance.transform.SetPositionAndRotation(pose.position,pose.rotation);
        active=new[]{instance.researchBinder,instance.energyFlask,instance.researcherBadge};instance.portalBlueprints.gameObject.SetActive(false);
        // Keep the panel's +/-0.62m side lanes clear. Props sit above/below the anomaly.
        starts=new[]{new Vector3(.43f,.50f,.05f),new Vector3(-.42f,.51f,.04f),new Vector3(-.22f,-.57f,.08f)};
        rotations=new[]{Quaternion.Euler(65,25,12),Quaternion.Euler(0,-15,-8),Quaternion.Euler(5,180,-12)};
        renderers=new Renderer[3][];block=new MaterialPropertyBlock();
        for(int i=0;i<3;i++)
        {
            active[i].gameObject.SetActive(true);active[i].localPosition=starts[i];active[i].localRotation=rotations[i];
            renderers[i]=active[i].GetComponentsInChildren<Renderer>(true);
            foreach(var r in renderers[i])
            {
                // Preserve the source's albedo for binder/badge recognition, while
                // using one shared unlit echo shader and per-renderer property data.
                Texture texture=r.sharedMaterial&&r.sharedMaterial.HasProperty("_BaseMap")?r.sharedMaterial.GetTexture("_BaseMap"):r.sharedMaterial&&r.sharedMaterial.HasProperty("_MainTex")?r.sharedMaterial.GetTexture("_MainTex"):null;
                var mats=r.sharedMaterials;for(int m=0;m<mats.Length;m++)mats[m]=echoMaterial;r.sharedMaterials=mats;
                block.Clear();block.SetTexture("_MainTex",texture?texture:Texture2D.whiteTexture);block.SetFloat("_TextureFloor",.35f);
                // LAB opaque albedo alpha is not transparency (it can encode smoothness).
                block.SetFloat("_UseTextureAlpha",i<2?0:1);r.SetPropertyBlock(block);
                r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;
            }
        }
        ActiveCount=3;Dissolved=false;age=0;successAt=-1;particles=PhaseVisuals.Particles(transform,particleMaterial,24);
    }
    void Complete(){if(instance&&successAt<0){successAt=age;PhaseVisuals.Burst(particles,network.AnomalyPose.position,PhaseVisuals.Cyan*.25f,12);}}
    void Update()
    {
        if(!instance||!instance.gameObject.activeSelf||Dissolved)return;age+=Time.deltaTime;
        float t=successAt<0?0:Mathf.Clamp01((age-successAt)/.75f),smooth=Mathf.SmoothStep(0,1,t);
        for(int i=0;i<3;i++)
        {
            Vector3 drift=new Vector3(Mathf.Sin(age*.32f+i)*.015f,Mathf.Sin(age*.55f+i)*.019f,0);
            active[i].localPosition=Vector3.Lerp(starts[i]+drift,Vector3.forward*.10f,smooth);
            active[i].localRotation=rotations[i]*Quaternion.Euler(Mathf.Sin(age*.4f+i)*3,Mathf.Sin(age*.3f+i)*4,0);
            foreach(var r in renderers[i])
            {
                // Echo intensity is linear radiance, not an sRGB UI colour. SetColor
                // would gamma-convert these already dim values a second time.
                r.GetPropertyBlock(block);block.SetVector("_BaseColor",new Vector4(brightness*.64f,brightness*.85f,brightness,1));block.SetFloat("_Opacity",.42f*(1-t));block.SetFloat("_Dissolve",t);r.SetPropertyBlock(block);
            }
        }
        if(t>=1){Dissolved=true;ActiveCount=0;instance.gameObject.SetActive(false);}
    }
}
