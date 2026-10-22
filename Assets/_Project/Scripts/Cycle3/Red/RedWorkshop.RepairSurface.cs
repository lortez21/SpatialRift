using System;
using System.Linq;
using TMPro;
using UnityEngine;

public sealed partial class RedWorkshop
{
    const float RepairZ = -.47f;
    Transform repairSurface;
    LineRenderer repairOutline;
    TextMeshPro repairLabel;
    float nextRepairPreview;

    void BuildRepairSurface()
    {
        repairSurface = RedShapes.Node("Repair landing pad", station, new Vector3(0, TableTop, RepairZ));
        Skin(repairSurface, "Cantilever service tray", artGraphite, new Vector3(0,-.022f,0), new Vector3(.68f,.044f,.44f), .012f);
        Skin(repairSurface, "Non-slip repair mat", artRubber, new Vector3(0,.003f,0), new Vector3(.64f,.006f,.40f), .012f);
        foreach (float x in new[] { -.26f, .26f })
            Skin(repairSurface, "Under-tray support", artAlloy, new Vector3(x,-.052f,.15f), new Vector3(.03f,.04f,.35f), .004f);
        repairOutline = RedShapes.Line("Landing feedback", repairSurface, kit.whiteEnergy, .003f, RedKit.White,
            new Vector3(-.31f,.008f,-.19f), new Vector3(.31f,.008f,-.19f),
            new Vector3(.31f,.008f,.19f), new Vector3(-.31f,.008f,.19f), new Vector3(-.31f,.008f,-.19f));
        repairLabel = RedShapes.Text("Repair landing instruction", repairSurface, kit.font, "РЕМОНТ · ПОЛОЖИТЕ ДЕТАЛЬ", .18f,
            new Vector2(.59f,.045f), new Vector3(0,.012f,-.185f), RedKit.White);
        repairLabel.transform.localRotation = Quaternion.Euler(60,0,0);
    }

    bool CanPark(RedGrabItem item) => item && Array.IndexOf(RoamingOrder, (RedPart)item.part) >= 0;
    bool OverRepairPad(Vector3 world)
    {
        if(!repairSurface || !repairSurface.gameObject.activeInHierarchy || !TransferModuleStowed)return false;
        var p = station.InverseTransformPoint(world);
        // A generous release volume, not a precision socket. Every valid drop settles at the safe centre.
        return Mathf.Abs(p.x) <= .41f && Mathf.Abs(p.z-RepairZ) <= .24f && p.y >= .78f && p.y <= 1.4f;
    }
    bool OnRepairPad(RedGrabItem item) => OnTray(item) && Mathf.Abs(item.RestLocalPosition.z-RepairZ)<.01f;
    bool RepairPose(RedGrabItem item, out Vector3 pos, out Quaternion rotation, out Bounds fitted)
    {
        rotation = HomeRotation((RedPart)item.part);
        pos = new Vector3(0,TableTop,RepairZ);
        var matrix = Matrix4x4.TRS(pos,rotation,item.transform.lossyScale);
        if (!TrayGeometryBounds(item.transform,matrix,null,out fitted)) return false;
        // Fit actual geometry, including deployed handles, instead of guessing the origin-to-bottom distance.
        pos.y += TableTop+.008f-fitted.min.y;
        // Dedicated extension is wholly in front of the fixed machines. Their combined art-mesh AABBs
        // include empty space between folded supports and used to reject valid drops here. Loose parts,
        // installed parts and in-flight reservations are still checked normally.
        return TrayDropClear(item,pos,rotation,out fitted,false);
    }
    void ParkOnRepairPad(RedGrabItem item)
    {
        pendingTrayDrops.Remove(item);
        if (!RepairPose(item,out var pos,out var rot,out var fitted))
        {
            ReturnToStorage(item);
            Hint(item,"Площадка занята. Уберите предыдущую деталь на её держатель.",3);
            return;
        }
        pendingTrayDrops[item]=(fitted,Time.time+.3f);
        item.MoveTo(station,pos,rot,.22f,true,()=> { pendingTrayDrops.Remove(item); RefreshAll(); });
        sfx?.Play(RedAudio.Cue.Place,station.TransformPoint(pos));
        RefreshAll();
    }
    bool TryReturnToStorage(RedGrabItem item)
    {
        if (!CanPark(item) || Vector3.Distance(item.transform.position,root.TransformPoint(homeLocal[item.part]))>.20f) return false;
        ReturnToStorage(item); return true;
    }
    void ReturnToStorage(RedGrabItem item)
    {
        item.SetRest(root,homeLocal[item.part],HomeRotation((RedPart)item.part));
        item.MoveTo(root,item.RestLocalPosition,item.RestLocalRotation,.3f,true,RefreshAll);
    }
    void UpdateRepairSurface()
    {
        if (!repairSurface || !repairSurface.gameObject.activeInHierarchy) return;
        if(Time.unscaledTime<nextRepairPreview)return;
        nextRepairPreview=Time.unscaledTime+.12f;
        var held = items.FirstOrDefault(i=>i && i.Held && CanPark(i));
        bool ready = held && OverRepairPad(held.transform.position);
        bool clear = held && RepairPose(held,out _,out _,out _);
        var color = held && !clear ? RedKit.Red : ready ? new Color(.48f,1f,.72f) : RedKit.White;
        repairOutline.startColor=repairOutline.endColor=color;
        repairLabel.color=color;
        bool occupied = items.Any(i=>i && !i.Held && OnRepairPad(i));
        repairLabel.text = held ? (!clear ? "ЗАНЯТО · ОСВОБОДИТЕ ПЛОЩАДКУ" : ready ? "ОТПУСТИТЕ GRIP" : "РЕМОНТ · ПОДНЕСИТЕ ДЕТАЛЬ")
            : occupied ? "РЕМОНТ · ДЕТАЛЬ УСТАНОВЛЕНА" : "РЕМОНТ · ПОЛОЖИТЕ ДЕТАЛЬ";
    }

#if UNITY_EDITOR
    public Transform QARepairPad => repairSurface;
    public bool QAOnRepairPad(RedGrabItem item) => OnRepairPad(item) && !item.Moving;
    public Vector3 QAStorageHome(RedPart part) => root.TransformPoint(homeLocal[(int)part]);
    public bool QARepairPadClear(RedGrabItem item) => RepairPose(item,out _,out _,out _);
#endif
}
