#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using TMPro;

/// <summary>Explicit authoring of owned assets and unsaved scene references only.</summary>
public static class Stage3SceneSetup
{
    const string Root="Assets/_Project/RealityMode";
    const string Visuals=Root+"/Presentation";
    public static void Apply()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Stop Play Mode first.");
        var scene=EditorSceneManager.GetActiveScene();
        if(scene.name!="ARGame_Main_MR")throw new InvalidOperationException("Unexpected scene.");
        var reality=UnityEngine.Object.FindFirstObjectByType<RealityShiftController>();
        if(!reality||!reality.network||!reality.roomUtility||!reality.puzzle||!reality.origin)throw new InvalidOperationException("Saved Stage 2 references missing.");
        EnsureFolder(Visuals);EnsureFolder(Visuals+"/Meshes");
        var font=BuildFont();
        var stroke=Material("PhaseStroke",new Color(.35f,.8f,.9f),1);
        var glass=Material("PhaseGlass",new Color(.012f,.028f,.038f,.88f),1);
        var echo=Material("PhaseLoreEcho",new Color(.1f,.14f,.16f),.42f);
        var particles=reality.network.particleMaterial;
        var panel=reality.GetComponent<MRGuidancePanel>();if(!panel)panel=Undo.AddComponent<MRGuidancePanel>(reality.gameObject);
        Undo.RecordObject(panel,"Author MR guidance panel");panel.reality=reality;panel.network=reality.network;panel.font=font;panel.lineMaterial=stroke;panel.glassMaterial=glass;
        panel.phaseAnchors=ImportSprite("MR_PhaseAnchors");panel.holdTrigger=ImportSprite("MR_HoldTrigger");panel.stabilizeCore=ImportSprite("MR_StabilizeCore");
        var lore=reality.GetComponent<ScientistLoreEchoes>();if(!lore)lore=Undo.AddComponent<ScientistLoreEchoes>(reality.gameObject);
        Undo.RecordObject(lore,"Author scientist phase echoes");lore.reality=reality;lore.network=reality.network;lore.echoMaterial=echo;lore.particleMaterial=particles;lore.sourcePrefab=BuildLore(font,stroke,glass);
        var holo=UnityEngine.Object.FindFirstObjectByType<TomographStatusHologram>();
        if(!holo)
        {
            var go=new GameObject("TomographStatusHologram");Undo.RegisterCreatedObjectUndo(go,"Author tomograph hologram");
            go.transform.SetParent(reality.dissolve.labRoot,false);holo=Undo.AddComponent<TomographStatusHologram>(go);
        }
        {
            Undo.RecordObject(holo.transform,"Position hologram beside console");
            var tomo=reality.puzzle.TomographAnimator.transform;
            var controls=tomo.GetComponentsInChildren<Transform>(true).Where(t=>t.name.StartsWith("Btn_")||t.name=="Digital").ToArray();
            foreach(var control in controls)Debug.Log($"[Stage3Setup] Control {control.name} world={control.position:F3}");
            var controlArea=controls.FirstOrDefault(t=>t.name=="Btn_Menu")??tomo;
            var renderer=controlArea.GetComponent<Renderer>();Vector3 at=renderer?renderer.bounds.center:controlArea.position;
            // Project from the console, facing the established approach side (-X).
            holo.transform.position=at+Vector3.up*.045f-Vector3.right*.22f-Vector3.forward*.22f;holo.transform.rotation=Quaternion.LookRotation(Vector3.right,Vector3.up);
        }
        Undo.RecordObject(holo,"Assign hologram presentation");holo.reality=reality;holo.puzzle=reality.puzzle;holo.font=font;holo.lineMaterial=stroke;holo.glassMaterial=glass;holo.particleMaterial=particles;
        EditorSceneManager.MarkSceneDirty(scene);Selection.activeGameObject=holo.gameObject;
        Debug.Log($"[Stage3Setup] Authored UNSAVED scene. Hologram emitter={holo.transform.position:F3}. Supplied sprites, Exo 2 Medium Italic, four-prop source prefab. No flight/settings edits.");
    }
    static void EnsureFolder(string path)
    {if(AssetDatabase.IsValidFolder(path))return;var parent=path.Substring(0,path.LastIndexOf('/'));EnsureFolder(parent);AssetDatabase.CreateFolder(parent,path.Substring(path.LastIndexOf('/')+1));}
    static Material Material(string name,Color color,float opacity)
    {
        string path=Visuals+"/"+name+".mat";var material=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!material){material=new Material(Shader.Find("SpatialRift/PhaseEcho")){name=name};material.SetColor("_BaseColor",color);material.SetFloat("_Opacity",opacity);AssetDatabase.CreateAsset(material,path);}return material;
    }
    static TMP_FontAsset BuildFont()
    {
        string path=Root+"/Fonts/Exo2MediumItalic_SDF.asset";var existing=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);if(existing&&existing.characterTable.Count>100)return existing;
        var source=AssetDatabase.LoadAssetAtPath<Font>(Root+"/Fonts/Exo2-MediumItalic.ttf");if(!source)throw new InvalidOperationException("Official Exo 2 font not imported.");
        var font=TMP_FontAsset.CreateFontAsset(source,72,9,UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,2048,2048,AtlasPopulationMode.Dynamic);
        font.name="Exo 2 Medium Italic SDF";
        if(existing)
        {
            EditorUtility.CopySerialized(font,existing);
            // TMP owns and destroys its atlas/material on OnDestroy; detach them
            // from the temporary donor before keeping them in the repaired asset.
            font.atlasTextures=Array.Empty<Texture2D>();font.material=null;
            UnityEngine.Object.DestroyImmediate(font);font=existing;font.ReadFontAssetDefinition();
        }
        else AssetDatabase.CreateAsset(font,path);
        string characters="";for(int c=32;c<=126;c++)characters+=(char)c;for(int c=0x400;c<=0x4ff;c++)characters+=(char)c;characters+="—–…«»№°×";
        // The face's own Cyrillic coverage is authoritative; all Russian text is checked explicitly.
        font.TryAddCharacters(characters,out string unavailable);
        string required="Активируйте фазовые якоря.Стабилизируйте ядро.Удерживайте X, чтобы вернуться.Калибровка недоступна.Калибровка подтверждена.Требуется настройка комнаты.Ёё—…№";
        if(!font.HasCharacters(required,out System.Collections.Generic.List<char> missing))throw new InvalidOperationException("Missing required Exo glyphs: "+new string(missing.ToArray()));
        foreach(var atlas in font.atlasTextures)if(atlas&&!AssetDatabase.Contains(atlas))AssetDatabase.AddObjectToAsset(atlas,font);
        AssetDatabase.AddObjectToAsset(font.material,font);
        font.material.SetFloat("_OutlineWidth",.035f);font.material.SetColor("_OutlineColor",new Color(.04f,.24f,.3f));font.material.SetFloat("_GlowPower",0);
        font.atlasPopulationMode=AtlasPopulationMode.Static;EditorUtility.SetDirty(font);AssetDatabase.SaveAssetIfDirty(font);return font;
    }
    static Sprite ImportSprite(string name)
    {
        string path=Root+"/Guidance/"+name+".png";var importer=(TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType=TextureImporterType.Sprite;importer.spriteImportMode=SpriteImportMode.Single;importer.alphaSource=TextureImporterAlphaSource.FromInput;importer.alphaIsTransparency=true;
        importer.sRGBTexture=true;importer.mipmapEnabled=true;importer.filterMode=FilterMode.Trilinear;importer.anisoLevel=2;importer.wrapMode=TextureWrapMode.Clamp;importer.maxTextureSize=1024;
        importer.textureCompression=TextureImporterCompression.CompressedHQ;importer.spritePixelsPerUnit=1000;importer.isReadable=false;
        var settings=importer.GetPlatformTextureSettings("Android");settings.overridden=true;settings.maxTextureSize=1024;settings.format=TextureImporterFormat.ASTC_6x6;settings.compressionQuality=100;importer.SetPlatformTextureSettings(settings);importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }
    static ScientistLorePropSet BuildLore(TMP_FontAsset font,Material line,Material glass)
    {
        string path=Visuals+"/ScientistLorePropSet.prefab";var existing=AssetDatabase.LoadAssetAtPath<ScientistLorePropSet>(path);if(existing)return existing;
        var root=new GameObject("ScientistLorePropSet");var set=root.AddComponent<ScientistLorePropSet>();
        try
        {
            set.researchBinder=CopyMeshOnly("Assets/LAB/Prefabs/Pf_Binder_Red.prefab","Red research binder",root.transform,.27f);
            set.energyFlask=CopyMeshOnly("Assets/LAB/Prefabs/Pf_Flask_01.prefab","Energy sample flask",root.transform,.23f);
            set.portalBlueprints=PhaseVisuals.Child("Portal blueprint sheets",root.transform).transform;
            var blueprint=Material("BlueprintPaper",new Color(.025f,.10f,.14f),1);
            for(int sheet=0;sheet<3;sheet++)
            {
                var page=PhaseVisuals.Plate("Original portal blueprint "+sheet,set.portalBlueprints,blueprint,.21f,.28f,.001f);page.transform.localPosition=new Vector3(sheet*.009f,sheet*.008f,sheet*.0015f);page.transform.localRotation=Quaternion.Euler(0,0,sheet*5);
                var frame=PhaseVisuals.Line("Portal frame diagram",page.transform,line,.0008f,new Vector3(-.047f,-.085f,-.001f),new Vector3(-.047f,.06f,-.001f),new Vector3(.047f,.06f,-.001f),new Vector3(.047f,-.085f,-.001f),new Vector3(-.047f,-.085f,-.001f));
                for(int i=0;i<3;i++){var socket=PhaseVisuals.Line("Schematic socket "+i,page.transform,line,.0006f);PhaseVisuals.Arc(socket,.009f,1);socket.transform.localPosition=i==0?new Vector3(-.06f,-.04f,-.002f):i==1?new Vector3(.06f,-.04f,-.002f):new Vector3(0,.078f,-.002f);}
                for(int i=0;i<5;i++)PhaseVisuals.Line("Draft annotation "+i,page.transform,line,.0004f,new Vector3(-.076f,-.108f+i*.006f,-.002f),new Vector3(-.011f+i*.008f,-.108f+i*.006f,-.002f));
            }
            set.researcherBadge=PhaseVisuals.Child("Researcher identification",root.transform).transform;
            var badge=PhaseVisuals.Plate("Research identification card",set.researcherBadge,glass,.10f,.15f,.005f);
            var head=PhaseVisuals.Line("Fictional silhouette head",badge.transform,line,.009f);PhaseVisuals.Arc(head,.012f,1);head.transform.localPosition=new Vector3(-.015f,.027f,-.002f);
            PhaseVisuals.Line("Fictional silhouette shoulders",badge.transform,line,.014f,new Vector3(-.042f,-.008f,-.002f),new Vector3(-.034f,.002f,-.002f),new Vector3(.003f,.002f,-.002f),new Vector3(.012f,-.008f,-.002f));
            var name=PhaseVisuals.Text("Damaged fictional name",badge.transform,font,"Д-р Н…",.07f,new Vector2(.085f,.018f));name.transform.localPosition=new Vector3(0,-.031f,-.003f);
            var number=PhaseVisuals.Text("Lab clearance",badge.transform,font,"№ 071",.047f,new Vector2(.085f,.014f));number.transform.localPosition=new Vector3(0,-.052f,-.003f);
            PhaseVisuals.Line("Damage across name",badge.transform,line,.004f,new Vector3(-.006f,-.038f,-.004f),new Vector3(.015f,-.027f,-.004f),new Vector3(.043f,-.036f,-.004f));
            int meshIndex=0;
            foreach(var filter in root.GetComponentsInChildren<MeshFilter>(true))
                if(filter.sharedMesh&&!AssetDatabase.Contains(filter.sharedMesh))AssetDatabase.CreateAsset(filter.sharedMesh,Visuals+"/Meshes/Lore_"+(meshIndex++)+".asset");
            set.researchBinder.localPosition=new Vector3(-.42f,0,0);set.energyFlask.localPosition=new Vector3(-.10f,0,0);set.portalBlueprints.localPosition=new Vector3(.20f,0,0);set.researcherBadge.localPosition=new Vector3(.48f,0,0);
            return PrefabUtility.SaveAsPrefabAsset(root,path).GetComponent<ScientistLorePropSet>();
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
    }
    static Transform CopyMeshOnly(string path,string name,Transform parent,float size)
    {
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);if(!prefab)throw new InvalidOperationException("Missing lab mesh source "+path);
        var copy=PhaseVisuals.Child(name,parent).transform;
        foreach(var renderer in prefab.GetComponentsInChildren<Renderer>(true))
        {
            if(!renderer.enabled||renderer is ParticleSystemRenderer)continue;
            Mesh mesh=null;
            if(renderer is SkinnedMeshRenderer skinned){mesh=new Mesh{name=name+" frozen source"};skinned.BakeMesh(mesh);}
            else {var mf=renderer.GetComponent<MeshFilter>();if(mf)mesh=mf.sharedMesh;}
            if(!mesh)continue;
            var g=PhaseVisuals.Child(renderer.name,copy);g.transform.localPosition=prefab.transform.InverseTransformPoint(renderer.transform.position);g.transform.localRotation=Quaternion.Inverse(prefab.transform.rotation)*renderer.transform.rotation;g.transform.localScale=renderer.transform.lossyScale;
            g.AddComponent<MeshFilter>().sharedMesh=mesh;g.AddComponent<MeshRenderer>().sharedMaterials=renderer.sharedMaterials;
        }
        var rs=copy.GetComponentsInChildren<Renderer>();if(rs.Length==0)throw new InvalidOperationException("No renderable lab meshes "+path);
        Bounds bounds=rs[0].bounds;foreach(var r in rs)bounds.Encapsulate(r.bounds);float extent=Mathf.Max(bounds.size.x,Mathf.Max(bounds.size.y,bounds.size.z));
        Vector3 offset=bounds.center-copy.position;foreach(Transform child in copy)child.localPosition-=offset;
        copy.localScale=Vector3.one*(size/Mathf.Max(extent,.001f));return copy;
    }
}
#endif
