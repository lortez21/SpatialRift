#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// One-off authored scene edit. Never runs in the player and never changes the vendor FBX.
public static class HintMonitorWallMountBuilder
{
    public const string Output = "AuditBackups/20261020-HintMonitor";
    public const string AssetRoot = "Assets/_Project/HintMonitor";
    public static Transform Target() => SpatialRiftBridgeCommands.Find("LabRoot/Room_Hall/HintMonitor_Wall") ?? SpatialRiftBridgeCommands.Find("Computer_3");
    static string F(Vector3 v) => v.ToString("F6");

    public static string Inspect()
    {
        var t = Target(); if (!t) return "No Computer_3";
        var m = t.GetComponent<MeshFilter>().sharedMesh;
        var vertices = m.vertices; var roots = WeldedRoots(m);
        var sb = new StringBuilder();
        sb.AppendLine("scene=" + t.gameObject.scene.path + " dirty=" + t.gameObject.scene.isDirty);
        sb.AppendLine("target=" + SpatialRiftBridgeCommands.Path(t) + " world=" + F(t.position) + " scale=" + F(t.lossyScale));
        for (int s = 0; s < m.subMeshCount; s++)
        {
            var tris = m.GetTriangles(s);
            foreach (var group in tris.GroupBy(i => roots[i]).OrderBy(g => g.Key))
            {
                var b = new Bounds(vertices[group.First()], Vector3.zero);
                foreach (int i in group) b.Encapsulate(vertices[i]);
                sb.AppendLine($"sub={s} component={group.Key} triangles={group.Count()/3} min={F(b.min)} max={F(b.max)}");
            }
        }
        Physics.SyncTransforms();
        var origin = t.TransformPoint(new Vector3(0, .39375f, .15f));
        foreach (var hit in Physics.RaycastAll(origin, -t.forward, 3, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
            if (!hit.transform.IsChildOf(t)) sb.AppendLine("WALL RAY " + SpatialRiftBridgeCommands.Path(hit.transform) + " hit=" + F(hit.point) + " normal=" + F(hit.normal) + " distance=" + hit.distance);
        foreach (var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            var b = mr.bounds;
            if (SpatialRiftBridgeCommands.Path(mr.transform).Contains("RH_Walls") && b.min.z < 1.3f && b.max.z > .7f && b.min.y < 2.3f && b.max.y > 1.8f)
                sb.AppendLine("WALL " + SpatialRiftBridgeCommands.Path(mr.transform) + " min=" + F(b.min) + " max=" + F(b.max));
        }
        var wall = SpatialRiftBridgeCommands.Find("LabRoot/Room_Hall/RH_Walls/Pf_Wall (8)");
        if(wall && MeshRay(wall.GetComponent<MeshFilter>(), new Ray(origin, Vector3.right), out var point))
            sb.AppendLine("EXACT WALL SURFACE " + F(point));
        Directory.CreateDirectory(Output); File.WriteAllText(Output + "/inspect_before.txt", sb.ToString()); return sb.ToString();
    }

    static bool MeshRay(MeshFilter filter, Ray ray, out Vector3 point)
    {
        point=default;return filter && filter.sharedMesh && MeshRay(filter.sharedMesh,filter.transform.localToWorldMatrix,ray,out point);
    }
    static bool MeshRay(Mesh mesh,Matrix4x4 matrix,Ray ray,out Vector3 point)
    {
        point=default;var v=mesh.vertices; var tri=mesh.triangles; float closest=float.PositiveInfinity;
        for(int i=0;i<tri.Length;i+=3)
        {
            var a=matrix.MultiplyPoint3x4(v[tri[i]]); var b=matrix.MultiplyPoint3x4(v[tri[i+1]]); var c=matrix.MultiplyPoint3x4(v[tri[i+2]]);
            var e1=b-a; var e2=c-a; var p=Vector3.Cross(ray.direction,e2); float det=Vector3.Dot(e1,p);
            if(Mathf.Abs(det)<.0000001f)continue;
            float inv=1/det; var s=ray.origin-a; float u=Vector3.Dot(s,p)*inv; if(u<0||u>1)continue;
            var q=Vector3.Cross(s,e1); float vv=Vector3.Dot(ray.direction,q)*inv; if(vv<0||u+vv>1)continue;
            float d=Vector3.Dot(e2,q)*inv; if(d>=0&&d<closest)closest=d;
        }
        if(float.IsPositiveInfinity(closest))return false; point=ray.GetPoint(closest); return true;
    }

    static int[] WeldedRoots(Mesh mesh)
    {
        var v = mesh.vertices; var p = Enumerable.Range(0, v.Length).ToArray();
        int Root(int i) { while(p[i] != i) { p[i] = p[p[i]]; i = p[i]; } return i; }
        void Join(int a, int b) { a=Root(a); b=Root(b); if(a != b) p[Math.Max(a,b)]=Math.Min(a,b); }
        var lookup = new Dictionary<Vector3Int,int>();
        for (int i=0; i<v.Length; i++)
        {
            var key = Vector3Int.RoundToInt(v[i] * 100000f);
            if (lookup.TryGetValue(key, out int previous)) Join(i, previous); else lookup.Add(key,i);
        }
        for(int s=0; s<mesh.subMeshCount; s++)
        {
            var tris=mesh.GetTriangles(s);
            for(int i=0;i<tris.Length;i+=3) { Join(tris[i],tris[i+1]); Join(tris[i],tris[i+2]); }
        }
        for(int i=0;i<p.Length;i++)p[i]=Root(i); return p;
    }

    [MenuItem("Spatial Rift/Hint Monitor/Select wall monitor")]
    public static void Select()
    {
        var t=Target(); if(!t)return; Selection.activeGameObject=t.gameObject;
        var view=SceneView.lastActiveSceneView;
        if(view) { var center=t.GetComponent<Renderer>().bounds.center; view.LookAtDirect(center,Quaternion.LookRotation(-t.forward,Vector3.up),2.4f); view.orthographic=false; view.Focus(); }
    }

    public static string Build()
    {
        if(Application.isPlaying)return "REFUSED: stop Play Mode";
        if(SceneManager.GetActiveScene().path!="Assets/_Project/Scenes/Maingame_MR.unity")return "REFUSED: Maingame_MR required";
        if(SpatialRiftBridgeCommands.Find("LabRoot/Room_Hall/HintMonitor_Wall"))return "REFUSED: already built, preserve manual edits";
        var t=SpatialRiftBridgeCommands.Find("Computer_3");
        if(!t||t.parent)return "REFUSED: expected the newly placed root-level Computer_3";
        var filter=t.GetComponent<MeshFilter>(); var original=filter.sharedMesh;
        if(AssetDatabase.GetAssetPath(original)!="Assets/LAB/Meshes/Computer.fbx" || original.subMeshCount!=2) return "REFUSED: unexpected source mesh";
        var roots=WeldedRoots(original); var screenRoots=new HashSet<int>(original.GetTriangles(1).Select(i=>roots[i]));
        if(screenRoots.Count!=1)return "REFUSED: screen island not unique";
        var mesh=KeepIslands(original,roots,screenRoots);
        if(mesh.bounds.min.y<.14f||mesh.bounds.size.x<.83f||mesh.bounds.size.y<.49f)throw new InvalidOperationException("Unexpected panel-only dimensions");
        var parent=SpatialRiftBridgeCommands.Find("LabRoot/Room_Hall");
        var wall=SpatialRiftBridgeCommands.Find("LabRoot/Room_Hall/RH_Walls/Pf_Wall (8)");
        if(!parent||!wall)throw new InvalidOperationException("Missing lab/wall");
        var otherMeshes=Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include,FindObjectsSortMode.None)
            .Where(x=>!x.transform.IsChildOf(t)).ToDictionary(x=>x,x=>(mesh:x.sharedMesh,matrix:x.transform.localToWorldMatrix));
        var oldScale=t.lossyScale; var oldPosition=t.position; var oldRotation=t.rotation;
        Vector3 center=t.TransformPoint(mesh.bounds.center); center.z=wall.GetComponent<Renderer>().bounds.center.z;
        var rotation=Quaternion.Euler(0,270,0);
        var newPosition=center-rotation*Vector3.Scale(mesh.bounds.center,oldScale);
        var rearCenter=newPosition+rotation*Vector3.Scale(new Vector3(0,mesh.bounds.center.y,mesh.bounds.min.z),oldScale);
        if(!MeshRay(wall.GetComponent<MeshFilter>(),new Ray(center+Vector3.left,Vector3.right),out var wallPoint))throw new InvalidOperationException("No exact wall contact");
        if(!MeshRay(mesh,Matrix4x4.TRS(newPosition,rotation,oldScale),new Ray(wallPoint,rotation*Vector3.forward),out rearCenter))throw new InvalidOperationException("No rear surface contact");
        float depth=wallPoint.x-rearCenter.x-.004f;
        if(depth<.18f||depth>.7f)throw new InvalidOperationException("Unexpected mount depth "+depth);
        string backup=SpatialRiftBridgeCommands.SaveSceneCopy(Output+"/Before/Maingame_before_build.unity");
        if(!backup.StartsWith("copied"))throw new InvalidOperationException(backup);
        Directory.CreateDirectory(AssetRoot); AssetDatabase.Refresh();
        AssetDatabase.CreateAsset(mesh,AssetRoot+"/Monitor_PanelOnly.asset");
        var metal=Material("Mount_Gunmetal",new Color(.46f,.50f,.54f),.5f,.38f);
        var steel=Material("Mount_Steel",new Color(.34f,.38f,.41f),.85f,.55f);
        var rubber=Material("Mount_Gasket",new Color(.016f,.022f,.026f),.05f,.24f);
        var screen=new Material(Shader.Find("Universal Render Pipeline/Unlit")){name="HintMonitor_BlankScreen"};
        screen.SetColor("_BaseColor",new Color(.019f,.028f,.034f,1)); AssetDatabase.CreateAsset(screen,AssetRoot+"/HintMonitor_BlankScreen.mat");
        int undo=Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Wall-mount hint monitor"); Undo.RegisterFullObjectHierarchyUndo(t.gameObject,"Prepare wall monitor");
        if(PrefabUtility.IsPartOfPrefabInstance(t)) PrefabUtility.UnpackPrefabInstance(t.gameObject,PrefabUnpackMode.Completely,InteractionMode.UserAction);
        foreach(var component in t.GetComponents<Component>().Where(c=>c is Animator||c.GetType().Name=="ActionController").ToArray())Undo.DestroyObjectImmediate(component);
        foreach(var name in new[]{"Load_Screen","Sounds"}) { var child=t.Find(name); if(child)Undo.DestroyObjectImmediate(child.gameObject); }
        Undo.RecordObject(filter,"Separate panel"); filter.sharedMesh=mesh;
        var renderer=t.GetComponent<MeshRenderer>(); Undo.RecordObject(renderer,"Blank display");
        var mats=renderer.sharedMaterials; mats[1]=screen; renderer.sharedMaterials=mats;
        Undo.SetTransformParent(t,parent,"Include in laboratory phase transitions");
        t.name="HintMonitor_Wall"; t.SetPositionAndRotation(newPosition,rotation);
        var col=t.GetComponent<BoxCollider>(); Undo.RecordObject(col,"Fit panel collider"); col.center=mesh.bounds.center; col.size=mesh.bounds.size;
        var mount=new GameObject("WallMount_Metal").transform; Undo.RegisterCreatedObjectUndo(mount.gameObject,"Wall bracket");
        mount.SetParent(t,false); mount.SetPositionAndRotation(wallPoint,rotation);
        mount.localScale=new Vector3(1/oldScale.x,1/oldScale.y,1/oldScale.z);
        Part("01_WallGasket",mount,new Vector3(0,0,.001f),new Vector3(.34f,.42f,.008f),.003f,rubber);
        Part("02_WallPlate",mount,new Vector3(0,0,.017f),new Vector3(.31f,.39f,.026f),.009f,metal);
        Cylinder("03_BasePivot",mount,new Vector3(0,0,.073f),.052f,.18f,Vector3.up,metal,24);
        float armStart=.073f,armEnd=depth-.052f;
        Part("04_BoxSectionArm",mount,new Vector3(0,0,(armStart+armEnd)*.5f),new Vector3(.09f,.105f,armEnd-armStart),.008f,metal);
        Part("05_ArmTopInset",mount,new Vector3(0,.054f,(armStart+armEnd)*.5f),new Vector3(.045f,.004f,(armEnd-armStart)*.7f),.0015f,steel);
        Cylinder("06_ScreenTiltJoint",mount,new Vector3(0,0,armEnd),.045f,.19f,Vector3.right,metal,24);
        Part("07_ScreenAdapter",mount,new Vector3(0,0,depth-.006f),new Vector3(.30f,.32f,.020f),.008f,metal);
        Part("08_ScreenGasket",mount,new Vector3(0,0,depth+.003f),new Vector3(.25f,.27f,.006f),.002f,rubber);
        for(int ix=-1;ix<=1;ix+=2)for(int iy=-1;iy<=1;iy+=2)
        {
            Cylinder("WallBolt_"+ix+"_"+iy,mount,new Vector3(ix*.116f,iy*.155f,.034f),.012f,.010f,Vector3.forward,steel,6);
            Cylinder("AdapterBolt_"+ix+"_"+iy,mount,new Vector3(ix*.113f,iy*.123f,depth-.020f),.010f,.008f,Vector3.forward,steel,6);
        }
        Cylinder("PivotTopCap",mount,new Vector3(0,.093f,.073f),.031f,.008f,Vector3.up,steel,12);
        for(int sign=-1;sign<=1;sign+=2)Cylinder("TiltAxleCap_"+sign,mount,new Vector3(sign*.098f,0,armEnd),.030f,.008f,Vector3.right,steel,12);
        var anchor=new GameObject("ScreenSurface_Reference").transform; anchor.SetParent(t,false);
        var sv=original.vertices; var screenBounds=new Bounds(sv[original.GetTriangles(1)[0]],Vector3.zero);
        foreach(int i in original.GetTriangles(1))screenBounds.Encapsulate(sv[i]);
        anchor.localPosition=new Vector3(screenBounds.center.x,screenBounds.center.y,screenBounds.max.z+.0006f);
        var size=Vector3.Scale(mesh.bounds.size,oldScale); var usable=Vector3.Scale(screenBounds.size,oldScale);
        bool untouched=otherMeshes.All(x=>x.Key&&x.Key.sharedMesh==x.Value.mesh&&x.Key.transform.localToWorldMatrix==x.Value.matrix);
        if(!untouched)throw new InvalidOperationException("Unexpected change to another mesh");
        EditorSceneManager.MarkSceneDirty(t.gameObject.scene); AssetDatabase.SaveAssets(); EditorSceneManager.SaveScene(t.gameObject.scene);
        Undo.CollapseUndoOperations(undo); Select();
        var log=$"Panel dimensions={F(size)}; usable screen={F(usable)}\nScale preserved={F(t.lossyScale)}\nOld pose={F(oldPosition)} / {F(oldRotation.eulerAngles)}\nNew pose={F(t.position)} / {F(t.eulerAngles)}\nWall contact={F(wallPoint)}; mount depth={depth:F6}\nPanel triangles={mesh.triangles.Length/3}; original={original.triangles.Length/3}\nOther meshes/transforms unchanged={untouched} count={otherMeshes.Count}\nNo vendor mesh/material edited. No Canvas added. Old boot animations/audio and desktop base removed from this instance only.\nParent={SpatialRiftBridgeCommands.Path(t.parent)}\n";
        File.WriteAllText(Output+"/build_report.txt",log); return log;
    }

    public static string Check()
    {
        var t=SpatialRiftBridgeCommands.Find("LabRoot/Room_Hall/HintMonitor_Wall");if(!t)return "FAIL missing monitor";
        var wall=SpatialRiftBridgeCommands.Find("LabRoot/Room_Hall/RH_Walls/Pf_Wall (8)");var mf=t.GetComponent<MeshFilter>();var mesh=mf.sharedMesh;
        var mount=t.Find("WallMount_Metal");var sb=new StringBuilder();int pass=0,fail=0;
        void C(bool value,string label){if(value)pass++;else fail++;sb.AppendLine((value?"PASS ":"FAIL ")+label);}
        C(AssetDatabase.GetAssetPath(mesh)==AssetRoot+"/Monitor_PanelOnly.asset","dedicated panel mesh, not vendor FBX");
        C(mesh.triangles.Length/3==274 && mesh.bounds.min.y>.14f,"only intact display island remains (274 triangles)");
        C(Vector3.Distance(t.lossyScale,Vector3.one*2.76f)<.00001f,"user scale unchanged");
        C(Mathf.Abs(Vector3.Dot(t.forward,wall.forward)+1)<.00001f,"parallel to wall");
        C(Vector3.Angle(t.up,Vector3.up)<.001f,"no roll or tilt");
        C(Mathf.Abs(t.GetComponent<Renderer>().bounds.center.z-wall.GetComponent<Renderer>().bounds.center.z)<.00001f,"centered between wall edges");
        C(t.GetComponentsInChildren<Animator>(true).Length==0,"old animation removed");
        C(t.GetComponentsInChildren<AudioSource>(true).Length==0,"old boot audio removed");
        C(t.GetComponentsInChildren<SpriteRenderer>(true).Length==0,"old loading sprites removed");
        C(!t.Find("Load_Screen")&&!t.Find("Sounds"),"old boot hierarchies removed");
        C(t.GetComponentsInChildren<Canvas>(true).Length==0,"Canvas not started");
        C(t.IsChildOf(SpatialRiftBridgeCommands.Find("LabRoot")),"belongs to laboratory for Reality Mode/ending cleanup");
        C(t.GetComponent<BoxCollider>().size==mesh.bounds.size,"collider fits body, no invisible desktop base");
        C(t.GetComponentsInChildren<MeshRenderer>().All(r=>r.sharedMaterials.All(m=>m&&m.shader&&m.shader.isSupported)),"valid supported materials");
        C(t.GetComponentsInChildren<Transform>(true).All(x=>GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(x.gameObject)==0),"no missing scripts in monitor");
        C(FlatWallPatch(wall.GetComponent<MeshFilter>(),mount.position),"wall plate clears decorative wall ledge across its footprint");
        if(MeshRay(mf,new Ray(mount.position,t.forward),out var rear))
        {
            var gasket=mount.Find("08_ScreenGasket");
            float actual=Vector3.Dot(rear-mount.position,t.forward);
            float front=gasket.localPosition.z+.003f;
            C(Mathf.Abs(actual-front)<.012f,"mount touches actual back surface");
            sb.AppendLine("Actual back distance="+actual+"; gasket front="+front+"; offset="+(actual-front));
        }
        else C(false,"ray reaches actual panel back");
        var result=$"playing={Application.isPlaying} pass={pass} fail={fail}\n"+sb;Directory.CreateDirectory(Output);File.WriteAllText(Output+(Application.isPlaying?"/qa_play.txt":"/qa_edit.txt"),result);return result;
    }

    public static string RefitContact()
    {
        if(Application.isPlaying)return "REFUSED: edit mode only";
        var t=SpatialRiftBridgeCommands.Find("LabRoot/Room_Hall/HintMonitor_Wall");if(!t)return "missing";
        var mount=t.Find("WallMount_Metal");var gasket=mount.Find("08_ScreenGasket");
        if(!MeshRay(t.GetComponent<MeshFilter>(),new Ray(mount.position,t.forward),out var rear))return "no back surface";
        float actual=Vector3.Dot(rear-mount.position,t.forward);
        float delta=actual+.002f-(gasket.localPosition.z+.003f);
        if(Mathf.Abs(delta)<.00001f)return "already fitted";
        Undo.RegisterFullObjectHierarchyUndo(mount.gameObject,"Fit actual back panel contact");
        foreach(Transform child in mount)
        {
            if(child.name.StartsWith("06_")||child.name.StartsWith("07_")||child.name.StartsWith("08_")||child.name.StartsWith("AdapterBolt")||child.name.StartsWith("TiltAxleCap"))child.localPosition+=Vector3.forward*delta;
            if(child.name.StartsWith("04_")||child.name.StartsWith("05_"))
            {
                child.localPosition+=Vector3.forward*(delta*.5f);
                var scale=child.localScale;float oldLength=child.GetComponent<MeshFilter>().sharedMesh.bounds.size.z*scale.z;
                scale.z*=(oldLength+delta*(child.name.StartsWith("05_")?.7f:1f))/oldLength;child.localScale=scale;
            }
        }
        EditorSceneManager.MarkSceneDirty(t.gameObject.scene);EditorSceneManager.SaveScene(t.gameObject.scene);
        var note="Screen adapter refitted to actual rear plane, not overall rear bounding box: +"+delta+" m; contact distance="+actual+" m.\n";
        File.AppendAllText(Output+"/build_report.txt",note);return note;
    }

    static bool FlatWallPatch(MeshFilter wall,Vector3 center)
    {
        foreach(float dy in new[]{-.215f,0,.215f})foreach(float dz in new[]{-.175f,0,.175f})
        {
            var ray=new Ray(center+new Vector3(-1,dy,dz),Vector3.right);
            if(!MeshRay(wall,ray,out var hit)||Mathf.Abs(hit.x-center.x)>.002f)return false;
        }
        return true;
    }
    public static string FitWallPatch()
    {
        if(Application.isPlaying)return "REFUSED: edit mode only";
        var t=SpatialRiftBridgeCommands.Find("LabRoot/Room_Hall/HintMonitor_Wall");var mount=t.Find("WallMount_Metal");
        var wall=SpatialRiftBridgeCommands.Find("LabRoot/Room_Hall/RH_Walls/Pf_Wall (8)").GetComponent<MeshFilter>();
        if(FlatWallPatch(wall,mount.position))return "wall plate already on a flat patch";
        var start=mount.position;
        for(int i=1;i<=25;i++)
        {
            var candidate=start-Vector3.up*(i*.01f);
            if(!FlatWallPatch(wall,candidate))continue;
            // Keep the screen adapter on the flat upper back, clear of the vendor's lower electronics housing.
            bool panelFlat=true;float depth=-1;
            foreach(float dy in new[]{-.165f,0,.165f})foreach(float dz in new[]{-.155f,0,.155f})
            {
                if(!MeshRay(t.GetComponent<MeshFilter>(),new Ray(candidate+new Vector3(0,dy,dz),t.forward),out var hit)){panelFlat=false;continue;}
                float d=Vector3.Dot(hit-candidate,t.forward);if(depth<0)depth=d;else if(Mathf.Abs(d-depth)>.005f)panelFlat=false;
            }
            if(!panelFlat)continue;
            Undo.RecordObject(mount,"Clear wall ledge");mount.position=candidate;
            EditorSceneManager.MarkSceneDirty(t.gameObject.scene);EditorSceneManager.SaveScene(t.gameObject.scene);
            var note="Wall bracket lowered "+(i*.01f)+" m within the rear panel; screen pose unchanged. Wall plate and rear adapter both verified against flat mesh surfaces.\n";
            File.AppendAllText(Output+"/build_report.txt",note);return note+RefitContact();
        }
        return "REFUSED: no suitable flat patch within 25 cm; monitor unchanged";
    }

    static Mesh KeepIslands(Mesh source,int[] roots,HashSet<int> keep)
    {
        var sourceV=source.vertices; var used=Enumerable.Range(0,sourceV.Length).Where(i=>keep.Contains(roots[i])).ToArray();
        var map=new Dictionary<int,int>(); for(int i=0;i<used.Length;i++)map[used[i]]=i;
        var m=new Mesh{name="Monitor_PanelOnly"}; m.vertices=used.Select(i=>sourceV[i]).ToArray();
        if(source.normals.Length==sourceV.Length)m.normals=used.Select(i=>source.normals[i]).ToArray();
        if(source.tangents.Length==sourceV.Length)m.tangents=used.Select(i=>source.tangents[i]).ToArray();
        if(source.uv.Length==sourceV.Length)m.uv=used.Select(i=>source.uv[i]).ToArray();
        if(source.uv2.Length==sourceV.Length)m.uv2=used.Select(i=>source.uv2[i]).ToArray();
        if(source.colors.Length==sourceV.Length)m.colors=used.Select(i=>source.colors[i]).ToArray();
        m.subMeshCount=source.subMeshCount;
        for(int s=0;s<source.subMeshCount;s++)m.SetTriangles(source.GetTriangles(s).Where(i=>keep.Contains(roots[i])).Select(i=>map[i]).ToArray(),s);
        m.RecalculateBounds(); return m;
    }
    static Material Material(string name,Color color,float metallic,float smoothness)
    {
        var m=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=name}; m.SetColor("_BaseColor",color); m.SetFloat("_Metallic",metallic); m.SetFloat("_Smoothness",smoothness);
        AssetDatabase.CreateAsset(m,AssetRoot+"/"+name+".mat");return m;
    }
    static void Part(string name,Transform parent,Vector3 position,Vector3 size,float bevel,Material mat)
    {
        var mesh=BeveledBox(size,bevel); mesh.name=name; MeshPart(name,parent,position,Quaternion.identity,mesh,mat);
    }
    static void MeshPart(string name,Transform parent,Vector3 position,Quaternion rotation,Mesh mesh,Material mat)
    {
        AssetDatabase.CreateAsset(mesh,AssetRoot+"/"+name+".asset");
        var go=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer)); go.transform.SetParent(parent,false); go.transform.localPosition=position; go.transform.localRotation=rotation;
        go.GetComponent<MeshFilter>().sharedMesh=mesh;go.GetComponent<MeshRenderer>().sharedMaterial=mat;
    }
    static Mesh BeveledBox(Vector3 size,float bevel)
    {
        var h=size*.5f;var q=h-Vector3.one*bevel; var verts=new List<Vector3>();var tri=new List<int>();
        Vector3 V(int a,float av,int b,float bv,int c,float cv){var r=Vector3.zero;r[a]=av;r[b]=bv;r[c]=cv;return r;}
        void Face(params Vector3[] p)
        {
            var center=p.Aggregate(Vector3.zero,(a,b)=>a+b)/p.Length;
            if(Vector3.Dot(Vector3.Cross(p[1]-p[0],p[2]-p[0]),center)<0)Array.Reverse(p);
            int start=verts.Count;verts.AddRange(p);for(int i=1;i<p.Length-1;i++){tri.Add(start);tri.Add(start+i);tri.Add(start+i+1);}
        }
        for(int a=0;a<3;a++){int b=(a+1)%3,c=(a+2)%3;foreach(int s in new[]{-1,1})Face(V(a,s*h[a],b,-q[b],c,-q[c]),V(a,s*h[a],b,q[b],c,-q[c]),V(a,s*h[a],b,q[b],c,q[c]),V(a,s*h[a],b,-q[b],c,q[c]));}
        for(int a=0;a<3;a++)for(int b=a+1;b<3;b++){int c=3-a-b;foreach(int sa in new[]{-1,1})foreach(int sb in new[]{-1,1})Face(V(a,sa*h[a],b,sb*q[b],c,-q[c]),V(a,sa*q[a],b,sb*h[b],c,-q[c]),V(a,sa*q[a],b,sb*h[b],c,q[c]),V(a,sa*h[a],b,sb*q[b],c,q[c]));}
        foreach(int sx in new[]{-1,1})foreach(int sy in new[]{-1,1})foreach(int sz in new[]{-1,1})Face(new Vector3(sx*h.x,sy*q.y,sz*q.z),new Vector3(sx*q.x,sy*h.y,sz*q.z),new Vector3(sx*q.x,sy*q.y,sz*h.z));
        var m=new Mesh();m.SetVertices(verts);m.SetTriangles(tri,0);m.RecalculateNormals();m.RecalculateBounds();return m;
    }
    static void Cylinder(string name,Transform parent,Vector3 position,float radius,float height,Vector3 axis,Material mat,int sides)
    {
        var v=new List<Vector3>();var tri=new List<int>();
        void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d){int n=v.Count;v.AddRange(new[]{a,b,c,d});tri.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});}
        for(int i=0;i<sides;i++)
        {
            float a=i*Mathf.PI*2/sides,b=(i+1)*Mathf.PI*2/sides;
            Vector3 p=new Vector3(Mathf.Cos(a)*radius,0,Mathf.Sin(a)*radius),q=new Vector3(Mathf.Cos(b)*radius,0,Mathf.Sin(b)*radius),up=Vector3.up*(height*.5f);
            Quad(p-up,p+up,q+up,q-up);
            int n=v.Count;v.AddRange(new[]{up,q+up,p+up,-up,p-up,q-up});tri.AddRange(new[]{n,n+1,n+2,n+3,n+4,n+5});
        }
        var m=new Mesh{name=name};m.SetVertices(v);m.SetTriangles(tri,0);m.RecalculateNormals();m.RecalculateBounds();MeshPart(name,parent,position,Quaternion.FromToRotation(Vector3.up,axis),m,mat);
    }
}

public static partial class SpatialRiftBridgeCommands
{
    public static string HintMountInspect(string a) => HintMonitorWallMountBuilder.Inspect();
    public static string HintMountBuild(string a) => HintMonitorWallMountBuilder.Build();
    public static string HintMountSelect(string a) { HintMonitorWallMountBuilder.Select();return "Selected wall monitor"; }
    public static string HintMountCheck(string a) => HintMonitorWallMountBuilder.Check();
    public static string HintMountRefit(string a) => HintMonitorWallMountBuilder.RefitContact();
    public static string HintMountFitWall(string a) => HintMonitorWallMountBuilder.FitWallPatch();
}
#endif
