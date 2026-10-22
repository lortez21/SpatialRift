using UnityEngine;

/// <summary>
/// Replaceable, static block-out presentation using explicit bindings. No hierarchy searches,
/// debug guides, final animation/VFX, input, physics grants, or writes to shared material assets.
/// </summary>
[DisallowMultipleComponent]
public sealed class CapsuleStateView : MonoBehaviour
{
    public Transform carriage;
    public Vector3 closedCarriagePosition;
    public Vector3 openCarriagePosition;
    public Transform[] lockBolts = new Transform[0];
    public Vector3[] engagedBoltPositions = new Vector3[0];
    public Vector3[] retractedBoltPositions = new Vector3[0];
    public GameObject[] damagedHiddenParts = new GameObject[0];
    public Renderer shardMarker;
    public Material unstableShardMaterial;
    public Material stableShardMaterial;
    public Renderer[] statusLamps = new Renderer[0];
    public Renderer releaseButton;
    public Material stateLampMaterial;

    public CapsuleState PresentedState { get; private set; }
    /// <summary>Stage 5: while an animated presenter (release sequence) owns the carriage and bolts, Apply leaves
    /// their poses alone; everything else is still applied. Runtime-only, never serialized.</summary>
    public bool MotionLocked { get; set; }
    public bool PresentedAvailable { get; private set; }
    CapsuleState requestedState;
    CapsuleSubsystem requestedSystems;
    bool hasPresentation;
    MaterialPropertyBlock block;
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

    void OnEnable()
    {
        if (hasPresentation) Apply(requestedState, PresentedAvailable, requestedSystems);
    }

    public void Apply(CapsuleState state, bool sectorAvailable, CapsuleSubsystem stabilizedSystems)
    {
        requestedState = state;
        requestedSystems = stabilizedSystems;
        hasPresentation = true;
        PresentedAvailable = sectorAvailable;
        PresentedState = sectorAvailable ? state : CapsuleState.Damaged;
        bool damaged = PresentedState == CapsuleState.Damaged;
        bool released = PresentedState == CapsuleState.Released;
        bool stable = PresentedState >= CapsuleState.StableLocked;

        // Absolute local poses make repeated application/re-entry idempotent, without accumulated travel.
        if (carriage && !MotionLocked) carriage.localPosition = released ? openCarriagePosition : closedCarriagePosition;
        if (lockBolts != null && !MotionLocked)
            for (int i = 0; i < lockBolts.Length; i++)
                if (lockBolts[i] && i < engagedBoltPositions.Length && i < retractedBoltPositions.Length)
                    lockBolts[i].localPosition = damaged || released ? retractedBoltPositions[i] : engagedBoltPositions[i];
        if (damagedHiddenParts != null)
            foreach (var part in damagedHiddenParts) if (part) part.SetActive(!damaged);

        if (shardMarker)
        {
            var material = stable ? stableShardMaterial : unstableShardMaterial;
            if (material) shardMarker.sharedMaterial = material;
            Tint(shardMarker, damaged ? new Color(.85f, .003f, .018f, .4f)
                : stable ? new Color(1f, .003f, .012f, 1f) : new Color(.94f, .003f, .022f, .8f), stable ? .3f : .15f);
        }

        Color red = new Color(.7f, .035f, .018f), amber = new Color(1f, .38f, .025f);
        Color green = new Color(.12f, .85f, .3f), releasedColor = new Color(.15f, .55f, 1f);
        if (statusLamps != null)
            for (int i = 0; i < statusLamps.Length; i++)
            {
                Color color = damaged ? red : released ? releasedColor : stable ? green : amber;
                if (PresentedState == CapsuleState.ReconstructedUnstable && i < 3
                    && (stabilizedSystems & (CapsuleSubsystem)(1 << i)) != 0) color = green;
                Tint(statusLamps[i], color, sectorAvailable ? 1.1f : .15f);
            }
        Tint(releaseButton, PresentedState == CapsuleState.StableLocked ? green : new Color(.18f, .025f, .015f), .3f);
    }

    void Tint(Renderer target, Color color, float emission)
    {
        if (!target) return;
        if (block == null) block = new MaterialPropertyBlock();
        target.GetPropertyBlock(block);
        block.SetColor(BaseColor, color);
        block.SetColor(EmissionColor, new Color(color.r, color.g, color.b, 1f) * emission);
        target.SetPropertyBlock(block);
        block.Clear();
    }
}
