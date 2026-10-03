using UnityEngine;

/// <summary>One bounded emissive wave shared by all future shard colors. No lights or transparent shells.</summary>
public sealed class PortalFramePulse : MonoBehaviour
{
    [SerializeField] Renderer[] rails;
    [SerializeField, Min(0.1f)] float duration = 1.1f;
    [SerializeField, Min(0.1f)] float travelDistance = 3.2f;
    [SerializeField] float width = 0.18f;
    MaterialPropertyBlock block;
    float startTime;
    bool playing;
    Vector3 origin;
    Color color;
    public bool IsPlaying => playing;
    public int PlayCount { get; private set; }
    public void Play(Vector3 position, Color tint)
    {
        origin = position; color = tint; startTime = Time.time; playing = true; PlayCount++;
        Apply(0);
    }
    void Awake() { block = new MaterialPropertyBlock(); Apply(-10); }
    void Update()
    {
        if (!playing) return;
        float t = Mathf.Clamp01((Time.time - startTime) / duration);
        Apply(t * travelDistance);
        if (t >= 1) { playing = false; Apply(-10); }
    }
    void Apply(float distance)
    {
        if (block == null) block = new MaterialPropertyBlock();
        block.SetVector("_PulseOrigin", origin);
        block.SetColor("_PulseColor", color);
        block.SetFloat("_PulseDistance", distance);
        block.SetFloat("_PulseWidth", width);
        if (rails != null) foreach (var r in rails) if (r) r.SetPropertyBlock(block);
    }
    void OnDisable() { playing = false; Apply(-10); }
}
