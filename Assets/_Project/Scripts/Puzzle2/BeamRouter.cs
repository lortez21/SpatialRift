using UnityEngine;

/// <summary>
/// Horizontal energy beam from the generator nozzle. Reflections are analytic (mirror segments),
/// walls/furniture come from a preallocated non-allocating raycast. Bounded segment count,
/// no per-frame allocations. Rendering: one core + one soft glow LineRenderer per segment.
/// </summary>
[DisallowMultipleComponent]
public sealed class BeamRouter : MonoBehaviour
{
    public const int MaxSegments = 6;
    public enum Stop { None, Wall, BackFace, Body, Generator, Receiver, ReceiverWrongSide, Limit }

    public Transform nozzle;
    public ReflectorUnit[] route = new ReflectorUnit[3];
    public Transform receiver;
    [Tooltip("Direction the receiver aperture faces (beam must arrive against it).")] public Vector3 receiverAperture = Vector3.forward;
    public float receiverRadius = .2f;
    public Transform generatorCenter;
    public float generatorRadius = .62f;
    public Transform ignoreRoot;
    public Transform ignoreRig;
    public float maxDistance = 12f;
    public LineRenderer[] cores = new LineRenderer[MaxSegments];
    public LineRenderer[] glows = new LineRenderer[MaxSegments];
    public ParticleSystem impactSparks;
    [ColorUsage(false, true)] public Color coreColor = new Color(1f, .86f, 1f);
    [ColorUsage(false, true)] public Color glowColor = new Color(.62f, .24f, 1f);

    // Results (valid after Trace()).
    public int SegmentCount { get; private set; }
    public Stop StopReason { get; private set; }
    public int CorrectPrefix { get; private set; }   // 0..3 reflectors visited in order
    public bool ReceiverHit { get; private set; }
    public bool Solved => ReceiverHit && CorrectPrefix == route.Length;
    public int VisitCount { get; private set; }
    public int TraceCount { get; private set; }
    public Vector3 EndPoint => points[SegmentCount];
    public Vector3 Point(int i) => points[i];

    readonly Vector3[] points = new Vector3[MaxSegments + 1];
    readonly int[] segmentTarget = new int[MaxSegments];   // reflector index hit at the end of each segment, −1 otherwise
    readonly RaycastHit[] hits = new RaycastHit[16];
    readonly int[] visits = new int[MaxSegments];
    float nextSpark;

    /// <summary>Recomputes the path. Pure function of reflector poses + static colliders.</summary>
    public void Trace()
    {
        TraceCount++;
        Vector3 p = nozzle.position, d = nozzle.forward; d.y = 0; d.Normalize();
        float y = p.y;
        points[0] = p; SegmentCount = 0; StopReason = Stop.Limit; ReceiverHit = false; CorrectPrefix = 0; VisitCount = 0;
        int last = -1; bool inOrder = true;
        for (int s = 0; s < MaxSegments; s++)
        {
            float best = maxDistance; int target = -1; Stop stop = Stop.Wall; Vector3 normal = Vector3.zero;
            // Reflectors: mirror plane segment, otherwise the frame body.
            for (int i = 0; i < route.Length; i++)
            {
                if (i == last) continue;
                var r = route[i]; var n = r.Normal; var c = r.Center; c.y = y;
                float dn = Vector3.Dot(d, n);
                if (Mathf.Abs(dn) > .02f)
                {
                    float t = Vector3.Dot(c - p, n) / dn;
                    if (t > .001f && t < best)
                    {
                        var h = p + d * t; var tangent = new Vector3(-n.z, 0, n.x);
                        if (Mathf.Abs(Vector3.Dot(h - c, tangent)) <= r.mirrorHalfWidth)
                        { best = t; target = i; stop = dn < 0 ? Stop.None : Stop.BackFace; normal = n; continue; }
                    }
                }
                if (RayCircle(p, d, c, r.bodyRadius, out float tb) && tb < best) { best = tb; target = i; stop = Stop.Body; }
            }
            if (generatorCenter && s > 0)
            {
                var g = generatorCenter.position; g.y = y;
                if (RayCircle(p, d, g, generatorRadius, out float tg) && tg < best) { best = tg; target = -1; stop = Stop.Generator; }
            }
            if (receiver)
            {
                var rc = receiver.position; rc.y = y;
                if (RayCircle(p, d, rc, receiverRadius, out float tr) && tr < best)
                {
                    best = tr; target = -1;
                    stop = Vector3.Dot(d, -receiverAperture.normalized) > .9f ? Stop.Receiver : Stop.ReceiverWrongSide;
                }
            }
            // Static world (walls, doors, furniture). Puzzle and player colliders are ignored.
            int count = Physics.RaycastNonAlloc(p, d, hits, best, ~0, QueryTriggerInteraction.Ignore);
            for (int h = 0; h < count; h++)
            {
                var col = hits[h].collider;
                if (!col || hits[h].distance <= .001f || hits[h].distance >= best) continue;
                var tr = col.transform;
                if ((ignoreRoot && tr.IsChildOf(ignoreRoot)) || (ignoreRig && tr.IsChildOf(ignoreRig))) continue;
                best = hits[h].distance; target = -1; stop = Stop.Wall;
            }
            p += d * best; p.y = y;
            points[s + 1] = p; segmentTarget[s] = (stop == Stop.None) ? target : -1; SegmentCount = s + 1;
            if (stop == Stop.None)
            {
                visits[VisitCount++] = target;
                if (inOrder && target == CorrectPrefix) CorrectPrefix++; else inOrder = false;
                d = d - 2f * Vector3.Dot(d, normal) * normal; d.y = 0; d.Normalize();
                last = target; continue;
            }
            StopReason = stop;
            ReceiverHit = stop == Stop.Receiver && inOrder && CorrectPrefix == route.Length;
            return;
        }
        StopReason = Stop.Limit;
    }

    static bool RayCircle(Vector3 p, Vector3 d, Vector3 c, float radius, out float t)
    {
        t = 0; var m = p - c; m.y = 0;
        float b = Vector3.Dot(m, d), cc = m.sqrMagnitude - radius * radius;
        if (cc > 0 && b > 0) return false;
        float disc = b * b - cc; if (disc < 0) return false;
        t = -b - Mathf.Sqrt(disc); if (t < .001f) t = .001f; return true;
    }

    /// <summary>True when segment i ends on the correct next reflector (or the receiver after all three).</summary>
    public bool SegmentCorrect(int i)
    {
        if (i >= SegmentCount) return false;
        if (i < route.Length) return i < CorrectPrefix;
        return i == route.Length && Solved;
    }

    /// <summary>Applies the last trace to the pre-created LineRenderers. intensity 0 hides the beam.</summary>
    public void Render(float intensity, float flicker, float time)
    {
        for (int i = 0; i < MaxSegments; i++)
        {
            bool on = intensity > .001f && i < SegmentCount;
            if (cores[i] && cores[i].enabled != on) cores[i].enabled = on;
            if (glows[i] && glows[i].enabled != on) glows[i].enabled = on;
            if (!on) continue;
            bool good = SegmentCorrect(i);
            float k = intensity * (good ? 1f : .62f) * flicker;
            float shimmer = .9f + .1f * Mathf.Sin(time * 11f + i * 1.7f);
            SetSegment(cores[i], points[i], points[i + 1], coreColor * (k * shimmer), good ? 1f : .8f);
            SetSegment(glows[i], points[i], points[i + 1], glowColor * k, good ? .5f : .28f);
        }
        if (impactSparks && intensity > .2f && StopReason != Stop.Receiver && Time.time > nextSpark)
        {
            nextSpark = Time.time + .18f;
            impactSparks.Emit(new ParticleSystem.EmitParams { position = points[SegmentCount], velocity = Random.insideUnitSphere * .25f, startSize = .012f, startLifetime = .35f, startColor = glowColor * intensity }, 1);
        }
    }

    static void SetSegment(LineRenderer line, Vector3 a, Vector3 b, Color c, float alpha)
    {
        line.SetPosition(0, a); line.SetPosition(1, b);
        c.a = alpha; line.startColor = c; line.endColor = c;
    }

    public void Hide() { for (int i = 0; i < MaxSegments; i++) { if (cores[i]) cores[i].enabled = false; if (glows[i]) glows[i].enabled = false; } }
}
