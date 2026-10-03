using UnityEngine;

/// <summary>Four reusable source objects. MR presentation selects a subset separately.</summary>
public sealed class ScientistLorePropSet : MonoBehaviour
{
    public Transform researchBinder,energyFlask,portalBlueprints,researcherBadge;
    public Transform[] Props=>new[]{researchBinder,energyFlask,portalBlueprints,researcherBadge};
}
