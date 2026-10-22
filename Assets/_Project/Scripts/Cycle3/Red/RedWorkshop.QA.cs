#if UNITY_EDITOR
using System.Linq;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>Editor-only read access for the synthetic QA driver (never compiled into Android). The QA operates the
/// real XRI interactables exposed here (manual select / controller motion); it never calls the rule callbacks.</summary>
public sealed partial class RedWorkshop
{
    public Transform QASocket(string name) => sockets.FirstOrDefault(s => s.name == name)?.anchor;
    public bool QASocketOccupied(string name) => sockets.FirstOrDefault(s => s.name == name)?.occupant;
    public RedDrag[] QALegs => legs;
    public RedDrag QALevel => levelKnob;
    public RedDrag QALid => lidDrag;
    public RedDrag QALever => lever;
    public RedPress[] QALatches => latches;
    public RedPress QAPressPlate => pressPlate;
    public RedDrag QADeviceLid => deviceLid;
    public RedDrag QACrank => deviceCrank;
    public RedDrag[] QAGyroRings => gyroRings;
    public RedDrag QAGyroTwist => gyroTwist;
    public RedDrag[] QAPowerCollars => powerSegs;
    public RedPress QAPowerLatch => powerLatch;
    public RedDrag QACoolValve => coolValve;
    public RedDrag QACoolPump => coolPump;
    public RedDrag[] QAPistons => pistons;
    public RedDrag[] QARingGrips => ringGrips;
    public RedDrag[] QAShellLatches => shellLatches;
    public RedPress[] QAClamps => clamps;
    public XRSimpleInteractable[] QACarrierHandles => carrierHandles;
    public XRSimpleInteractable QACoreTouch => coreTouch;
    public Transform QACore => core;
    public Transform QACradle => cradle;
    public Transform QACarrier => carrier;
    public RedPress QATransferToggle => transferToggle;
    public Transform QATransferModule => wing;
    public bool QACarrierParked => CarrierParked;
    public Vector3 QAParkingCradle => wing.TransformPoint(carrierHome+cradle.localPosition);
    public float QATransferBlend => transferBlend;
    public Transform[] QAStands => stands;
    public Transform QAPort => port;
    public Transform QAEjectTray => ejectTray;
    public bool QADiagnosing => diagnosing != null;
    public string QACoreState => coreState.ToString();
    public Transform QACompletionPanel => completionPanel;
    public Transform QAStatusPanel => statusPanel;
    public string QAGuideTitle => guideHeading ? guideHeading.text : "";
    public string QAGuideCount => statusCount ? statusCount.text : "";
    public Transform QAGuideTarget => guideTarget;
    public string QAGuideDetail => statusHint ? statusHint.text : "";
    public Transform QAGuideSecondaryTarget => guideSecondTarget;
    public bool QAGuideCursorVisible => guideCursor && guideCursor.gameObject.activeInHierarchy;
    public bool QAGuideSecondaryVisible => guideSecondCursor && guideSecondCursor.gameObject.activeInHierarchy;
    public string QAGuideCursorLabel => guideCursorText ? guideCursorText.text : "";
    public Transform QAGuideDestination => guideDestination?.anchor;
    public bool QAGuideDeviceCompleted => guideDeviceCompleted;
    public RedDiag QAGuideDiagnosticResult => diagResult;
    public string QADiagnosticResult => diagnosticResultText ? diagnosticResultText.text : "";
    public string QADiagnosticPart => diagnosticPartText ? diagnosticPartText.text : "";
}
#endif
