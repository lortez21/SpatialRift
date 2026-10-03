using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;

/// <summary>
/// START → intro portal in MainMenu_MR (≈10.7 s), then Maingame_MR is activated under a fully black
/// frame (LoadSceneMode.Single: the menu rig, canvas, props and VFX are destroyed with this scene, so
/// two XR rigs never coexist). The portal is the purchased Vefects Portal 01 (project wrapper
/// VFX_IntroPortal01 → Fade In / Loop / Fade Out), free-standing at gaze height ~1.3 m in front of the
/// player where the menu was. The Main Camera is never moved; the XR Origin is not moved here at all.
/// The timeline is evaluated from one clamped clock each frame (no per-frame allocations).
/// </summary>
[DisallowMultipleComponent]
public sealed class IntroPortalSequence : MonoBehaviour
{
    [Header("Scene")]
    [Tooltip("Visual centre of the temporary portal; placed once at START in front of the player.")]
    public Transform portalRoot;
    public IntroPortalVFX portal;
    public ParticleSystem windParticles;      // inward stream around the portal (project particles)
    public ParticleSystem ambientParticles;   // faint workspace motes
    public FloatingProp[] props;              // crystal has suctionOrder 0
    public RectTransform startButton;
    public UnityEngine.UI.Image startButtonGlow;
    [Tooltip("Horizontal distance head → portal plane (m).")]
    public float portalDistance = 1.2f;

    [Header("Audio (SFX group)")]
    public AudioSource portalAudio;           // 3D at the portal
    public AudioSource portalAudio2;          // 3D at the portal (suction overlaps spawn tail)
    public AudioSource voice;                 // 2D
    public AudioClip spawnClip, suctionClip, voiceClip;

    [Header("Comfort overlay")]
    public Mesh overlaySphere;
    public Material overlayMaterial;

    [Header("Timeline (seconds after START)")]
    public float musicFade = 2f;
    public float dissolveStart = .15f, dissolveEnd = .95f;
    public float spawnSfxAt = .5f;            // loud onset of the file at +0.43 s ≈ portal appears
    public float portalOpenAt = .9f;          // Vefects Fade In starts where the canvas was
    public float voiceAfterReadable = .5f;
    public float crystalAt = 3.6f, crystalDuration = 1.3f;
    public float suctionSfxAt = 4.2f;         // loud onset at +1.42 s ≈ main suction
    public float propsAt = 4.8f, propStagger = .4f, propDuration = 2.2f;
    public float comfortStart = 4.8f, comfortFull = 9.2f;
    public float growStart = 7.6f, growEnd = 10.2f, growScale = 2.8f;
    public float blackStart = 10.2f, blackEnd = 10.7f;
    public float maxDarken = .35f, maxVignette = .75f;
    [Tooltip("Background load of Maingame_MR starts right after START so any loading hitch falls on the click/dissolve, not mid-portal.")]
    public float loadAt = .25f;
    [Tooltip("Max clock advance per frame: a loading hitch pauses the sequence instead of skipping beats.")]
    public float maxStep = .1f;

    public bool Running { get; private set; }
    public float Clock { get; private set; }
    public bool VoicePlayed { get; private set; }
    public int VoicePlayCount { get; private set; }
    public float VoiceAt { get; private set; } = -1;
    public float ReadableAt { get; private set; } = -1;
    public float PortalOpenedAt { get; private set; } = -1;
    public float SpawnSfxAt { get; private set; } = -1;
    public float SuctionSfxAt { get; private set; } = -1;
    public float BlackAt { get; private set; } = -1;
    public float ActivatedAt { get; private set; } = -1;
    public float PortalHeadDistance { get; private set; } = -1;
    public float MaxGrowth { get; private set; }
    public readonly List<string> PropOrder = new List<string>();
    public readonly List<float> PropGoneAt = new List<float>();
    public Vector3 CameraLocalAtStart { get; private set; }
    public Quaternion CameraLocalRotAtStart { get; private set; }
    public Vector3 OriginAtStart { get; private set; }
    public Quaternion OriginRotAtStart { get; private set; }
    public float MaxOriginDrift { get; private set; }
    public ComfortOverlay Overlay { get; private set; }
    public int HapticPulses { get; private set; }
#if UNITY_EDITOR
    /// <summary>Editor QA: hold scene activation after black so the final frame can be inspected.</summary>
    public static bool EditorHoldActivation;
#endif

    MainMenuController menu;
    HapticImpulsePlayer[] haptics;
    Vector3 portalBase;

    struct Flight { public FloatingProp prop; public float start, duration, side0; public Vector3 local0; public Quaternion rot0; public Vector3 scale0, axis; public float spin, side; public bool started, gone; }
    Flight[] flights;

    void Awake()
    {
        if (portal) portal.HideAll();
        if (windParticles) windParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    public void Begin(MainMenuController controller)
    {
        if (Running) return;
        menu = controller; Running = true;
        StartCoroutine(Run());
    }

    /// <summary>Free-standing portal: plane ahead of the head along the placement direction, centred on the gaze.</summary>
    void PlacePortal(Transform eye, float floorY)
    {
        var fwd = menu.PlacementForward.sqrMagnitude > .5f ? menu.PlacementForward : Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
        var head = eye.position;
        var p = head + fwd * portalDistance;
        // This is a floating rift at the player's gaze, not a floor effect. Placing the mesh centre at
        // half its height left the aperture below the hands (and cropped at the bottom of the view).
        p.y = Mathf.Max(head.y, floorY + portal.visualHeight * .5f);
        portalRoot.SetPositionAndRotation(p, Quaternion.LookRotation(fwd, Vector3.up)); // +Z away from the player
        portalBase = p;
        PortalHeadDistance = Vector3.ProjectOnPlane(p - head, Vector3.up).magnitude;
    }

    IEnumerator Run()
    {
        var origin = menu.origin;
        var eye = origin.Camera;
        CameraLocalAtStart = eye.transform.localPosition; CameraLocalRotAtStart = eye.transform.localRotation;
        OriginAtStart = origin.transform.position; OriginRotAtStart = origin.transform.rotation;
        haptics = origin.GetComponentsInChildren<HapticImpulsePlayer>(true);
        Overlay = ComfortOverlay.Create(eye.GetComponent<Camera>(), overlaySphere, overlayMaterial, "Intro comfort overlay (runtime)");
        PlacePortal(eye.transform, origin.transform.position.y);
        BuildFlights();
        if (menu.music) menu.music.FadeOut(musicFade);
        Debug.Log($"[IntroPortal] START accepted: Vefects Portal 01 at {PortalHeadDistance:F2} m in front of the head.");

        AsyncOperation load = null;
        float t = 0, nextHaptic = 0;
        bool spawnPlayed = false, suctionPlayed = false, canvasHidden = false;
        while (true)
        {
            t += Mathf.Min(Time.unscaledDeltaTime, maxStep); Clock = t;
            MaxOriginDrift = Mathf.Max(MaxOriginDrift, Vector3.Distance(origin.transform.position, OriginAtStart));

            // 1. Button light, 4. canvas dissolve (props stay).
            float flash = t < .35f ? Mathf.Sin(t / .35f * Mathf.PI) : 0;
            if (startButton) startButton.localScale = Vector3.one * (1 + .05f * flash);
            if (startButtonGlow) { var c = startButtonGlow.color; c.a = flash; startButtonGlow.color = c; }
            if (menu.logo) menu.logo.boost = flash;
            if (!canvasHidden)
            {
                float d = Mathf.InverseLerp(dissolveStart, dissolveEnd, t);
                menu.canvasGroup.alpha = 1 - Mathf.SmoothStep(0, 1, d);
                menu.canvasGroup.transform.localScale = menu.CanvasBaseScale * Mathf.Lerp(1, 1.04f, d);
                if (d >= 1) { menu.HideCanvas(); canvasHidden = true; }
            }

            // 6/10. Spawn SFX and the real Vefects Portal 01 (Fade In → Loop).
            if (!spawnPlayed && t >= spawnSfxAt) { Play(portalAudio, spawnClip); spawnPlayed = true; SpawnSfxAt = t; }
            if (PortalOpenedAt < 0 && t >= portalOpenAt) { portal.Open(); PortalOpenedAt = t; }
            if (PortalOpenedAt >= 0)
            {
                if (ReadableAt < 0 && t - PortalOpenedAt >= portal.readableDelay) ReadableAt = t;
                float pull = Mathf.InverseLerp(crystalAt, growEnd, t);
                portal.instability = Mathf.Lerp(.35f, 1f, pull);
            }

            // 11. VO once, ~0.5 s after the portal is readable.
            if (!VoicePlayed && ReadableAt >= 0 && t >= ReadableAt + voiceAfterReadable)
            {
                VoicePlayed = true; VoicePlayCount++; VoiceAt = t;
                if (voice && voiceClip) { voice.clip = voiceClip; voice.loop = false; voice.Play(); }
            }

            // 17. Suction SFX; 13-16. crystal first, then the other props on twisted accelerating paths.
            if (!suctionPlayed && t >= suctionSfxAt) { Play(portalAudio2, suctionClip); suctionPlayed = true; SuctionSfxAt = t; }
            UpdateFlights(t);

            // 18. Wind particles + haptics grow.
            float wind = Mathf.InverseLerp(crystalAt, blackStart, t);
            if (windParticles)
            {
                if (wind > 0 && !windParticles.isPlaying) windParticles.Play(true);
                var em = windParticles.emission; em.rateOverTime = Mathf.Lerp(8f, 90f, wind * wind);
                var main = windParticles.main; main.simulationSpeed = Mathf.Lerp(.8f, 2.2f, wind);
            }
            if (ambientParticles) { var m = ambientParticles.main; m.simulationSpeed = 1 + wind * 2.5f; }
            if (t >= suctionSfxAt && t < blackEnd && t >= nextHaptic)
            {
                nextHaptic = t + .1f;
                float amp = Mathf.Lerp(.06f, .55f, Mathf.InverseLerp(suctionSfxAt, blackStart, t));
                foreach (var h in haptics) if (h && h.isActiveAndEnabled) { h.SendHapticImpulse(amp, .12f); HapticPulses++; }
            }

            // 19. Darken + cool tint + vignette, 20. portal grows/approaches to cover the view, 23. short fade to black.
            float comfort = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(comfortStart, comfortFull, t));
            float black = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(blackStart, blackEnd, t));
            Overlay.Set(maxDarken * comfort, maxVignette * comfort, black);
            float g = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(growStart, growEnd, t));
            portal.growth = Mathf.Lerp(1, growScale, g * g);
            MaxGrowth = Mathf.Max(MaxGrowth, portal.growth);
            // The centre rises to eye height and comes ~0.25 m closer (still well beyond the hands).
            var target = new Vector3(portalBase.x, eye.transform.position.y, portalBase.z) - portalRoot.forward * .25f;
            portalRoot.position = Vector3.Lerp(portalBase, target, g);
            if (BlackAt < 0 && black >= 1) { BlackAt = t; Debug.Log("[IntroPortal] Fully black at t=" + t.ToString("F2") + " s; activating Maingame_MR."); }

            // 24. Load Maingame_MR in the background; activate only under the full black frame.
            if (load == null && t >= loadAt)
            {
                load = SceneManager.LoadSceneAsync(SpatialRiftFlow.GameScene, LoadSceneMode.Single);
                load.allowSceneActivation = false;
            }
            bool editorHold = false;
#if UNITY_EDITOR
            editorHold = EditorHoldActivation;
#endif
            if (BlackAt >= 0 && load != null && load.progress >= .9f && !editorHold)
            {
                foreach (var h in haptics) if (h) h.SendHapticImpulse(0, .01f);
                if (voice) voice.Stop();
                portal.Shutdown(); // nothing keeps simulating while the scene switches
                SpatialRiftFlow.MarkIntroHandoff();
                ActivatedAt = t;
                load.allowSceneActivation = true;
                yield break;
            }
            yield return null;
        }
    }

    void Play(AudioSource s, AudioClip clip)
    {
        if (!s || !clip) return;
        s.clip = clip; s.loop = false; s.Play();
    }

    void BuildFlights()
    {
        var list = new List<FloatingProp>();
        foreach (var p in props) if (p && p.gameObject.activeInHierarchy) list.Add(p);
        list.Sort((a, b) => a.suctionOrder.CompareTo(b.suctionOrder));
        flights = new Flight[list.Count];
        int other = 0;
        for (int i = 0; i < list.Count; i++)
        {
            var p = list[i];
            bool crystal = p.suctionOrder == 0;
            float start = crystal ? crystalAt : propsAt + other++ * propStagger;
            float seed = (i * 7.31f) % 1f;
            flights[i] = new Flight
            {
                prop = p, start = start, duration = crystal ? crystalDuration : propDuration + seed * .4f,
                spin = (crystal ? 420f : 540f) * (i % 2 == 0 ? 1 : -1), side = (seed - .5f) * .5f,
                axis = new Vector3(.3f + seed, 1f, .5f - seed).normalized
            };
        }
    }

    void UpdateFlights(float t)
    {
        if (flights == null) return;
        var pos = portalRoot.position; var rot = portalRoot.rotation; var inv = Quaternion.Inverse(rot);
        for (int i = 0; i < flights.Length; i++)
        {
            ref var f = ref flights[i];
            if (f.gone || t < f.start) continue;
            var tr = f.prop.transform;
            if (!f.started)
            {
                f.started = true; f.prop.Release();
                f.local0 = inv * (tr.position - pos); f.rot0 = tr.rotation; f.scale0 = tr.localScale;
                f.side0 = Mathf.Sign(f.local0.z == 0 ? 1 : f.local0.z);
                PropOrder.Add(f.prop.name);
            }
            float u = Mathf.Clamp01((t - f.start) / f.duration);
            float e = Mathf.Pow(u, 2.3f); // accelerating
            float angle = f.spin * e * Mathf.Deg2Rad;
            float radial = 1 - e;
            float cs = Mathf.Cos(angle), sn = Mathf.Sin(angle);
            var xy = new Vector2(f.local0.x * cs - f.local0.y * sn, f.local0.x * sn + f.local0.y * cs) * radial;
            float bulge = Mathf.Sin(u * Mathf.PI) * f.side; // twisted, not straight
            var local = new Vector3(xy.x + bulge, xy.y + bulge * .4f, Mathf.Lerp(f.local0.z, -f.side0 * .2f, e));
            tr.position = pos + rot * local;
            tr.rotation = Quaternion.AngleAxis(720f * e * e, f.axis) * f.rot0;
            tr.localScale = f.scale0 * Mathf.Lerp(1f, .55f, e);
            // Disappears only after crossing the portal plane (local z = 0), whichever side it came from.
            if (local.z * f.side0 < -.02f)
            {
                f.gone = true; tr.gameObject.SetActive(false);
                PropGoneAt.Add(t);
            }
        }
    }
}
