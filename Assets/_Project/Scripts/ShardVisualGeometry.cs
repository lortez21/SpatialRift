using System;
using System.Linq;
using UnityEngine;

/// <summary>Physical mesh geometry is the single size/centre source; roots, sockets and colliders are never edited.</summary>
public static class ShardVisualGeometry
{
    public static bool MatchHologram(GameObject hologram, GameObject physical)
    {
        if (!hologram || !physical) return false;
        var sources = physical.GetComponentsInChildren<MeshFilter>(true);
        var targets = hologram.GetComponentsInChildren<MeshFilter>(true);
        // The authored variants have identical mesh-child names. Validate everything before writing.
        if (sources.Length == 0 || targets.Length != sources.Length ||
            sources.Any(s => s.transform.parent != physical.transform || !s.sharedMesh) ||
            targets.Any(t => t.transform.parent != hologram.transform || sources.Count(s => s.name == t.name) != 1))
            throw new InvalidOperationException("Shard variants need matching direct mesh children for safe geometry synchronization.");
        hologram.transform.SetPositionAndRotation(physical.transform.position, physical.transform.rotation);
        hologram.transform.localScale = physical.transform.localScale;
        foreach (var target in targets)
        {
            var source = sources.Single(s => s.name == target.name);
            target.sharedMesh = source.sharedMesh;
            target.transform.localPosition = source.transform.localPosition;
            target.transform.localRotation = source.transform.localRotation;
            target.transform.localScale = source.transform.localScale;
            target.gameObject.SetActive(source.gameObject.activeSelf);
        }
        return true;
    }
    public static Bounds VisibleBounds(GameObject root)
    {
        bool first = true; Bounds bounds = default;
        foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!filter.sharedMesh || !VisibleWithin(filter.transform, root.transform)) continue;
            var renderer = filter.GetComponent<MeshRenderer>(); if (!renderer || !renderer.enabled) continue;
            var b = filter.sharedMesh.bounds;
            for (int x=-1;x<=1;x+=2)for(int y=-1;y<=1;y+=2)for(int z=-1;z<=1;z+=2)
            {
                var p=filter.transform.TransformPoint(b.center+Vector3.Scale(b.extents,new Vector3(x,y,z)));
                if(first){bounds=new Bounds(p,Vector3.zero);first=false;}else bounds.Encapsulate(p);
            }
        }
        return bounds;
    }
    static bool VisibleWithin(Transform child, Transform root)
    {
        for(var t=child;t&&t!=root;t=t.parent)if(!t.gameObject.activeSelf)return false;
        return true;
    }
    public sealed class Reveal
    {
        readonly Transform[] meshes;
        readonly Vector3[] positions,scales;
        readonly Vector3 pivot;
        public Reveal(GameObject root)
        {
            pivot=root.transform.InverseTransformPoint(VisibleBounds(root).center);
            meshes=root.GetComponentsInChildren<MeshFilter>(true).Select(m=>m.transform).ToArray();
            positions=meshes.Select(t=>t.localPosition).ToArray();scales=meshes.Select(t=>t.localScale).ToArray();
        }
        public void Set(float fraction)
        {
            fraction=Mathf.Clamp01(fraction);
            for(int i=0;i<meshes.Length;i++)
            {meshes[i].localPosition=Vector3.Lerp(pivot,positions[i],fraction);meshes[i].localScale=scales[i]*fraction;}
        }
    }
}
