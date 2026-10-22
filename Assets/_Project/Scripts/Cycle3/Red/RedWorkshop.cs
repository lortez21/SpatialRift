using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Cycle 3 — red Reality Mode object puzzle (spec §6–§9): deploy the folding frame, find and diagnose parts, repair
/// them by hand, assemble the container, extract the unstable core with a two-handed insulated carrier through two
/// temporary stands, and seal the container. Built once at runtime outside LabRoot, re-laid-out safely on each entry,
/// all progress kept in RedCycleSession (no duplicates on re-entry, no loss on return). Errors are local only.
/// </summary>
[DisallowMultipleComponent]
public sealed partial class RedWorkshop : MonoBehaviour, IRedItemOwner
{
    public RedKit kit;
    public RedAudio sfx;

    public bool Spawned => root;
    public bool Visible => root && root.gameObject.activeSelf;
    public bool PlacedThisEntry { get; private set; }
    public RedWorkshopProgress P => RedCycleSession.Workshop;
    public string Feedback { get; private set; } = "";
    public int PlacementCount { get; private set; }
    public bool Sealed => P.containerSealed;
    public bool SealPresentationDone { get; private set; }
    public bool CoreCarried => coreState == CoreState.Carried;
    public float Instability => instability;
    public int EjectCount { get; private set; }
    public int InterferenceCount { get; private set; }
    public string LastEvent { get; private set; } = "";
    public event Action<string> Event;

    Transform root, station, dock, device, wing, statusPanel, completionPanel;
    readonly RedGrabItem[] items = new RedGrabItem[(int)RedPart.Count];
    readonly List<Socket> sockets = new List<Socket>();
    Vector3[] homes = new Vector3[0];
    int side = 1;
    ParticleSystem sparks;
    MaterialPropertyBlock block;
    TextMeshPro statusTitle, statusHint, statusCount;
    LineRenderer[] stagePips;

    sealed class Socket
    {
        public string name; public Transform anchor; public float radius = .14f; public Renderer marker;
        public Func<RedGrabItem, bool> accepts; public Func<bool> open; public Action<RedGrabItem> seated; public Action<RedGrabItem> unseated;
        public Func<RedGrabItem, string> rejectReason;
        public RedGrabItem occupant; public bool lockOnSeat; public bool silent;
    }

    // ---------------- lifecycle ----------------
    void Awake() => block = new MaterialPropertyBlock();

    public RedGrabItem Item(RedPart p) => items[(int)p];
    public IEnumerable<RedGrabItem> AllItems => items.Where(i => i);
    public Transform Root => root;
    public Transform Station => station;
    public Vector3 StationTop => station ? station.position + station.up * .86f : Vector3.zero;

    /// <summary>Creates all workshop objects once; applies the stored progress; places it in the room.</summary>
    public void Spawn(RedWorkshopPlacement.Layout layout)
    {
        if (!Spawned)
        {
            P.spawnCount++;
            root = new GameObject("Red workshop (runtime)").transform; root.SetParent(transform, false);
            Build();
            ApplyProgress();
        }
        Relayout(layout);
    }

    /// <summary>Moves the existing workshop to a freshly validated layout; loose parts return to new safe home spots.</summary>
    public void Relayout(RedWorkshopPlacement.Layout layout)
    {
        if (!Spawned) return;
        PlacementCount++; P.placementCount++;
        root.SetPositionAndRotation(layout.station.position, layout.station.rotation);
        if (layout.side != side) SetSide(layout.side);
        homes = layout.homes ?? new Vector3[0];
        int h = 0;
        foreach (var p in RoamingOrder)
        {
            var it = items[(int)p]; if (!it) continue;
            var homePos = h < homes.Length ? homes[h] : root.position + root.rotation * new Vector3(.8f + h * .25f, 1.0f, -.4f);
            h++;
            var local = root.InverseTransformPoint(homePos);
            homeLocal[(int)p] = local;
            if (it.Seat != null || OnTray(it) || it.Held || it.Moving || !it.gameObject.activeSelf) continue;
            it.Place(root, local, HomeRotation(p), true);
        }
        UpdateStoragePresentation();
        root.gameObject.SetActive(true);
        PlacedThisEntry = true;
        RefreshAll();
        Log("placed: " + RedWorkshopPlacement.LastPlacement);
    }

    public void BeginEntry() { PlacedThisEntry = false; }
    public void SetVisible(bool value) { if (root) root.gameObject.SetActive(value); if (!value) StopCoreLoop(); }

    static readonly RedPart[] RoamingOrder = { RedPart.Frame, RedPart.Gyro, RedPart.Power, RedPart.Cooling, RedPart.Pressure, RedPart.Ring, RedPart.Lens, RedPart.Burnt, RedPart.Shell, RedPart.Cassette };
    readonly Vector3[] homeLocal = new Vector3[(int)RedPart.Count];

    public bool AnythingHeld
    {
        get
        {
            foreach (var it in items) if (it && it.Held) return true;
            foreach (var d in drags) if (d && d.Held) return true;
            return carrierHandles != null && carrierHandles.Any(h => h && h.isSelected);
        }
    }

    public bool CanReturn => !TransferModuleBusy && !AnythingHeld && !CoreCarried && (!P.containerSealed || SealPresentationDone);
    public string ReturnBlockedReason => CoreCarried ? "Сначала поставьте ядро на подставку или в контейнер."
        : TransferModuleBusy ? "Дождитесь остановки модуля ядра: освободите его площадку."
        : AnythingHeld ? "Отпустите предмет, прежде чем возвращаться в лабораторию."
        : "Контейнер герметизируется…";

    // ---------------- item ownership ----------------
    public void OnItemGrabbed(RedGrabItem item, IXRSelectInteractor by)
    {
        int bit = 1 << item.part;
        if ((P.discoveredMask & bit) == 0) { P.discoveredMask |= bit; Log("found " + item.label); }
        // Once lifted from a work surface, a missed release goes to the original labelled rack bay.
        // It must not return into a pad now occupied by the other hand's part.
        if (OnTray(item) && CanPark(item)) item.SetRest(root,homeLocal[item.part],HomeRotation((RedPart)item.part));
        pendingTrayDrops.Remove(item);
        if (item.Seat is Socket s && s.occupant == item)
        {
            s.occupant = null; item.Seat = null; s.unseated?.Invoke(item);
            // The empty diagnostic socket is no longer a rest location. A missed drop must not put a
            // visible but unregistered component back inside the device (including rejection returns).
            if(s==deviceSocket)item.SetRest(root,homeLocal[item.part],HomeRotation((RedPart)item.part));
        }
        sfx?.Play(RedAudio.Cue.Grab, item.transform.position, 1f + item.part * .02f);
        RedInput.Pulse(by, .06f, .03f);
        RefreshAll();
    }

    public void OnItemReleased(RedGrabItem item, IXRSelectInteractor by)
    {
        if (!Spawned || !item) return;
        var center = item.transform.position;
        Socket best = null; float bestD = float.MaxValue;
        foreach (var s in sockets)
        {
            if (s.occupant || !s.anchor || !s.anchor.gameObject.activeInHierarchy) continue;
            float d = Vector3.Distance(center, s.anchor.position);
            if (d < s.radius && d < bestD && (s.open == null || s.open())) { best = s; bestD = d; }
        }
        if (best != null)
        {
            if (best.accepts(item)) { Seat(best, item, true); RedInput.Pulse(by, .12f, .05f); return; }
            Eject(item, best.rejectReason != null ? best.rejectReason(item) : "Деталь не подходит к этому пазу.", best.anchor.position, by);
            return;
        }
        if (CanPark(item) && OverRepairPad(center)) { ParkOnRepairPad(item); return; }
        if (TryReturnToStorage(item)) return;
        if (OverTray(center)) { DropOnTray(item); return; }
        item.ReturnToRest();
        RefreshAll();
    }

    void Seat(Socket s, RedGrabItem item, bool animate)
    {
        s.occupant = item; item.Seat = s;
        if (animate) item.MoveTo(s.anchor, Vector3.zero, Quaternion.identity, .18f, true, () => AfterSeat(s, item));
        else { item.Place(s.anchor, Vector3.zero, Quaternion.identity, true); AfterSeat(s, item, true); }
    }

    void AfterSeat(Socket s, RedGrabItem item, bool silent = false)
    {
        if (s.lockOnSeat) { item.SetGrabbable(false); foreach (var c in item.Grab.colliders) if (c) c.enabled = false; }
        if (!silent && !s.silent) sfx?.Play(RedAudio.Cue.Place, s.anchor.position);
        s.seated?.Invoke(item);
        RefreshAll();
    }

    void Eject(RedGrabItem item, string reason, Vector3 from, IXRSelectInteractor by)
    {
        EjectCount++; P.wrongSockets++;
        sfx?.Play(RedAudio.Cue.Negative, from); RedInput.Pulse(by, .25f, .08f);
        if (sparks) PhaseVisuals.Burst(sparks, from, RedKit.Red, 8);
        var away = (item.transform.position - from); if (away.sqrMagnitude < 1e-4f) away = -root.forward; away.y = Mathf.Abs(away.y) + .05f;
        var pushed = item.transform.position + away.normalized * .1f;
        item.MoveTo(null, pushed, item.transform.rotation, .15f, false, () => item.ReturnToRest(.4f));
        Hint(item, reason);
        Log("rejected " + item.label + ": " + reason);
    }

    bool OverTray(Vector3 world)
    {
        if (!station) return false;
        var l = station.InverseTransformPoint(world);
        return Mathf.Abs(l.x) < .56f && Mathf.Abs(l.z) < .29f && l.y > .82f && l.y < 1.35f && !InFootprint(l);
    }
    bool InFootprint(Vector3 stationLocal) => Vector2.Distance(new Vector2(stationLocal.x, stationLocal.z), new Vector2(DockX, WorkZ)) < .2f
        || (Mathf.Abs(stationLocal.x - DeviceX) < .20f && Mathf.Abs(stationLocal.z - WorkZ) < .17f);
    bool OnTray(RedGrabItem it) => it && it.RestParent == station;

    // Reserve the fitted destination during the short settle animation, so two near-simultaneous releases
    // cannot both claim an empty spot. Stale entries expire if a pickup interrupts that animation.
    readonly Dictionary<RedGrabItem, (Bounds bounds, float until)> pendingTrayDrops = new Dictionary<RedGrabItem, (Bounds, float)>();

    void DropOnTray(RedGrabItem item)
    {
        var l = station.InverseTransformPoint(item.transform.position);
        l.y = .86f + ItemHalfHeight((RedPart)item.part);
        var rot = Quaternion.Euler(0, Vector3.SignedAngle(station.forward, PhaseRoomPlacement.Horizontal(item.transform.forward), Vector3.up), 0) * HomeRotation((RedPart)item.part);
        pendingTrayDrops.Remove(item);
        if (!TrayDropClear(item,l,rot,out var fitted))
        {
            var part = (RedPart)item.part;
            // Grab clears the socket occupancy but deliberately retains its old rest transform. A rejected
            // tray drop must not send a loose diagnosed part back inside that now-vacant diagnostic socket.
            if (Array.IndexOf(RoamingOrder,part) >= 0)
            {
                item.SetRest(root,homeLocal[item.part],HomeRotation(part));
                item.MoveTo(root,homeLocal[item.part],HomeRotation(part),.35f,true);
            }
            else item.ReturnToRest(.35f); // Pins retain their existing cassette/rest ownership contract.
            Hint(item,"Здесь занято. Деталь возвращается на своё место.",2.5f);
            Log("occupied tray spot; returned " + item.label);
            RefreshAll();
            return;
        }
        pendingTrayDrops[item] = (fitted,Time.time+.25f);
        item.MoveTo(station, l, rot, .2f, true, () => pendingTrayDrops.Remove(item));
        sfx?.Play(RedAudio.Cue.Place, item.transform.position, .9f);
        RefreshAll();
    }

    bool TrayDropClear(RedGrabItem item, Vector3 at, Quaternion rotation, out Bounds fitted, bool checkEquipment = true)
    {
        // Transform the actual current geometry into the proposed upright tray pose, not its airborne pose.
        var pose = station.worldToLocalMatrix * Matrix4x4.TRS(station.TransformPoint(at),station.rotation*rotation,item.transform.lossyScale);
        if (!TrayGeometryBounds(item.transform,pose,null,out fitted)) return false;
        foreach (var other in items)
        {
            if (!other || other == item || !other.gameObject.activeInHierarchy
                || other.transform.IsChildOf(item.transform) || item.transform.IsChildOf(other.transform)) continue;
            Bounds occupied;
            if (other.Moving && !other.Held && pendingTrayDrops.TryGetValue(other,out var pending) && pending.until >= Time.time)
                occupied = pending.bounds;
            else if (Vector3.Distance(other.transform.position,station.TransformPoint(at))>1f
                || !TrayGeometryBounds(other.transform,station.worldToLocalMatrix*other.transform.localToWorldMatrix,item.transform,out occupied))
                continue;
            if (TrayBoundsOverlap(fitted,occupied,false)) return false;
        }
        // Check equipment geometry in 3D. A raised/open lid must not reserve the empty surface below it.
        if (checkEquipment) foreach (var equipment in new[] { device, P.frameDocked ? container : null })
            if (equipment && equipment.gameObject.activeInHierarchy
                && TrayGeometryBounds(equipment,station.worldToLocalMatrix*equipment.localToWorldMatrix,item.transform,out var equipmentBounds)
                && TrayBoundsOverlap(fitted,equipmentBounds,false)) return false;
        return true;
    }

    static bool TrayBoundsOverlap(Bounds a, Bounds b, bool footprint)
    {
        // A few millimetres of touching/chamfer overlap are not a pile. Avoid unstable float-edge rejections.
        const float penetration = .005f;
        return Mathf.Min(a.max.x,b.max.x)-Mathf.Max(a.min.x,b.min.x) > penetration
            && Mathf.Min(a.max.z,b.max.z)-Mathf.Max(a.min.z,b.min.z) > penetration
            && (footprint || Mathf.Min(a.max.y,b.max.y)-Mathf.Max(a.min.y,b.min.y) > penetration);
    }

    bool TrayGeometryBounds(Transform owner, Matrix4x4 ownerToStation, Transform exclude, out Bounds bounds)
    {
        bounds=default;
        bool found=false;
        var worldToFitted=ownerToStation*owner.worldToLocalMatrix;
        foreach (var filter in owner.GetComponentsInChildren<MeshFilter>(false))
        {
            var renderer=filter.GetComponent<MeshRenderer>();
            if (!filter.sharedMesh || !renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy
                || filter.GetComponent<TMP_Text>() || exclude && filter.transform.IsChildOf(exclude)
                || TrayMarkerRenderer(renderer)) continue;
            AddTrayBounds(filter.sharedMesh.bounds,worldToFitted*filter.transform.localToWorldMatrix,ref bounds,ref found);
        }
        foreach (var collider in owner.GetComponentsInChildren<Collider>(false))
        {
            if (!collider.enabled || collider.isTrigger || !collider.gameObject.activeInHierarchy
                || exclude && collider.transform.IsChildOf(exclude)) continue;
            Bounds local;
            if (collider is BoxCollider box) local=new Bounds(box.center,box.size);
            else if (collider is SphereCollider sphere) local=new Bounds(sphere.center,Vector3.one*(sphere.radius*2));
            else if (collider is CapsuleCollider capsule)
            {
                var size=Vector3.one*(capsule.radius*2); size[capsule.direction]=Mathf.Max(capsule.height,capsule.radius*2);
                local=new Bounds(capsule.center,size);
            }
            else if (collider is MeshCollider mesh && mesh.sharedMesh) local=mesh.sharedMesh.bounds;
            else continue;
            AddTrayBounds(local,worldToFitted*collider.transform.localToWorldMatrix,ref bounds,ref found);
        }
        return found;
    }

    bool TrayMarkerRenderer(Renderer renderer)
    {
        if (renderer.GetComponentInParent<RedHomeMarker>()) return true;
        if (renderer.sharedMaterial == kit.outline || renderer.sharedMaterial == kit.energy
            || renderer.sharedMaterial == kit.whiteEnergy || renderer.sharedMaterial == kit.particle) return true;
        foreach (var socket in sockets) if (socket.marker == renderer) return true;
        foreach (var spot in damageSpots.Values) if (spot == renderer) return true;
        return false;
    }

    static void AddTrayBounds(Bounds local, Matrix4x4 matrix, ref Bounds result, ref bool found)
    {
        for (int x=0;x<2;x++) for (int y=0;y<2;y++) for (int z=0;z<2;z++)
        {
            var corner=new Vector3(x == 0 ? local.min.x : local.max.x,y == 0 ? local.min.y : local.max.y,z == 0 ? local.min.z : local.max.z);
            var point=matrix.MultiplyPoint3x4(corner);
            if (!found) { result=new Bounds(point,Vector3.zero); found=true; }
            else result.Encapsulate(point);
        }
    }

    // ---------------- feedback ----------------
    void Log(string e) { LastEvent = e; Event?.Invoke(e); Debug.Log("[RedWorkshop] " + e); }

    readonly Dictionary<Transform, (TextMeshPro text, float until)> hints = new Dictionary<Transform, (TextMeshPro, float)>();
    void ExpireHint(Component on)
    {
        if(!on || !hints.TryGetValue(on.transform,out var hint))return;
        hints[on.transform]=(hint.text,0);
        if(hint.text)hint.text.gameObject.SetActive(false);
    }
    void Hint(Component on, string text, float seconds = 4f)
    {
        if (!on || !kit) return;
        var t = on.transform;
        // One readable message for the workbench; multiple nearby controls must not stack paragraphs.
        foreach(var key in hints.Keys.ToArray())
        {
            var prior=hints[key]; if(prior.text)prior.text.gameObject.SetActive(false);
            hints[key]=(prior.text,0);
        }
        if (!hints.TryGetValue(t, out var h) || !h.text)
        {
            var label = RedShapes.Text("Local hint", root, kit.font, text, .16f, new Vector2(.42f, .12f), Vector3.zero, RedKit.White);
            label.textWrappingMode = TextWrappingModes.Normal;
            h = (label, 0);
        }
        h.text.text = text; h.until = Time.time + seconds; hints[t] = h;
        Feedback = text;
    }

    void UpdateHints()
    {
        if (hints.Count == 0) return;
        var cam = Camera.main;
        foreach (var kv in hints.ToList())
        {
            var (text, until) = kv.Value;
            if (!kv.Key || !text) { hints.Remove(kv.Key); continue; }
            bool on = Time.time < until;
            text.gameObject.SetActive(on);
            if (!on) continue;
            // Outside the repair pad/handles. Detailed instructions remain on the status monitor.
            text.transform.position = station.TransformPoint(new Vector3(-.30f,1.25f,-.36f));
            if (cam) { var away = text.transform.position - cam.transform.position; away.y = 0; if (away.sqrMagnitude > 1e-4f) text.transform.rotation = Quaternion.LookRotation(away); }
        }
    }

    void Glow(Renderer r, Color c, float amount) => RedShapes.Emit(r, block, c * amount);

    // ---------------- update ----------------
    void Update()
    {
        if (!Spawned || !root.gameObject.activeInHierarchy) return;
        float dt = Time.deltaTime;
        UpdateTransferModule(dt);
        UpdateMechanisms(dt);
        UpdateCore(dt);
        UpdateDiagnosticPresentation();
        RefreshWorkshopTargeting();
        UpdateSocketGlow();
        UpdateRepairSurface();
        UpdateHints();
        UpdateStatus();
        UpdateGuideTarget();
        GuardLostItems();
    }

    void UpdateSocketGlow()
    {
        RedGrabItem held = null;
        foreach (var it in items) if (it && it.Held) { held = it; break; }
        foreach (var s in sockets)
        {
            if (!s.marker) continue;
            bool show = held && !s.occupant && (s.open == null || s.open()) && s.accepts(held) && s.anchor.gameObject.activeInHierarchy;
            float near = show ? Mathf.Clamp01(1.4f - Vector3.Distance(held.transform.position, s.anchor.position) / .45f) : 0;
            s.marker.gameObject.SetActive(show || s.occupant == null && s.open != null && s.open());
            Glow(s.marker, RedKit.White, show ? .4f + near * 1.6f : .12f);
        }
    }

    void GuardLostItems()
    {
        foreach (var it in items)
        {
            if (!it || it.Held || it.Moving || !it.gameObject.activeInHierarchy) continue;
            var l = root.InverseTransformPoint(it.transform.position);
            if (l.y < -.2f || l.magnitude > 6f) { it.ReturnToRest(.3f); Log("lost item returned: " + it.label); }
        }
    }

    // ---------------- progress → objects ----------------
    void RefreshAll()
    {
        if (!Spawned) return;
        RefreshMechanisms();
        RefreshWorkshopTargeting();
        guideUpdateAt = 0;
        UpdateStatus();
    }

    /// <summary>The next objective (diegetic, on the station plate). Never reveals exact values.</summary>
    public string CurrentObjective()
    {
        var p = P;
        if (p.containerSealed) return "Контейнер восстановлен. Удерживайте X, чтобы вернуться в лабораторию.";
        if (TransferModuleBusy || p.ContainerAssembled && (!p.coreInstalled && !p.transferModuleDeployed || p.coreInstalled && p.transferModuleDeployed))
        {var step=TransferGuide();return step.title+". "+step.detail;}
        if (!p.frameDocked) return "Найдите складной каркас и поставьте его на станцию (Grip).";
        if (!p.frameLocked) return "Раскройте три опоры каркаса и выровняйте индикатор положения.";
        foreach (var part in new[] { RedPart.Gyro, RedPart.Power, RedPart.Cooling, RedPart.Pressure })
        {
            if (Installed(part)) continue;
            var d = p.diag[(int)part];
            if (d == RedDiag.Unknown) return "Найдите «" + Name(part) + "» и проверьте его в диагностическом приборе.";
            if (!p.Repaired(part)) return "Отремонтируйте «" + Name(part) + "»: " + RepairHint(part);
            if (part == RedPart.Gyro) return p.gyroInstalled ? "Поверните гироскоп в основании до щелчка." : "Установите гироскоп в нижнюю часть каркаса.";
            return "Вставьте «" + Name(part) + "» в разъём с тем же символом.";
        }
        if (!p.lidClosed) return "Закройте верхнюю оболочку контейнера.";
        if (!(p.preLatch[0] && p.preLatch[1] && p.preLatch[2])) return "Зафиксируйте три защёлки оболочки.";
        if (!p.ringMounted)
        {
            var d = p.diag[(int)RedPart.Ring];
            if (d == RedDiag.Unknown) return "Найдите запирающее кольцо и проверьте его.";
            if (!p.ringRepaired) return "Вставьте три штифта в отверстия кольца по форме.";
            return "Наденьте запирающее кольцо на корпус.";
        }
        if (!p.shellDocked) return "Найдите кристаллическую оболочку с ядром и установите её в подставку.";
        if (!(p.clamps[0] && p.clamps[1])) return "Зафиксируйте два боковых зажима подставки.";
        if (!p.shellOpen) return "Разведите две защёлки оболочки одновременно двумя руками.";
        if (!p.coreInstalled)
        {
            if (coreState != CoreState.Carried) return p.coreCheckpoint < 0 ? "Возьмите изолированный переносчик за обе рукояти и захватите ядро." : "Возьмите переносчик двумя руками и продолжите перенос.";
            return p.coreCheckpoint < 0 ? "Плавно перенесите ядро на подставку I." : p.coreCheckpoint == 0 ? "Перенесите ядро на подставку II." : "Опустите ядро в гироскоп контейнера.";
        }
        if (!p.lidPressed) return "Прижмите верхнюю оболочку.";
        if (p.finalLatches < 3) return "Закройте защёлки в порядке символов на корпусе.";
        if (!p.ringTight) return "Затяните запирающее кольцо двумя руками.";
        return "Переведите рычаг в положение LOCK.";
    }

    public static string Name(RedPart p) => p switch
    {
        RedPart.Frame => "складной каркас", RedPart.Gyro => "гироскоп", RedPart.Power => "картридж питания", RedPart.Cooling => "картридж охлаждения",
        RedPart.Pressure => "картридж давления", RedPart.Ring => "запирающее кольцо", RedPart.Lens => "линза", RedPart.Burnt => "картридж",
        RedPart.Shell => "кристаллическая оболочка", RedPart.Cassette => "кассета штифтов", RedPart.Carrier => "переносчик", _ => "штифт"
    };
    static string RepairHint(RedPart p) => p switch
    {
        RedPart.Gyro => "совместите метки трёх колец с указателем.",
        RedPart.Power => "поверните сегменты так, чтобы молния стала непрерывной, и нажмите боковой фиксатор.",
        RedPart.Cooling => "переведите клапан на снежинку и прокачайте рукоять.",
        RedPart.Pressure => "выровняйте три поршня по контрольной метке.",
        _ => ""
    };

    bool Installed(RedPart p) => p == RedPart.Gyro ? P.gyroTwisted : p == RedPart.Power ? P.powerInstalled : p == RedPart.Cooling ? P.coolingInstalled : p == RedPart.Pressure && P.pressureInstalled;

    public int StageIndex
    {
        get
        {
            var p = P;
            if (p.containerSealed) return 8; if (p.coreInstalled) return 7; if (p.shellOpen) return 6; if (p.ContainerAssembled) return 5;
            if (p.RepairedCount >= 4) return 4; if (p.DiagnosedCount > 0) return 3; if (p.frameLocked) return 2; if (p.frameDocked) return 1; return 0;
        }
    }

    void UpdateStatus()
    {
        if (guideBuilt) { UpdateWorkshopGuidance(); return; }
        if (!statusHint) return;
        string obj = CurrentObjective();
        if (statusHint.text != obj) statusHint.text = obj;
        if (string.IsNullOrEmpty(Feedback) || Time.frameCount % 60 == 0) Feedback = obj;
        int stage = StageIndex;
        for (int i = 0; i < stagePips.Length; i++) stagePips[i].startColor = stagePips[i].endColor = i < stage ? RedKit.Ok : i == stage ? RedKit.Red : new Color(.25f, .08f, .06f);
        statusCount.text = $"Компоненты: {P.RepairedCount}/5 · Проверено: {P.DiagnosedCount}";
    }
}
