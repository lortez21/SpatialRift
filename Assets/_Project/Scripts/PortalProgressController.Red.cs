using UnityEngine;

/// <summary>Cycle 3 extension: red registration in the top centre socket (Crack_Red). Blue and purple behaviour untouched.</summary>
public partial class PortalProgressController
{
    [Header("Red shard (cycle 3)")]
    [SerializeField] private PortalShardReaction redReaction;

    public bool RedRegistered => (registeredMask & 4) != 0;
    public bool RedCrackVisible => redReaction && redReaction.CrackVisible;
    public bool RedSettled => redReaction && redReaction.Settled;
    public PortalShardReaction RedReaction => redReaction;
    public int RegisteredMask => registeredMask;

    void SetRedArrivalCue(float amount) { if (redReaction && !RedRegistered) redReaction.SetArrivalCue(amount); }
    void PlayRedReaction() { if (redReaction) redReaction.Play(framePulse); }
}
