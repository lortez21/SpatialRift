using UnityEngine;

/// <summary>
/// Containment-room access (spec §12.4 / §17): the door stays closed and locked (auto-door disabled, red lamps) until
/// the capsule is StableLocked; then it unlocks once (green lamps, unlock sound, floor route lights chase toward the
/// capsule). Before stabilisation the sector shows a red alarm. Lab-side objects are only touched while the lab is
/// visible (LabPhaseDissolve restores captured states on return). Never relocks; never moves the player.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(25)]
public sealed class ContainmentAccess : MonoBehaviour
{
    public CapsuleStateController capsule;
    public RealityShiftController reality;
    public RedAudio sfx;
    public ARAutoDoor door;
    public Animator doorAnimator;
    public Renderer[] doorLamps = new Renderer[0];
    public Renderer[] routeLights = new Renderer[0];     // ordered from the control room toward the capsule
    public Light[] alarmLights = new Light[0];
    public Light routeLight;
    [Min(0)] public float alarmIntensity = 1.4f;

    public bool Unlocked { get; private set; }
    public int UnlockEvents { get; private set; }
    public bool AlarmActive { get; private set; }
    public int AlarmEvents { get; private set; }
    bool initialised, lastAvailable;
    MaterialPropertyBlock block;
    static readonly int Close = Animator.StringToHash("Action_2");

    bool LabHidden => reality && reality.Layer != RealityShiftController.RealityLayer.Laboratory;

    void Awake() { block = new MaterialPropertyBlock(); }

    void OnEnable()
    {
        initialised = false;
        Apply(true);
    }

    void Update() { if (!LabHidden) Apply(false); }

    void Apply(bool silent)
    {
        bool available = capsule && capsule.SectorAvailable;
        bool open = capsule && capsule.ContainmentUnlocked;
        if (!initialised) { initialised = true; Unlocked = open; lastAvailable = available; SetDoor(open); silent = true; }
        if (open != Unlocked)
        {
            Unlocked = open; SetDoor(open);
            if (open)
            {
                UnlockEvents++; RedCycleSession.Lab.doorOpened = true;
                if (!silent && door) sfx?.Play(RedAudio.Cue.DoorUnlock, door.transform.position + Vector3.up * 1.2f);
                Debug.Log("[ContainmentAccess] containment door unlocked (capsule StableLocked)");
            }
        }
        if (available && !lastAvailable && !silent) { AlarmEvents++; if (alarmLights.Length > 0 && alarmLights[0]) sfx?.Play(RedAudio.Cue.SectorAlarm, alarmLights[0].transform.position); }
        lastAvailable = available;
        AlarmActive = available && !open;
        float t = Time.time;
        foreach (var alarm in alarmLights)
        {
            if (!alarm) continue;
            alarm.color = RedKit.Red;
            alarm.intensity = AlarmActive ? alarmIntensity * (.35f + .65f * Mathf.Pow(Mathf.Abs(Mathf.Sin(t * 2.2f)), 3)) : 0f;
        }
        foreach (var l in doorLamps)
            if (l) RedShapes.Tint(l, block, open ? RedKit.Ok : RedKit.Red, (open ? RedKit.Ok * 1.8f : RedKit.Red * (available ? 1.2f + Mathf.Sin(t * 5f) * .6f : .25f)));
        for (int i = 0; i < routeLights.Length; i++)
        {
            if (!routeLights[i]) continue;
            float chase = open && capsule.CheckpointState == CapsuleState.StableLocked ? Mathf.Pow(Mathf.Clamp01(Mathf.Cos((t * 1.6f - i * .35f) * Mathf.PI) * .5f + .5f), 6) : 0f;
            var c = open ? RedKit.Ok * (.35f + 2.2f * chase) : available ? RedKit.Red * .3f : Color.black;
            RedShapes.Emit(routeLights[i], block, c);
        }
        if (routeLight) routeLight.intensity = open && capsule.CheckpointState == CapsuleState.StableLocked ? .6f : 0f;
    }

    void SetDoor(bool open)
    {
        if (!door) return;
        if (!open && doorAnimator && door.enabled) { doorAnimator.ResetTrigger("Action_1"); doorAnimator.SetTrigger(Close); }
        door.enabled = open;
    }
}
