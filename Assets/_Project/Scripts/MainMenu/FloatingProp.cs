using UnityEngine;

/// <summary>
/// Slow hover + gentle rotation for one non-interactive menu workspace prop. Works in local space
/// around the authored pose. The intro takes over (<see cref="Released"/>) when the prop is pulled
/// into the portal. Optional "unstable" jitter for the crystal. No allocations.
/// </summary>
[DisallowMultipleComponent]
public sealed class FloatingProp : MonoBehaviour
{
    public float bobHeight = .012f;
    public float bobSpeed = .55f;
    public Vector3 spinDegreesPerSecond = new Vector3(0, 6, 0);
    public float swayDegrees = 3f;
    public float phase;
    [Tooltip("Crystal only: small random flicker/jitter of scale and position.")]
    public bool unstable;
    [Tooltip("Order in which the intro pulls props into the portal (crystal = 0).")]
    public int suctionOrder = 1;

    public bool Released { get; private set; }
    public Vector3 BaseLocalPosition => basePosition;

    Vector3 basePosition, baseScale;
    Quaternion baseRotation;
    float spinAngle;

    void Awake()
    {
        basePosition = transform.localPosition; baseRotation = transform.localRotation; baseScale = transform.localScale;
    }

    public void Release() => Released = true;

    void Update()
    {
        if (Released) return;
        float t = Time.unscaledTime * bobSpeed + phase;
        var offset = new Vector3(Mathf.Sin(t * .7f) * bobHeight * .35f, Mathf.Sin(t) * bobHeight, Mathf.Cos(t * .8f) * bobHeight * .25f);
        spinAngle += Time.unscaledDeltaTime;
        var sway = Quaternion.Euler(Mathf.Sin(t * .9f) * swayDegrees, 0, Mathf.Cos(t * .6f) * swayDegrees);
        var spin = Quaternion.Euler(spinDegreesPerSecond * spinAngle);
        var scale = baseScale;
        if (unstable)
        {
            float n = Mathf.PerlinNoise(Time.unscaledTime * 6f, phase);
            scale *= 1f + (n - .5f) * .08f;
            offset += new Vector3(Mathf.PerlinNoise(phase, Time.unscaledTime * 9f) - .5f, 0, Mathf.PerlinNoise(Time.unscaledTime * 8f, phase + 3) - .5f) * .004f;
        }
        transform.localPosition = basePosition + offset;
        transform.localRotation = baseRotation * sway * spin;
        transform.localScale = scale;
    }
}
