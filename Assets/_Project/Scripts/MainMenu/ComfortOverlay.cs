using UnityEngine;

/// <summary>
/// Head-locked comfort overlay: one small inside-out sphere parented under the Main Camera
/// (the camera itself is never moved or rotated). Drives darkening, cool tint, peripheral vignette
/// and full black through a MaterialPropertyBlock. Created once; destroyed with its scene.
/// </summary>
public sealed class ComfortOverlay : MonoBehaviour
{
    static readonly int DarkenId = Shader.PropertyToID("_Darken"), VignetteId = Shader.PropertyToID("_Vignette"), BlackId = Shader.PropertyToID("_Black");
    MeshRenderer meshRenderer;
    MaterialPropertyBlock block;
    public float Darken { get; private set; }
    public float Vignette { get; private set; }
    public float Black { get; private set; }

    public static ComfortOverlay Create(Camera eye, Mesh sphere, Material material, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(eye.transform, false);
        go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one * .5f; // built-in sphere has radius .5 → .25 m
        go.AddComponent<MeshFilter>().sharedMesh = sphere;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        r.allowOcclusionWhenDynamic = false;
        var o = go.AddComponent<ComfortOverlay>();
        o.meshRenderer = r; o.block = new MaterialPropertyBlock();
        o.Set(0, 0, 0);
        return o;
    }

    public void Set(float darken, float vignette, float black)
    {
        Darken = darken; Vignette = vignette; Black = black;
        if (!meshRenderer) return;
        meshRenderer.enabled = darken > .001f || vignette > .001f || black > .001f;
        block.SetFloat(DarkenId, darken); block.SetFloat(VignetteId, vignette); block.SetFloat(BlackId, black);
        meshRenderer.SetPropertyBlock(block);
    }
}
