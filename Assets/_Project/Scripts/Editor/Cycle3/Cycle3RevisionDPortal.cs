#if UNITY_EDITOR
using System;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Scoped, reversible red-only portal and shard presentation revision.</summary>
public static class Cycle3RevisionDPortal
{
    const string AssetRoot = "Assets/_Project/Cycle3/RevisionD/Portal";
    static readonly Color Crimson = new Color(1f, .003f, .012f, 1f);

    public static string Apply()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return "REFUSED: stop Play Mode.";
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != Cycle3Stage3Setup.ScenePath) return "REFUSED: open Maingame_MR.";
        var portal = UnityEngine.Object.FindFirstObjectByType<PortalProgressController>(FindObjectsInactive.Include);
        var view = UnityEngine.Object.FindFirstObjectByType<CapsuleStateView>(FindObjectsInactive.Include);
        var shards = UnityEngine.Object.FindObjectsByType<PhaseShardSequence>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var red = shards.FirstOrDefault(s => s.Id == PortalProgressController.ShardId.Red);
        var purple = shards.FirstOrDefault(s => s.Id == PortalProgressController.ShardId.Purple);
        var surface = portal ? portal.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.name == "PortalSurface_Inactive") : null;
        var shader = Shader.Find("SpatialRift/RevisionD/RedCentralFissure");
        if (!portal || !portal.RedReaction || !surface || !view || !view.shardMarker || !red || !purple || !shader)
            return "REFUSED: missing red reaction, surface, view, red/purple shard, or fissure shader.";
        var mesh = red.GetComponentsInChildren<MeshFilter>(true);
        if (mesh.Length != 1 || !mesh[0].sharedMesh || red.GetComponents<Collider>().Length != 0)
            return "REFUSED: recenter expects the authored single child mesh and child collider.";
        EnsureFolder(AssetRoot);
        var sb = new StringBuilder("Revision D: red central fissure + coherent red shard geometry\n");

        var cracks = portal.transform.Find("PortalCracks");
        if (!cracks) return "REFUSED: no PortalCracks.";
        var old = cracks.Find("Crack_Red");
        var crackMat = MaterialAsset("M_C3D_RedCentralFissure", () => new Material(shader));
        crackMat.SetColor("_Color", Crimson);
        crackMat.SetFloat("_Reveal", -.1f);
        crackMat.SetFloat("_EdgeIntensity", 0);
        crackMat.SetFloat("_Aspect", .24f);
        crackMat.SetFloat("_CoreWidth", .0017f);
        EditorUtility.SetDirty(crackMat);
        if (old && (!old.GetComponent<SpriteRenderer>() || old.GetComponent<SpriteRenderer>().sharedMaterial != crackMat))
        {
            var archive = Child(cracks, "RevisionD_RedCrack_Archive (EditorOnly)");
            archive.gameObject.tag = "EditorOnly";
            archive.gameObject.SetActive(false);
            Undo.SetTransformParent(old, archive, "Archive previous red crack");
            old.name = "Crack_Red_PreRevisionD";
            old.gameObject.SetActive(false);
            old = null;
            sb.AppendLine("Previous red crack preserved in disabled EditorOnly archive; blue/purple untouched.");
        }
        var fissure = old ? old : Child(cracks, "Crack_Red");
        var sr = fissure.GetComponent<SpriteRenderer>();
        if (!sr) sr = Undo.AddComponent<SpriteRenderer>(fissure.gameObject);
        Undo.RecordObjects(new UnityEngine.Object[] { fissure, sr }, "Red central fissure");
        sr.sprite = FissureSprite();
        sr.sharedMaterial = crackMat;
        sr.color = Color.white;
        sr.sortingOrder = 12;
        sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        sr.receiveShadows = false;
        // Surface is a thin box. Position immediately in front of its forward face,
        // with an upper endpoint just inside the top rim and a tapered lower endpoint.
        float displayHeight = surface.bounds.size.y;
        float height = displayHeight * .92f;
        float width = height * .24f;
        Vector3 up = surface.transform.up;
        Vector3 front = surface.transform.forward;
        float halfDepth = surface.GetComponent<MeshFilter>().sharedMesh.bounds.extents.z * Mathf.Abs(surface.transform.lossyScale.z);
        fissure.SetPositionAndRotation(surface.bounds.center + up * displayHeight * .014f + front * (halfDepth + .008f), surface.transform.rotation);
        fissure.localScale = Vector3.one;
        var scale = fissure.lossyScale;
        fissure.localScale = new Vector3(width / Mathf.Abs(scale.x), height / Mathf.Abs(scale.y), 1 / Mathf.Abs(scale.z));
        fissure.gameObject.SetActive(false);

        var reaction = portal.RedReaction;
        Undo.RecordObject(reaction, "Bind red central fissure");
        var reactionSo = new SerializedObject(reaction);
        reactionSo.FindProperty("crackObject").objectReferenceValue = fissure.gameObject;
        reactionSo.FindProperty("crackRenderer").objectReferenceValue = sr;
        reactionSo.FindProperty("socketColor").colorValue = Crimson;
        reactionSo.FindProperty("flashEmissionIntensity").floatValue = 1.7f;
        reactionSo.FindProperty("settledEmissionIntensity").floatValue = .22f;
        reactionSo.FindProperty("idleEmissionBoost").floatValue = .12f;
        reactionSo.FindProperty("revealEdgeIntensity").floatValue = 2.6f;
        var socket = reactionSo.FindProperty("socketRenderer").objectReferenceValue as Renderer;
        var burst = reactionSo.FindProperty("impactBurst").objectReferenceValue as ParticleSystem;
        var oldRing = reactionSo.FindProperty("impactRing").objectReferenceValue as LineRenderer;
        if (oldRing)
        {
            Undo.RecordObject(oldRing, "Retire oversized red arrival ring");
            oldRing.enabled = false;
            reactionSo.FindProperty("impactRing").objectReferenceValue = null;
        }
        reactionSo.ApplyModifiedProperties();
        if (socket && socket.sharedMaterial)
        {
            var socketMat = MaterialAsset("M_C3D_RedSocket", () => new Material(socket.sharedMaterial));
            SetColor(socketMat, "_BaseColor", new Color(.14f, .004f, .012f));
            SetColor(socketMat, "_Color", new Color(.14f, .004f, .012f));
            SetColor(socketMat, "_EmissionColor", Crimson * .22f);
            socketMat.EnableKeyword("_EMISSION");
            socketMat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            Undo.RecordObject(socket, "Crimson top socket");
            socket.sharedMaterial = socketMat;
            EditorUtility.SetDirty(socketMat);
        }
        if (burst)
        {
            Undo.RecordObject(burst, "Crimson arrival sparks");
            var main = burst.main; main.startColor = Crimson;
            main.startSize = new ParticleSystem.MinMaxCurve(.003f, .008f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(.18f, .38f);
            main.maxParticles = 24;
        }

        // Purple is the production physical geometry reference. Uniform scale preserves
        // collider, attach and mesh proportions as a coherent rig.
        var redScale = red.transform.lossyScale;
        var purpleScale = purple.transform.lossyScale;
        float factor = Mathf.Abs(purpleScale.x / redScale.x);
        Undo.RecordObject(red.transform, "Match red shard physical scale");
        red.transform.localScale *= factor;
        var before = ShardVisualGeometry.VisibleBounds(red.gameObject);
        Vector3 centerLocal = red.transform.InverseTransformPoint(before.center);
        if (centerLocal.sqrMagnitude > .00000001f)
        {
            // All physical content is in these children, including the collider and attach.
            // Preserve references and compensate socket/approach so the final seat is unchanged.
            foreach (Transform child in red.transform)
            {
                Undo.RecordObject(child, "Center red crystal rig");
                child.localPosition -= centerLocal;
            }
            var redSo = new SerializedObject(red);
            foreach (var field in new[] { "snapPoint", "approachPoint" })
            {
                var point = redSo.FindProperty(field).objectReferenceValue as Transform;
                if (!point) continue;
                Undo.RecordObject(point, "Preserve red crystal seated geometry");
                point.position += point.rotation * Vector3.Scale(centerLocal, red.transform.lossyScale);
            }
            sb.AppendLine("Recentered red mesh + collider + attach by " + (-centerLocal).ToString("F5") + "; red socket and approach compensated.");
        }
        var physicalMat = MaterialAsset("M_C3D_RedCrystal", () => new Material(mesh[0].GetComponent<Renderer>().sharedMaterial));
        SetColor(physicalMat, "_ColorTint1", new Color(.16f, .003f, .009f));
        SetColor(physicalMat, "_ColorTint2", new Color(.72f, .012f, .033f));
        SetColor(physicalMat, "_ColorTint", Crimson);
        SetColor(physicalMat, "_EmissionColor", Crimson);
        if (physicalMat.HasProperty("_EmissionPower")) physicalMat.SetFloat("_EmissionPower", 1.2f);
        EditorUtility.SetDirty(physicalMat);
        foreach (var renderer in red.GetComponentsInChildren<MeshRenderer>(true))
        { Undo.RecordObject(renderer, "Crimson crystal material"); renderer.sharedMaterial = physicalMat; }
        var sequenceSo = new SerializedObject(red);
        sequenceSo.FindProperty("color").colorValue = Crimson;
        sequenceSo.FindProperty("emissionColor").colorValue = Crimson;
        sequenceSo.ApplyModifiedProperties();
        var flight = red.GetComponent<PhaseShardFlightVFX>();
        if (flight)
        {
            Undo.RecordObject(flight, "Crimson flight energy");
            flight.color = Crimson;
            flight.coreColor = new Color(1f, .10f, .15f);
        }

        var marker = view.shardMarker.transform;
        var markerFilter = marker.GetComponent<MeshFilter>();
        var physicalFilter = mesh[0];
        if (!markerFilter) return "REFUSED: marker MeshFilter missing after bindings.";
        Undo.RecordObjects(new UnityEngine.Object[] { marker, markerFilter, view, view.shardMarker }, "Match capsule marker to physical crystal");
        markerFilter.sharedMesh = physicalFilter.sharedMesh;
        var presenter = UnityEngine.Object.FindFirstObjectByType<CapsuleLabPresenter>(FindObjectsInactive.Include);
        float lift = presenter ? presenter.liftHeight : .07f;
        marker.SetPositionAndRotation(physicalFilter.transform.position - Vector3.up * lift, physicalFilter.transform.rotation);
        marker.localScale = Vector3.one;
        var markerParentScale = marker.lossyScale;
        var desiredScale = physicalFilter.transform.lossyScale;
        marker.localScale = new Vector3(desiredScale.x / markerParentScale.x, desiredScale.y / markerParentScale.y, desiredScale.z / markerParentScale.z);
        view.stableShardMaterial = physicalMat;
        var unstableMat = MaterialAsset("M_C3D_RedCrystal_Unstable", () => new Material(physicalMat));
        SetColor(unstableMat, "_ColorTint1", new Color(.055f, .002f, .007f));
        SetColor(unstableMat, "_ColorTint2", new Color(.28f, .012f, .03f));
        if (unstableMat.HasProperty("_EmissionPower")) unstableMat.SetFloat("_EmissionPower", .65f);
        EditorUtility.SetDirty(unstableMat);
        view.unstableShardMaterial = unstableMat;
        view.shardMarker.sharedMaterial = unstableMat;
        EditorUtility.SetDirty(view);

        sb.AppendLine(AlignTopSocket());
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        sb.AppendLine("Fissure sprite " + width.ToString("F3") + " x " + height.ToString("F3") + " m; saturated red core, fine branches, soft halo; top-to-bottom existing reaction timing.");
        sb.AppendLine("Physical red scale matched to purple: multiplier " + factor.ToString("F5") + ".");
        var physicalBounds = ShardVisualGeometry.VisibleBounds(red.gameObject);
        var markerBounds = view.shardMarker.bounds;
        sb.AppendLine("After recenter: red center=" + physicalBounds.center.ToString("F5") + " size=" + physicalBounds.size.ToString("F5") + "; marker center=" + markerBounds.center.ToString("F5") + " size=" + markerBounds.size.ToString("F5") + ".");
        sb.AppendLine("Marker-to-physical after lift center error=" + Vector3.Distance(markerBounds.center + Vector3.up * lift, physicalBounds.center).ToString("F6") + " m; bounds size error=" + (markerBounds.size - physicalBounds.size).magnitude.ToString("F6") + " m.");
        sb.AppendLine("Purple world bounds size=" + ShardVisualGeometry.VisibleBounds(purple.gameObject).size.ToString("F5") + "; geometry/scale retained from same authored shard.");
        sb.AppendLine("Scene marked dirty; caller decides when to save after review.");
        return sb.ToString();
    }

    /// <summary>Centers the recentered red crystal on the socket face, preserving its seated depth.</summary>
    public static string AlignTopSocket()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return "REFUSED: stop Play Mode for socket alignment.";
        var portal = UnityEngine.Object.FindFirstObjectByType<PortalProgressController>(FindObjectsInactive.Include);
        var red = UnityEngine.Object.FindObjectsByType<PhaseShardSequence>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(s => s.Id == PortalProgressController.ShardId.Red);
        var seat = portal && portal.RedReaction ? portal.RedReaction.transform.Find("Seat") : null;
        if (!red || !seat) return "REFUSED: red shard or top socket Seat missing.";
        var so = new SerializedObject(red);
        var snap = so.FindProperty("snapPoint").objectReferenceValue as Transform;
        var approach = so.FindProperty("approachPoint").objectReferenceValue as Transform;
        if (!snap || !approach) return "REFUSED: red snap/approach missing.";
        Vector3 geometryCenter = red.transform.InverseTransformPoint(ShardVisualGeometry.VisibleBounds(red.gameObject).center);
        if (geometryCenter.magnitude > .0001f) return "REFUSED: center the red crystal rig before socket alignment.";
        Vector3 before = seat.InverseTransformPoint(snap.position);
        Vector3 centered = new Vector3(0, 0, before.z);
        Vector3 delta = seat.TransformPoint(centered) - snap.position;
        if (delta.sqrMagnitude > .0000000001f)
        {
            Undo.RecordObjects(new UnityEngine.Object[] { snap, approach }, "Center red crystal in top socket");
            snap.position += delta;
            approach.position += delta;
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }
        Vector3 after = seat.InverseTransformPoint(snap.position);
        return "Red socket center (Seat-local) " + before.ToString("F6") + " -> " + after.ToString("F6")
            + "; plane X/Y centered, depth unchanged (error " + Mathf.Abs(after.z - before.z).ToString("F7")
            + "); red approach shifted by same " + delta.ToString("F6") + ".";
    }

    static void SetColor(Material material, string name, Color color) { if (material.HasProperty(name)) material.SetColor(name, color); }
    static Material MaterialAsset(string name, Func<Material> create)
    {
        string path = AssetRoot + "/" + name + ".mat";
        var result = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (result) return result;
        result = create(); result.name = name;
        AssetDatabase.CreateAsset(result, path);
        return result;
    }
    static Sprite FissureSprite()
    {
        string path = AssetRoot + "/RedFissure_UnitSprite.asset";
        var result = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (result) return result;
        string texturePath = AssetRoot + "/RedFissure_UnitTexture.asset";
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
        if (!texture)
        {
            texture = new Texture2D(4, 4, TextureFormat.RGBA32, false) { name = "RedFissure_UnitTexture", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels(Enumerable.Repeat(Color.white, 16).ToArray()); texture.Apply();
            AssetDatabase.CreateAsset(texture, texturePath);
        }
        result = Sprite.Create(texture, new Rect(0, 0, 4, 4), new Vector2(.5f, .5f), 4, 0, SpriteMeshType.FullRect);
        result.name = "RedFissure_UnitSprite";
        AssetDatabase.CreateAsset(result, path);
        return result;
    }
    static Transform Child(Transform parent, string name)
    {
        var child = parent.Cast<Transform>().FirstOrDefault(t => t.name == name);
        if (child) return child;
        var go = new GameObject(name); Undo.RegisterCreatedObjectUndo(go, "Create revision D portal visual");
        go.transform.SetParent(parent, false); return go.transform;
    }
    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int split = path.LastIndexOf('/');
        EnsureFolder(path.Substring(0, split));
        AssetDatabase.CreateFolder(path.Substring(0, split), path.Substring(split + 1));
    }

    public static string Inspect()
    {
        var sb = new StringBuilder("Revision D red portal / shard inspection\n");
        foreach (var s in UnityEngine.Object.FindObjectsByType<PhaseShardSequence>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            sb.AppendLine("SHARD " + s.Id + " " + Pose(s.transform));
            sb.AppendLine("  visible " + ShardVisualGeometry.VisibleBounds(s.gameObject));
            foreach (var m in s.GetComponentsInChildren<MeshFilter>(true))
                sb.AppendLine("  MESH " + Pose(m.transform) + " mesh=" + (m.sharedMesh ? m.sharedMesh.name + " " + m.sharedMesh.bounds : "null"));
        }
        foreach (var s in UnityEngine.Object.FindObjectsByType<BlueShardGrabSequence>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            sb.AppendLine("BLUE " + Pose(s.transform) + " visible " + ShardVisualGeometry.VisibleBounds(s.gameObject));
        var portal = UnityEngine.Object.FindFirstObjectByType<PortalProgressController>(FindObjectsInactive.Include);
        if (portal)
            foreach (var t in portal.GetComponentsInChildren<Transform>(true))
                if (t.name.Contains("Crack") || t.name.Contains("Surface") || t.name.Contains("Top") || t.name == "Seat" || t.name == "VFXAnchor")
                {
                    sb.AppendLine("PORTAL " + Pose(t));
                    var m = t.GetComponent<MeshFilter>(); var r = t.GetComponent<Renderer>();
                    if (m && m.sharedMesh) sb.AppendLine("  mesh " + m.sharedMesh.bounds);
                    if (r) sb.AppendLine("  renderer " + r.bounds + " material " + (r.sharedMaterial ? r.sharedMaterial.name : "null"));
                }
        var view = UnityEngine.Object.FindFirstObjectByType<CapsuleStateView>(FindObjectsInactive.Include);
        if (view && view.shardMarker) sb.AppendLine("MARKER " + Pose(view.shardMarker.transform) + " " + view.shardMarker.bounds);
        return sb.ToString();
    }

    static string Pose(Transform t) => t.name + " world=" + t.position.ToString("F4") + " euler=" + t.eulerAngles.ToString("F2") + " local=" + t.localPosition.ToString("F4") + " scale=" + t.localScale.ToString("F5") + " lossy=" + t.lossyScale.ToString("F5");
}
#endif
