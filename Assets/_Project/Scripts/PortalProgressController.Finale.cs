using UnityEngine;

public partial class PortalProgressController
{
    public PortalFinaleController Finale { get; private set; }
    public bool AllReactionsSettled => Count == 3 && settled && PurpleSettled && RedSettled
        && purpleReaction && !purpleReaction.Playing && redReaction && !redReaction.Playing
        && (!framePulse || !framePulse.IsPlaying);

    void PrepareFinale()
    {
        Finale = GetComponent<PortalFinaleController>();
        if (!Finale) Finale = gameObject.AddComponent<PortalFinaleController>();
        var authored = transform.Find("FirstCycle_Authored");
        Finale.Initialize(this, activePortal, inactivePortal, new[] { blueCrackRenderer,
            purpleReaction ? transform.Find("PortalCracks/Crack_Purple")?.GetComponent<SpriteRenderer>() : null,
            redReaction ? transform.Find("PortalCracks/Crack_Red")?.GetComponent<SpriteRenderer>() : null },
            new[] { blueVfxAnchor,
                authored ? authored.Find("Socket_Future_Right/VFXAnchor") : null,
                authored ? authored.Find("Socket_Future_Top/VFXAnchor") : null });
    }

    // Activation and opening are different moments. Delivery never writes this flag.
    internal void SetFinaleOpen(bool value) { IsActive = value; }
}
