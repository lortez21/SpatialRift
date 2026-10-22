using UnityEngine;

/// <summary>Build-safe references to the purchased, unmodified portal family.</summary>
public sealed class PortalFinaleAssetResources : ScriptableObject
{
    public GameObject fullPrefab;
    public GameObject loopPrefab;
    public float revealClock = 2f;
    public float handoffClock = 5.4f;
    public float stableClock = 6.4f;
    public float loopWarmup = 1.6f;
}
