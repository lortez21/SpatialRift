using UnityEngine;

/// <summary>Cycle 2 extension: purple registration in the right socket. Blue behaviour is untouched.</summary>
public partial class PortalProgressController
{
    [Header("Later shards (cycle 2+)")]
    [SerializeField] private PortalShardReaction purpleReaction;
    private int armedMask;

    public bool PurpleRegistered => (registeredMask & 2) != 0;
    public bool PurpleCrackVisible => purpleReaction && purpleReaction.CrackVisible;
    public bool PurpleSettled => purpleReaction && purpleReaction.Settled;
    public PortalShardReaction PurpleReaction => purpleReaction;

    /// <summary>Called by a shard sequence once its physical shard is actually seated. Never registers by itself.</summary>
    public void ArmShardArrival(ShardId id)
    {
        if (id != ShardId.Blue) armedMask |= 1 << (int)id;
    }

    public void SetShardArrivalCue(ShardId id, float amount)
    {
        if (id == ShardId.Blue) { SetBlueArrivalCue(amount); return; }
        if (id == ShardId.Purple && purpleReaction && !PurpleRegistered) purpleReaction.SetArrivalCue(amount);
        if (id == ShardId.Red) SetRedArrivalCue(amount);
    }

    bool LaterShardAllowed(int bit) => (armedMask & bit) != 0 && (registeredMask & (bit >> 1)) != 0;

    void PlayLaterShardReaction(ShardId id)
    {
        if (id == ShardId.Purple && purpleReaction) purpleReaction.Play(framePulse);
        if (id == ShardId.Red) PlayRedReaction();
    }
}
