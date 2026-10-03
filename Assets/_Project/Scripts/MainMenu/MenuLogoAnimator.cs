using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Subtle life for the logo assembly: the three shard sprites float, sway and pulse independently
/// (phase offsets), each with a soft glow copy of its own sprite; the rift backdrop breathes slowly.
/// The logo sits in a nested Canvas so these changes do not rebuild the button/panel batches.
/// </summary>
[DisallowMultipleComponent]
public sealed class MenuLogoAnimator : MonoBehaviour
{
    [System.Serializable]
    public sealed class Shard
    {
        public RectTransform rect;
        public Image glow;
        public float phase;
        public float floatAmplitude = 6f; // canvas units (mm)
        public float swayDegrees = 4f;
        [HideInInspector] public Vector2 basePosition;
        [HideInInspector] public float baseRotation;
        [HideInInspector] public Color baseGlow;
    }

    public Shard[] shards;
    public Image backdrop;
    public float speed = .8f;
    [Range(0, 1)] public float glowPulse = .35f;
    /// <summary>Extra brightness during the START flash (0..1).</summary>
    public float boost;
    Color backdropBase;

    void Awake()
    {
        foreach (var s in shards)
        {
            if (s.rect == null) continue;
            s.basePosition = s.rect.anchoredPosition; s.baseRotation = s.rect.localEulerAngles.z;
            if (s.glow) s.baseGlow = s.glow.color;
        }
        if (backdrop) backdropBase = backdrop.color;
    }

    void Update()
    {
        float t = Time.unscaledTime * speed;
        foreach (var s in shards)
        {
            if (s.rect == null) continue;
            float p = t + s.phase;
            s.rect.anchoredPosition = s.basePosition + new Vector2(Mathf.Sin(p * .8f) * s.floatAmplitude * .4f, Mathf.Sin(p) * s.floatAmplitude);
            s.rect.localRotation = Quaternion.Euler(0, 0, s.baseRotation + Mathf.Sin(p * .7f + 1.3f) * s.swayDegrees);
            float pulse = .5f + .5f * Mathf.Sin(p * 1.6f + s.phase * 2f);
            s.rect.localScale = Vector3.one * (1f + pulse * .04f + boost * .08f);
            if (s.glow)
            {
                var c = s.baseGlow; c.a = Mathf.Clamp01(s.baseGlow.a * (1f - glowPulse + glowPulse * 2f * pulse) + boost * .5f);
                s.glow.color = c;
            }
        }
        if (backdrop)
        {
            var c = backdropBase; c.a = Mathf.Clamp01(backdropBase.a * (.85f + .15f * Mathf.Sin(t * .9f)) + boost * .2f);
            backdrop.color = c;
        }
    }
}
