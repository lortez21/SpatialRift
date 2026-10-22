#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public static partial class SpatialRiftBridgeCommands
{
    static C3LightningReviewObserver LightningObserver() => Resources.FindObjectsOfTypeAll<C3LightningReviewObserver>()
        .FirstOrDefault(o => o && o.gameObject.scene.IsValid() && o.gameObject.scene.isLoaded);

    public static string C3LightningInspect(string args)
    {
        var portal = Object.FindFirstObjectByType<PortalProgressController>(FindObjectsInactive.Include);
        if (!portal) return "REFUSED: no portal controller";
        var channels = C3LightningReviewCapture.Channels(portal);
        string file = System.IO.Path.Combine(C3LightningReviewCapture.Root, "QA", C3LightningReviewCapture.Unique("inspect_" + args) + ".txt");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file));
        File.WriteAllText(file, C3LightningReviewCapture.Inspect(portal, channels));
        return "Read-only lightning inspection saved: " + file;
    }

    /// <summary>label|redReveal; synchronous Edit-only composition fixture, never gameplay evidence.</summary>
    public static string C3LightningPreview(string args)
    {
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            return "REFUSED: preview is Edit Mode only. Use passive C3LightningWatch for real progression.";
        var portal = Object.FindFirstObjectByType<PortalProgressController>(FindObjectsInactive.Include);
        if (!portal) return "REFUSED: no portal controller";
        var channels = C3LightningReviewCapture.Channels(portal);
        if (channels.Length != 3 || channels.Any(c => !c.Valid)) return "REFUSED: all three renderer/anchor bindings are required";
        // Parent visibility is never forced: an inactive laboratory cannot be made visible by this fixture.
        if (channels.Any(c => c.renderer.transform.parent && !c.renderer.transform.parent.gameObject.activeInHierarchy))
            return "REFUSED: a crack parent is hidden; no parent or laboratory visibility is forced";
        var fields = (args ?? "").Split('|');
        float reveal = .45f;
        if (fields.Length > 1 && (!float.TryParse(fields[1], NumberStyles.Float, CultureInfo.InvariantCulture, out reveal)
            || float.IsNaN(reveal) || float.IsInfinity(reveal) || reveal < -.1f || reveal > .45f))
            return "Use label|redReveal, with redReveal from -0.1 to 0.45 inclusive.";
        var saved = new List<(C3LightningReviewChannel channel, bool active, MaterialPropertyBlock block)>();
        string label = C3LightningReviewCapture.Unique("VISUAL_FIXTURE_" + fields[0]);
        try
        {
            foreach (var channel in channels)
            {
                var previous = new MaterialPropertyBlock(); channel.renderer.GetPropertyBlock(previous);
                saved.Add((channel, channel.renderer.gameObject.activeSelf, previous));
                var temporary = new MaterialPropertyBlock(); channel.renderer.GetPropertyBlock(temporary);
                temporary.SetFloat("_Reveal", channel.name == "Red" ? reveal : channel.fullReveal);
                temporary.SetFloat("_EdgeIntensity", 0);
                temporary.SetFloat("_UseSpatialReveal", 1);
                temporary.SetVector("_OriginWorld", channel.anchor.position);
                var material = channel.renderer.sharedMaterial;
                foreach (string tint in new[] { "_Tint", "_Color", "_BaseColor" })
                    if (material.HasProperty(tint))
                    { var color = material.GetColor(tint); color.a = channel.settledAlpha; temporary.SetColor(tint, color); break; }
                channel.renderer.SetPropertyBlock(temporary);
                channel.renderer.gameObject.SetActive(true);
            }
            return C3LightningReviewCapture.Capture(portal, channels, label,
                "VISUAL FIXTURE ONLY: three temporary crack MPBs/activeSelf values. Red reveal=" + reveal.ToString("F4", CultureInfo.InvariantCulture)
                + ". No progression, lights, sprite colours, source materials or scene saves. MPBs/activeSelf restored synchronously in finally.");
        }
        finally
        {
            foreach (var item in saved)
                if (item.channel.renderer)
                {
                    item.channel.renderer.SetPropertyBlock(item.block);
                    item.channel.renderer.gameObject.SetActive(item.active);
                }
        }
    }

    public static string C3LightningWatch(string args)
    {
        if (!Application.isPlaying) return "REFUSED: Play Mode required";
        var existing = LightningObserver();
        if (existing) return "Already watching. " + existing.Summary;
        var portal = Object.FindFirstObjectByType<PortalProgressController>(FindObjectsInactive.Include);
        if (!portal || !portal.RedReaction) return "REFUSED: no red portal reaction";
        if (portal.Count != 0 || portal.RedReaction.Playing || portal.RedReaction.Settled)
            return "REFUSED: watcher must start at fresh 0/3 before non-fast C3QA";
        var channels = C3LightningReviewCapture.Channels(portal);
        if (channels.Length != 3 || channels.Any(c => !c.Valid)) return "REFUSED: all three channels must be bound";
        var go = new GameObject("EditorOnly_LightningReviewObserver") { hideFlags = HideFlags.DontSave, tag = "EditorOnly" };
        var observer = go.AddComponent<C3LightningReviewObserver>();
        observer.Begin(args, portal, channels);
        return "Passive lightning observer started: no grants, visibility/material overrides or gameplay calls. " + observer.Summary;
    }

    public static string C3LightningReport(string args)
    {
        var observer = LightningObserver();
        return observer ? observer.SaveReport() : "No observer; start C3LightningWatch before a fresh non-fast C3QA.";
    }
}

sealed class C3LightningReviewChannel
{
    public string name;
    public SpriteRenderer renderer;
    public Transform anchor;
    public float startReveal, fullReveal, settledAlpha, preFlash, duration, settle;
    public bool Valid => renderer && renderer.sharedMaterial && renderer.sprite && anchor;
    public Vector3 Top => renderer.transform.TransformPoint(renderer.sprite.bounds.center + Vector3.up * renderer.sprite.bounds.extents.y);
    public Vector3 Bottom => renderer.transform.TransformPoint(renderer.sprite.bounds.center - Vector3.up * renderer.sprite.bounds.extents.y);
}

static class C3LightningReviewCapture
{
    internal static string Root => System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "AuditBackups", "20261011-Portal-LightningReview"));
    internal static string Safe(string value) => new string((value ?? "").Select(c => System.IO.Path.GetInvalidFileNameChars().Contains(c) || char.IsWhiteSpace(c) ? '_' : c).ToArray());
    internal static string Unique(string prefix) => Safe(string.IsNullOrWhiteSpace(prefix) ? "lightning" : prefix) + "_"
        + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture) + "_" + Guid.NewGuid().ToString("N").Substring(0, 8);
    internal static string Hierarchy(Transform t) => !t ? "MISSING" : (t.parent ? Hierarchy(t.parent) + "/" : "") + t.name;
    internal static string V(Vector3 v) => v.ToString("F5");
    internal static C3LightningReviewChannel[] Channels(PortalProgressController portal)
    {
        var result = new List<C3LightningReviewChannel>();
        foreach (var pair in new (string name, Object component)[] { ("Blue", portal), ("Purple", portal.PurpleReaction), ("Red", portal.RedReaction) })
        {
            if (!pair.component) continue;
            var so = new SerializedObject(pair.component); bool blue = pair.name == "Blue";
            result.Add(new C3LightningReviewChannel
            {
                name = pair.name,
                renderer = so.FindProperty(blue ? "blueCrackRenderer" : "crackRenderer").objectReferenceValue as SpriteRenderer,
                anchor = so.FindProperty(blue ? "blueVfxAnchor" : "vfxAnchor").objectReferenceValue as Transform,
                startReveal = so.FindProperty("startReveal").floatValue, fullReveal = so.FindProperty("fullReveal").floatValue,
                settledAlpha = so.FindProperty("settledAlpha").floatValue, preFlash = so.FindProperty("preFlashDuration").floatValue,
                duration = so.FindProperty("crackRevealDuration").floatValue, settle = so.FindProperty("settleDuration").floatValue
            });
        }
        return result.ToArray();
    }

    internal static string State(PortalProgressController portal) => "UTC=" + DateTime.UtcNow.ToString("o") + " frame=" + Time.frameCount
        + " time=" + Time.time.ToString("F4") + " play=" + Application.isPlaying + " count=" + portal.Count + " mask=" + portal.RegisteredMask
        + " active=" + portal.IsActive + " activePortalVisible=" + portal.ActivePortalVisible + " blueVisible=" + portal.CrackVisible
        + " purpleVisible=" + portal.PurpleCrackVisible + " purpleSettled=" + portal.PurpleSettled + " redVisible=" + portal.RedCrackVisible
        + " redPlaying=" + (portal.RedReaction && portal.RedReaction.Playing) + " redSettled=" + portal.RedSettled
        + " redReveal=" + (portal.RedReaction ? portal.RedReaction.CurrentReveal.ToString("F5") : "MISSING");

    internal static string Inspect(PortalProgressController portal, C3LightningReviewChannel[] channels)
    {
        var result = new StringBuilder("READ-ONLY LIGHTNING INSPECTION\n" + State(portal) + "\n");
        result.AppendLine("ColourSpace=" + QualitySettings.activeColorSpace + "; render-pipeline=" + GraphicsSettings.currentRenderPipeline);
        foreach (var channel in channels)
        {
            result.AppendLine("CHANNEL " + channel.name + " valid=" + channel.Valid + " start=" + channel.startReveal + " full=" + channel.fullReveal
                + " alpha=" + channel.settledAlpha + " preFlash=" + channel.preFlash + " revealSeconds=" + channel.duration + " settleSeconds=" + channel.settle);
            if (!channel.Valid) continue;
            var renderer = channel.renderer; var material = renderer.sharedMaterial; var sprite = renderer.sprite;
            result.AppendLine(" object=" + Hierarchy(renderer.transform) + " activeSelf=" + renderer.gameObject.activeSelf + " hierarchy=" + renderer.gameObject.activeInHierarchy + " enabled=" + renderer.enabled);
            result.AppendLine(" localPosition=" + V(renderer.transform.localPosition) + " localEuler=" + V(renderer.transform.localEulerAngles)
                + " localScale=" + V(renderer.transform.localScale) + " world=" + V(renderer.transform.position) + " lossy=" + V(renderer.transform.lossyScale));
            result.AppendLine(" sprite=" + sprite.name + " asset=" + AssetDatabase.GetAssetPath(sprite) + " ppu=" + sprite.pixelsPerUnit + " rect=" + sprite.rect + " bounds=" + sprite.bounds);
            result.AppendLine(" texture=" + sprite.texture.name + " asset=" + AssetDatabase.GetAssetPath(sprite.texture) + " resolution=" + sprite.texture.width + "x" + sprite.texture.height);
            result.AppendLine(" rendererColor=" + renderer.color + " sorting=" + renderer.sortingOrder + " bounds=" + renderer.bounds);
            result.AppendLine(" spriteGeometricTop=" + V(channel.Top) + " spriteGeometricBottom=" + V(channel.Bottom)
                + " anchor=" + Hierarchy(channel.anchor) + " anchorPosition=" + V(channel.anchor.position));
            result.AppendLine(" NOTE: sprite geometry endpoints are not a measurement of opaque lightning pixels.");
            result.AppendLine(" material=" + material.name + " asset=" + AssetDatabase.GetAssetPath(material) + " shader=" + material.shader.name
                + " supported=" + material.shader.isSupported + " shaderError=" + ShaderUtil.ShaderHasError(material.shader) + " renderQueue=" + material.renderQueue);
            result.AppendLine(MaterialSignature(material, false));
            var mpb = new MaterialPropertyBlock(); renderer.GetPropertyBlock(mpb);
            result.AppendLine(" MPB empty=" + mpb.isEmpty + " _Reveal=" + mpb.GetFloat("_Reveal") + " _Color=" + mpb.GetColor("_Color")
                + " _Tint=" + mpb.GetColor("_Tint") + " _OriginWorld=" + mpb.GetVector("_OriginWorld"));
            result.AppendLine(" Shader source stereo macros=" + StereoSource(material.shader));
        }
        return result.ToString();
    }

    internal static string MaterialSignature(Material material, bool staticOnly)
    {
        if (!material || !material.shader) return "MISSING";
        var result = new StringBuilder(" shader=" + material.shader.name + " queue=" + material.renderQueue + " keywords=" + string.Join(",", material.shaderKeywords));
        var dynamic = new HashSet<string> { "_Reveal", "_EdgeIntensity", "_Tint", "_Color", "_BaseColor", "_OriginWorld", "_UseSpatialReveal" };
        var shader = material.shader;
        for (int i = 0; i < shader.GetPropertyCount(); i++)
        {
            string property = shader.GetPropertyName(i);
            if (staticOnly && dynamic.Contains(property)) continue;
            result.Append("\n  " + property + "=");
            switch (shader.GetPropertyType(i))
            {
                case ShaderPropertyType.Color: result.Append(material.GetColor(property).ToString("F6")); break;
                case ShaderPropertyType.Vector: result.Append(material.GetVector(property).ToString("F6")); break;
                case ShaderPropertyType.Texture:
                    var texture = material.GetTexture(property);
                    result.Append(texture ? texture.name + " #" + texture.GetInstanceID() + " " + AssetDatabase.GetAssetPath(texture) : "NULL");
                    result.Append(" scale=" + material.GetTextureScale(property).ToString("F6") + " offset=" + material.GetTextureOffset(property).ToString("F6")); break;
                default: result.Append(material.GetFloat(property).ToString("R", CultureInfo.InvariantCulture)); break;
            }
        }
        return result.ToString();
    }

    internal static bool StereoSource(Shader shader)
    {
        string source = shader ? AssetDatabase.GetAssetPath(shader) : null;
        if (string.IsNullOrEmpty(source) || !File.Exists(source) || System.IO.Path.GetExtension(source) != ".shader") return false;
        string text = File.ReadAllText(source);
        return text.Contains("UNITY_VERTEX_INPUT_INSTANCE_ID") && text.Contains("UNITY_SETUP_INSTANCE_ID")
            && text.Contains("UNITY_VERTEX_OUTPUT_STEREO") && text.Contains("UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO")
            && text.Contains("UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX") && text.Contains("multi_compile_instancing");
    }

    internal static string Capture(PortalProgressController portal, C3LightningReviewChannel[] channels, string label, string note)
    {
        string context = Shot(channels, label + "_context", false), close = Shot(channels, label + "_close", true);
        string metadata = System.IO.Path.Combine(Root, "Outputs", label + ".txt");
        File.WriteAllText(metadata, note + "\n" + State(portal) + "\n"
            + "Separate 1920x1080 perspective cameras with current scene lights. Project-default sRGB target/readback; no extra gamma transform. Not an XR/headset validation.\n"
            + context + "\n" + close + "\n" + Inspect(portal, channels));
        return "saved " + context + "\nsaved " + close + "\n" + metadata + "\n" + note;
    }

    static string Shot(C3LightningReviewChannel[] channels, string label, bool close)
    {
        const int width = 1920, height = 1080;
        var red = channels.First(c => c.name == "Red").renderer;
        var bounds = new Bounds(red.transform.TransformPoint(red.sprite.bounds.center), Vector3.zero);
        foreach (var c in channels)
        {
            var b = c.renderer.sprite.bounds;
            for (int x = -1; x <= 1; x += 2)
                for (int y = -1; y <= 1; y += 2)
                    bounds.Encapsulate(c.renderer.transform.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3(x, y, 0))));
        }
        // The established player side of this frame is world +Z. Orient the sprite normal to that side.
        var normal = red.transform.forward.normalized;
        if (Vector3.Dot(normal, Vector3.forward) < 0) normal = -normal;
        var up = red.transform.up.normalized;
        float fov = close ? 42f : 53f;
        float fit = Mathf.Max(bounds.size.y * .5f, bounds.size.x * .5f / (width / (float)height)) / Mathf.Tan(fov * Mathf.Deg2Rad * .5f);
        float distance = Mathf.Max(1.0f, fit * (close ? 1.05f : 1.35f));
        var position = bounds.center + normal * distance;
        var go = new GameObject("EditorOnly_LightningReviewCamera") { hideFlags = HideFlags.HideAndDontSave, tag = "EditorOnly" };
        var camera = go.AddComponent<Camera>(); camera.enabled = false;
        camera.fieldOfView = fov; camera.aspect = width / (float)height; camera.nearClipPlane = .015f; camera.farClipPlane = 80; camera.allowMSAA = true;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.02f, .025f, .03f);
        camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(bounds.center - position, up));
        var previous = RenderTexture.active;
        var rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 4);
        Texture2D texture = null;
        try
        {
            camera.targetTexture = rt; camera.Render(); RenderTexture.active = rt;
            texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0); texture.Apply();
            string file = System.IO.Path.Combine(Root, "Outputs", Safe(label) + ".png");
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)); File.WriteAllBytes(file, texture.EncodeToPNG()); return file;
        }
        finally
        {
            camera.targetTexture = null; RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt);
            if (texture) Object.DestroyImmediate(texture); Object.DestroyImmediate(go);
        }
    }
}

[DefaultExecutionOrder(1100)]
sealed class C3LightningReviewObserver : MonoBehaviour
{
    sealed class Baseline
    {
        public C3LightningReviewChannel channel;
        public Material material; public Sprite sprite; public Transform parent;
        public Vector3 localPosition, localScale, top, bottom; public Quaternion localRotation;
        public string staticSignature;
    }
    readonly StringBuilder notes = new StringBuilder();
    readonly HashSet<string> passed = new HashSet<string>(), failed = new HashSet<string>(), coverage = new HashSet<string>(), captured = new HashSet<string>();
    PortalProgressController portal; C3LightningReviewChannel[] channels; Baseline[] baselines;
    string label; int observations, previousCount = -1; float nextCheck; bool complete;
    public string Summary => "pass=" + passed.Count + " fail=" + failed.Count + " captures=" + captured.Count + " observations=" + observations + " complete=" + complete + " run=" + label;

    public void Begin(string requested, PortalProgressController source, C3LightningReviewChannel[] bound)
    {
        portal = source; channels = bound; label = C3LightningReviewCapture.Unique(requested);
        baselines = channels.Select(c => new Baseline
        {
            channel = c, material = c.renderer.sharedMaterial, sprite = c.renderer.sprite, parent = c.renderer.transform.parent,
            localPosition = c.renderer.transform.localPosition, localScale = c.renderer.transform.localScale, localRotation = c.renderer.transform.localRotation,
            top = c.Top, bottom = c.Bottom, staticSignature = C3LightningReviewCapture.MaterialSignature(c.renderer.sharedMaterial, true)
        }).ToArray();
        notes.AppendLine("PASSIVE GAMEPLAY REVIEW; started at fresh 0/3. Does not register/arm/grant shards, move objects, change rendering or activate portal.");
        notes.AppendLine("Blue/purple immutability means baseline runtime material identity, shader/static properties/texture, sprite and local pose. Expected reveal/tint/origin/alpha pulses are deliberately excluded.");
        notes.AppendLine("Synchronous still renders may slow the Editor; timestamps are actual samples, not frame-time or headset measurements.");
        notes.AppendLine(C3LightningReviewCapture.Inspect(portal, channels));
        foreach (var c in channels)
        {
            var shader = c.renderer.sharedMaterial.shader;
            Check("shader supported " + c.name, shader && shader.isSupported && !ShaderUtil.ShaderHasError(shader), c.name + " shader supported and no import errors.");
        }
        Check("red stereo source", C3LightningReviewCapture.StereoSource(channels.Last().renderer.sharedMaterial.shader), "Red shader has stereo instance/view-index plumbing (source check only, not headset certification).");
        SaveReport();
    }

    void LateUpdate()
    {
        if (!portal || string.IsNullOrEmpty(label) || complete) return;
        observations++;
        if (previousCount != portal.Count)
        {
            previousCount = portal.Count; coverage.Add("count " + portal.Count); notes.AppendLine(C3LightningReviewCapture.State(portal));
        }
        if (Time.unscaledTime >= nextCheck)
        { nextCheck = Time.unscaledTime + .10f; Validate(); }
        var red = portal.RedReaction;
        if (!red) return;
        if (red.Playing)
        {
            coverage.Add("red playing");
            var channel = channels.Last(); float fraction = Mathf.InverseLerp(channel.startReveal, channel.fullReveal, red.CurrentReveal);
            foreach (float threshold in new[] { .25f, .50f, .75f })
                if (fraction >= threshold) Capture("growth_" + Mathf.RoundToInt(threshold * 100).ToString("00"),
                    "Natural red reveal sample: requested threshold=" + threshold.ToString("F2") + " actual fraction=" + fraction.ToString("F5"));
        }
        if (portal.Count == 3 && portal.RedSettled)
        {
            coverage.Add("settled 3/3"); Validate();
            Capture("settled_3of3", "Natural red reaction settled at 3/3; no automatic portal activation.");
            complete = true; SaveReport();
        }
    }

    void Validate()
    {
        Check("no automatic portal activation", !portal.IsActive && !portal.ActivePortalVisible, "Portal remains inactive during delivery and red reveal until a later explicit player activation feature.");
        if (portal.Count < 3)
        {
            coverage.Add("red hidden below3");
            Check("red hidden at " + portal.Count, !portal.RedRegistered && !portal.RedCrackVisible,
                "Red renderer object hidden and red unregistered at count=" + portal.Count + ".");
            Check("red start below3 " + portal.Count, Mathf.Abs(portal.RedReaction.CurrentReveal - channels.Last().startReveal) < .0001f,
                "Red reveal is still at its initial endpoint below3.");
        }
        foreach (var saved in baselines)
        {
            var c = saved.channel; var r = c.renderer;
            Check("binding " + c.name, c.Valid && r.sprite == saved.sprite && r.sharedMaterial == saved.material, c.name + " runtime material/sprite identity unchanged.");
            if (!c.Valid) continue;
            Check("local pose " + c.name, r.transform.parent == saved.parent && Vector3.Distance(r.transform.localPosition, saved.localPosition) < .00001f
                && Quaternion.Angle(r.transform.localRotation, saved.localRotation) < .001f && Vector3.Distance(r.transform.localScale, saved.localScale) < .00001f,
                c.name + " local transform unchanged from fresh watcher baseline.");
            Check("static material " + c.name, C3LightningReviewCapture.MaterialSignature(r.sharedMaterial, true) == saved.staticSignature,
                c.name + " shader, texture and non-animated material properties unchanged.");
            if (c.name == "Red")
            {
                Check("red geometry finite", Finite(c.Top) && Finite(c.Bottom) && Vector3.Distance(c.Top, c.Bottom) > .5f,
                    "Red sprite geometric endpoints finite and full-height, top=" + C3LightningReviewCapture.V(c.Top) + " bottom=" + C3LightningReviewCapture.V(c.Bottom));
                Check("red reveal envelope", !float.IsNaN(portal.RedReaction.CurrentReveal) && portal.RedReaction.CurrentReveal >= c.startReveal - .0001f
                    && portal.RedReaction.CurrentReveal <= c.fullReveal + .0001f, "Red reveal stays in configured start/full range.");
                if (portal.RedSettled) Check("red settled endpoint", Mathf.Abs(portal.RedReaction.CurrentReveal - c.fullReveal) < .0001f && portal.RedCrackVisible,
                    "Red settled reveal reaches the configured full endpoint and crack remains visible.");
            }
        }
    }

    static bool Finite(Vector3 v) => !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsNaN(v.z)
        && !float.IsInfinity(v.x) && !float.IsInfinity(v.y) && !float.IsInfinity(v.z);
    void Check(string key, bool ok, string description)
    {
        var target = ok ? passed : failed;
        if (target.Add(key)) notes.AppendLine((ok ? "PASS " : "FAIL ") + key + ": " + description);
    }
    void Capture(string key, string detail)
    {
        if (captured.Contains(key) || channels.Any(c => !c.Valid || !c.renderer.gameObject.activeInHierarchy)) return;
        captured.Add(key); coverage.Add("capture " + key);
        notes.AppendLine(C3LightningReviewCapture.Capture(portal, channels, label + "_" + key, detail));
    }
    public string SaveReport()
    {
        string[] needed = { "count 0", "count 1", "count 2", "count 3", "red hidden below3", "red playing", "settled 3/3",
            "capture growth_25", "capture growth_50", "capture growth_75", "capture settled_3of3" };
        var missing = needed.Where(s => !coverage.Contains(s)).ToArray();
        string file = System.IO.Path.Combine(C3LightningReviewCapture.Root, "QA", label + "_passive.txt");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file));
        File.WriteAllText(file, "LIGHTNING REVIEW\n" + Summary + "\ncoverage=" + (needed.Length - missing.Length) + "/" + needed.Length
            + "\n" + (missing.Length == 0 ? "All requested categories observed." : "NOT OBSERVED: " + string.Join("; ", missing))
            + "\n" + notes + (portal ? "\nFINAL " + C3LightningReviewCapture.State(portal) : "\nPortal unavailable"));
        return Summary + " coverage=" + (needed.Length - missing.Length) + "/" + needed.Length + "\n" + file;
    }
}
#endif
