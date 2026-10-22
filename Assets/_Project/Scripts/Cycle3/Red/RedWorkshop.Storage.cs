using UnityEngine;

/// <summary>
/// Physical home bays for loose parts. This is collider-free furniture only: the original item roots, grips,
/// diagnostic results, sockets and rest-parent contracts continue to own every interaction and every checkpoint.
/// </summary>
public sealed partial class RedWorkshop
{
    Transform storageRack;
    readonly Transform[] storageBays = new Transform[RedWorkshopPlacement.HomeCount];
    readonly GameObject[] storageFocus = new GameObject[RedWorkshopPlacement.HomeCount];
    readonly TMPro.TextMeshPro[] storageNames = new TMPro.TextMeshPro[RedWorkshopPlacement.HomeCount];
    int storageFocusedBay = -1;
    const float LowerStorageShelf = 1.07f, MiddleStorageShelf = 1.39f, UpperStorageShelf = 1.65f;
    static readonly Color StorageLabelColor = new Color(.91f,.94f,.96f);

    static readonly Vector2[] StoragePads =
    {
        new Vector2(.30f,.30f), new Vector2(.22f,.22f), new Vector2(.12f,.11f),
        new Vector2(.14f,.13f), new Vector2(.115f,.11f), new Vector2(.47f,.405f),
        new Vector2(.135f,.135f), new Vector2(.11f,.105f), new Vector2(.21f,.175f),
        new Vector2(.195f,.11f)
    };
    static readonly string[] StorageLabels =
    {
        "КАРКАС", "ГИРОСКОП", "КАРТРИДЖ А", "ОХЛАЖДЕНИЕ", "ДАВЛЕНИЕ",
        "КОЛЬЦО", "ОПТИКА", "КАРТРИДЖ Б", "ОБОЛОЧКА", "ШТИФТЫ"
    };

    /// <summary>Called once after the part geometry and lights are built, before the art-direction pass.</summary>
    void BuildStoragePresentation()
    {
        if (storageRack || !station || !kit) return;
        storageRack = RedShapes.Node("Service rack / physical part storage", station, Vector3.zero);
        var structure = RedShapes.Node("Rack structure", storageRack, Vector3.zero);

        // Approved narrow three-tier layout. Parts and control colliders keep their original scale.
        foreach (float x in new[] { -.535f, .535f })
        {
            Skin(structure,"Floor runner",kit.darkMetal,new Vector3(x,.02f,.47f),new Vector3(.055f,.04f,.49f),.005f);
            Skin(structure,"Rear upright",kit.metal,new Vector3(x,.93f,.695f),new Vector3(.025f,1.84f,.03f),.004f);
        }
        foreach(var tier in new[]{new Vector3(LowerStorageShelf,.26f,.24f),new Vector3(MiddleStorageShelf,.36f,.28f),new Vector3(UpperStorageShelf,.45f,.43f)})
        {
            Skin(structure,"Shelf deck",kit.darkMetal,new Vector3(0,tier.x-.012f,tier.y),new Vector3(1.06f,.024f,tier.z),.004f);
            Skin(structure,"Shelf folded front edge",kit.metal,new Vector3(0,tier.x-.018f,tier.y-tier.z*.5f),new Vector3(1.06f,.032f,.012f),.003f);
            foreach(float x in new[]{-.515f,.515f})
                Skin(structure,"Cantilever shelf arm",kit.darkMetal,new Vector3(x,tier.x-.045f,(tier.y+.695f)*.5f),new Vector3(.025f,.035f,.695f-tier.y+.03f),.003f);
        }
        Skin(structure,"Lower rack tie",kit.metal,new Vector3(0,.33f,.695f),new Vector3(1.06f,.032f,.026f),.004f);
        Batch(structure);

        for (int i = 0; i < RoamingOrder.Length; i++)
        {
            var part = RoamingOrder[i];
            var item = Item(part);
            HideFloatingHomeMarker(item);
            var home = RedWorkshopPlacement.StorageHomeLocal(i);
            var bay = RedShapes.Node("Storage bay " + (i + 1) + " / " + part, storageRack, home);
            storageBays[i] = bay;
            var manufactured = RedShapes.Node("Support cradle", bay, Vector3.zero);
            bool upperBay=part==RedPart.Frame||part==RedPart.Ring;
            bool middleBay=part==RedPart.Gyro||part==RedPart.Lens||part==RedPart.Shell||part==RedPart.Cassette;
            float shelf=upperBay?UpperStorageShelf:middleBay?MiddleStorageShelf:LowerStorageShelf;
            // Tray clearance is intentionally generous; furniture must meet the actual visible surface.
            float measuredUnderside = StorageUnderside(item);
            float underside = measuredUnderside > .0001f ? measuredUnderside : ItemHalfHeight(part);
            float supportTop = home.y - underside - .002f;
            var pad = StoragePads[i];
            BuildStorageCradle(manufactured, part, pad, shelf-home.y, supportTop-home.y);
            // Small front index, no retaining walls: hands and existing grip colliders remain unobscured.
            Skin(manufactured, "Bay index", kit.redPaint,
                new Vector3(-pad.x*.5f+.018f,shelf+.004f-home.y,-pad.y*.5f-.006f), new Vector3(.022f,.005f,.013f), .001f);
            Batch(manufactured);

            float labelWidth = part == RedPart.Frame ? .275f : part == RedPart.Ring ? .32f
                : part == RedPart.Lens ? .19f : part == RedPart.Burnt ? .195f : .205f;
            // Lower labels sit above the instruments so the cage and open lids do not hide their names.
            float labelY=upperBay?1.625f:middleBay?1.405f:1.335f;
            float labelZ=upperBay?.222f:middleBay?.205f:.125f;
            var labelRoot=RedShapes.Node("Bay identification",bay,new Vector3(0,labelY-home.y,labelZ-home.z));
            Skin(labelRoot, "Recessed label plate", kit.rubber, new Vector3(0,0,.002f), new Vector3(labelWidth,.045f,.007f), .003f);
            var label = Label(labelRoot,"Part identity",StorageLabels[i],.19f,new Vector2(labelWidth-.021f,.035f),new Vector3(.003f,0,-.003f));
            label.color = StorageLabelColor;
            label.fontStyle = TMPro.FontStyles.Bold;
            label.enableAutoSizing = true;
            label.fontSizeMin = .16f;
            label.fontSizeMax = .19f;
            storageNames[i] = label;
            var focus = RedShapes.Node("Current action / bay accent", labelRoot, Vector3.zero);
            RedShapes.Line("Active bay index",focus,kit.energy,.0026f,RedKit.RedSoft,
                new Vector3(-labelWidth*.5f+.007f,.013f,-.004f),
                new Vector3(-labelWidth*.5f+.007f,-.016f,-.004f),
                new Vector3(labelWidth*.5f-.007f,-.016f,-.004f));
            storageFocus[i] = focus.gameObject;
            storageFocus[i].SetActive(false);
            // No healthy/repairable/rejected indication here: diagnosis is still the player's discovery.
        }
    }

    /// <summary>Open, collider-free supports. Every surface stays below the original measured item underside.</summary>
    void BuildStorageCradle(Transform parent, RedPart part, Vector2 pad, float bottom, float top)
    {
        float rise = Mathf.Max(.004f,top-bottom);
        if (part == RedPart.Power || part == RedPart.Burnt || part == RedPart.Cooling || part == RedPart.Pressure)
        {
            // A turned foot follows a cartridge's round body, leaving the collars and side controls exposed.
            StorageRoundFoot(parent,bottom,top,.086f,.048f);
            return;
        }
        if (part == RedPart.Gyro || part == RedPart.Lens)
        {
            StorageRoundFoot(parent,bottom,top,part == RedPart.Gyro ? .195f : .112f,
                part == RedPart.Gyro ? .052f : .028f);
            return;
        }
        if (part == RedPart.Shell)
        {
            // Two small rubber shoes support the hinge plate; no box surrounds the split shell or its latches.
            float cap = Mathf.Min(.004f,rise*.35f);
            foreach (float x in new[] { -.025f,.025f })
            {
                Skin(parent,"Shell saddle shoe",kit.metal,new Vector3(x,bottom+(rise-cap)*.5f,0),
                    new Vector3(.030f,rise-cap,.068f),.003f);
                Skin(parent,"Shell saddle contact",kit.rubber,new Vector3(x,top-cap*.5f,0),
                    new Vector3(.026f,cap,.061f),.001f);
            }
            return;
        }
        float contact = Mathf.Min(.004f,rise*.2f);
        float plate = Mathf.Min(.008f,rise*.25f);
        float legs = rise-contact-plate;
        if (part == RedPart.Ring)
        {
            // The empty centre remains visibly open. Four narrow posts support an annular tray, not a solid cube.
            for (int i = 0; i < 4; i++)
            {
                var p = Quaternion.Euler(0,45+i*90,0) * Vector3.forward * .175f;
                StorageStandOff(parent,p,bottom,legs,.019f);
            }
            RedShapes.Mesh("Annular carrier",parent,StorageAnnulus(.153f,.205f,plate),kit.darkMetal,
                new Vector3(0,top-contact-plate*.5f,0));
            RedShapes.Mesh("Annular isolation contact",parent,StorageAnnulus(.158f,.200f,contact),kit.rubber,
                new Vector3(0,top-contact*.5f,0));
            return;
        }
        // Flat frame and pin cassette: a thin tray on four exposed standoffs, with two replaceable rubber strips.
        foreach (float x in new[] { -pad.x*.36f,pad.x*.36f })
            foreach (float z in new[] { -pad.y*.32f,pad.y*.32f })
                StorageStandOff(parent,new Vector3(x,0,z),bottom,legs,part == RedPart.Frame ? .020f : .015f);
        Skin(parent,"Thin carrier tray",kit.darkMetal,new Vector3(0,top-contact-plate*.5f,0),
            new Vector3(pad.x-.012f,plate,pad.y-.012f),.002f);
        foreach (float z in new[] { -pad.y*.28f,pad.y*.28f })
            Skin(parent,"Isolation contact strip",kit.rubber,new Vector3(0,top-contact*.5f,z),
                new Vector3(pad.x-.025f,contact,part == RedPart.Frame ? .026f : .012f),.001f);
    }

    void StorageRoundFoot(Transform parent, float bottom, float top, float diameter, float stemDiameter)
    {
        float rise = Mathf.Max(.004f,top-bottom);
        float contact = Mathf.Min(.004f,rise*.25f), plate = Mathf.Min(.007f,rise*.3f);
        float stem = rise-contact-plate;
        Turned(parent,"Round foot flange",kit.darkMetal,new Vector3(0,bottom+Mathf.Min(.004f,stem)*.5f,0),
            diameter*.76f,Mathf.Min(.004f,stem));
        Turned(parent,"Exposed pedestal stem",kit.metal,new Vector3(0,bottom+stem*.5f,0),stemDiameter,stem);
        Turned(parent,"Thin instrument seat",kit.darkMetal,new Vector3(0,top-contact-plate*.5f,0),diameter,plate);
        Turned(parent,"Instrument isolation pad",kit.rubber,new Vector3(0,top-contact*.5f,0),diameter-.006f,contact);
    }

    void StorageStandOff(Transform parent, Vector3 at, float bottom, float height, float diameter)
    {
        Turned(parent,"Open carrier standoff",kit.metal,new Vector3(at.x,bottom+height*.5f,at.z),diameter,height);
        Turned(parent,"Carrier foot washer",kit.darkMetal,new Vector3(at.x,bottom+.0015f,at.z),diameter*1.5f,.003f);
    }

    Mesh StorageAnnulus(float inner, float outer, float height)
    {
        const int segments = 48;
        var vertices = new Vector3[segments*16];
        var triangles = new int[segments*24];
        float y = height*.5f;
        for (int i = 0; i < segments; i++)
        {
            float a = i*Mathf.PI*2/segments, b = (i+1)*Mathf.PI*2/segments;
            Vector3 ia = new Vector3(Mathf.Cos(a)*inner,0,Mathf.Sin(a)*inner);
            Vector3 ib = new Vector3(Mathf.Cos(b)*inner,0,Mathf.Sin(b)*inner);
            Vector3 oa = new Vector3(Mathf.Cos(a)*outer,0,Mathf.Sin(a)*outer);
            Vector3 ob = new Vector3(Mathf.Cos(b)*outer,0,Mathf.Sin(b)*outer);
            Vector3 up = Vector3.up*y;
            int v = i*16, t = i*24;
            vertices[v]=ia+up; vertices[v+1]=ib+up; vertices[v+2]=ob+up; vertices[v+3]=oa+up;
            vertices[v+4]=oa-up; vertices[v+5]=ob-up; vertices[v+6]=ib-up; vertices[v+7]=ia-up;
            vertices[v+8]=oa+up; vertices[v+9]=ob+up; vertices[v+10]=ob-up; vertices[v+11]=oa-up;
            vertices[v+12]=ib+up; vertices[v+13]=ia+up; vertices[v+14]=ia-up; vertices[v+15]=ib-up;
            for (int f=0;f<4;f++)
            {
                int q=v+f*4,k=t+f*6;
                triangles[k]=q; triangles[k+1]=q+1; triangles[k+2]=q+2;
                triangles[k+3]=q; triangles[k+4]=q+2; triangles[k+5]=q+3;
            }
        }
        var mesh = Own(new Mesh { name="Open storage annulus" });
        mesh.vertices=vertices; mesh.triangles=triangles; mesh.RecalculateNormals(); mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>Called after Relayout updates homeLocal. It never moves or reparents puzzle parts.</summary>
    void UpdateStoragePresentation()
    {
        if (!storageRack) return;
        for (int i = 0; i < RoamingOrder.Length; i++)
        {
            var part = RoamingOrder[i];
            if (storageBays[i]) storageBays[i].position = root.TransformPoint(homeLocal[(int)part]);
            HideFloatingHomeMarker(Item(part));
        }
        UpdateStorageFocus(null);
    }

    /// <summary>Guidance may call every update. A target's bay is marked only while that object rests at home.</summary>
    public void UpdateStorageFocus(Transform target)
    {
        int focus = -1;
        if (storageRack && root && root.gameObject.activeInHierarchy && target && target.gameObject.activeInHierarchy)
        {
            // Walk rather than only GetComponentInParent: a pin is its own grab item inside the home cassette.
            // A held/moving nested item must never leave its former cassette glowing behind it.
            for (var cursor=target;cursor;cursor=cursor.parent)
            {
                var item=cursor.GetComponent<RedGrabItem>();
                if (!item) continue;
                if (!ReferenceEquals(item.owner,this) || item.Held || item.Moving || !item.gameObject.activeInHierarchy) break;
                int bay=-1;
                for (int i=0;i<RoamingOrder.Length;i++)
                    if (Item(RoamingOrder[i]) == item) { bay=i; break; }
                if (bay < 0) continue;
                var home=homeLocal[(int)RoamingOrder[bay]];
                if (item.Seat == null && !OnTray(item) && item.Grab && item.Grab.isActiveAndEnabled
                    && item.transform.parent == root && item.RestParent == root
                    && (item.RestLocalPosition-home).sqrMagnitude < .000001f
                    && (item.transform.localPosition-home).sqrMagnitude < .0004f)
                    focus=bay;
                break;
            }
        }
        if (focus == storageFocusedBay) return;
        storageFocusedBay=focus;
        for (int i=0;i<storageFocus.Length;i++)
        {
            if (storageFocus[i]) storageFocus[i].SetActive(i == focus);
            if (storageNames[i]) storageNames[i].color=i == focus ? Color.white : StorageLabelColor;
        }
    }

    static void HideFloatingHomeMarker(RedGrabItem item)
    {
        if (!item) return;
        var marker = item.transform.Find("Phase bracket");
        if (!marker) return;
        var behaviour = marker.GetComponent<RedHomeMarker>();
        if (behaviour) behaviour.enabled = false;
        marker.gameObject.SetActive(false);
    }

    static float StorageUnderside(RedGrabItem item)
    {
        if (!item) return 0;
        float lower = 0;
        foreach (var filter in item.GetComponentsInChildren<MeshFilter>(false))
        {
            var renderer = filter.GetComponent<MeshRenderer>();
            if (!filter.sharedMesh || !renderer || !renderer.enabled || filter.GetComponent<TMPro.TextMeshPro>()) continue;
            var bounds = filter.sharedMesh.bounds;
            var matrix = item.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            for (int x = 0; x < 2; x++)
                for (int y = 0; y < 2; y++)
                    for (int z = 0; z < 2; z++)
                    {
                        var p = new Vector3(x == 0 ? bounds.min.x : bounds.max.x,
                            y == 0 ? bounds.min.y : bounds.max.y, z == 0 ? bounds.min.z : bounds.max.z);
                        lower = Mathf.Min(lower,matrix.MultiplyPoint3x4(p).y);
                    }
        }
        return -lower;
    }
}
