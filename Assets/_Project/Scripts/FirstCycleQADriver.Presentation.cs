#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public sealed partial class FirstCycleQADriver
{
    public static bool CaptureStage3Screenshots=false;
    const string ScreenshotDirectory="C:/Users/lugov/Documents/Codex/2026-09-29/unity-play-mode-markdown-unity-hierarchy/outputs/Flight_UI_Screenshots";
    bool NoOldHUD()=>!FindObjectsByType<Transform>(FindObjectsSortMode.None).Any(t=>t.name=="Phase guidance"||t.name=="X hold progress")
        && !eye.GetComponentsInChildren<TMP_Text>(true).Any();
    IEnumerator Stage3Locked(RealityShiftController reality)
    {
        var holo=FindFirstObjectByType<TomographStatusHologram>();Check(holo!=null,"Stage3 hologram component authored");
        Check(NoOldHUD(),"Stage3 no camera production HUD in laboratory");
        Check(holo.State==TomographStatusHologram.Status.Locked&&holo.StatusText=="Калибровка недоступна.","Stage3 locked status and italic text");
        Check(holo.Display&&Vector3.Distance(holo.Display.position,holo.transform.position)>.24f&&Vector3.Distance(holo.Display.position,holo.transform.position)<.26f,"Stage3 hologram floats 0.25m above emitter");
        Check(holo.GetComponentsInChildren<Collider>(true).Length==0,"Stage3 hologram cannot block movement or rays");
        Check(Mathf.Abs(holo.Display.localScale.x-1.35f)<.0001f,"tomograph display increased exactly 35 percent");
        int denied=holo.DenialCount;var ring=puzzle.Rings[0];int step=ring.CurrentStep;
        ring.GetComponent<RingXRInput>().EditorTriggerPress();yield return null;
        Check(holo.DenialCount==denied+1&&ring.CurrentStep==step&&NoOldHUD(),"Stage3 locked ring attempt gives local feedback only");
    }
    IEnumerator Stage3CaptureLocked()
    {var holo=FindFirstObjectByType<TomographStatusHologram>();if(holo)yield return Capture("01_Locked_Tomograph",holo.Display.position-holo.transform.up*.01f,holo.transform.rotation,.56f);}
    IEnumerator Stage3Missing(RealityShiftController reality)
    {
        var panel=reality.GetComponent<MRGuidancePanel>();yield return Until(()=>panel.State==MRGuidancePanel.PanelState.MissingRoom,2,"Stage3 missing Room Setup panel");
        Check(panel.MainText=="Требуется настройка комнаты."&&!panel.PanelRoot.IsChildOf(eye.transform),"Stage3 room failure is local panel, not HUD");
        float distance=Vector3.Distance(panel.PanelRoot.position,eye.transform.position);Check(distance>1.2f&&distance<1.5f,"Stage3 missing room fallback at safe reading distance");
        Check(reality.GetComponent<ScientistLoreEchoes>().ActiveCount==0,"Stage3 no lore duplicates on failed entry");
    }
    IEnumerator Stage3Network(RealityShiftController reality)
    {
        yield return null;var panel=reality.GetComponent<MRGuidancePanel>();var lore=reality.GetComponent<ScientistLoreEchoes>();
        Check(NoOldHUD(),"Stage3 no camera production HUD in Reality");
        Check(panel.IsVisible&&panel.PlacementSide==PhasePanelPlacement.Side.Right,"Stage3 panel uses right wall space");
        Check(Mathf.Abs(panel.PanelRoot.localScale.x-1.35f)<.0001f&&Vector2.Distance(MRGuidancePanel.WorldSize,new Vector2(.432f,.2835f))<.0001f,"MR panel increased exactly 35 percent, 43.2 x 28.35 cm");
        Check(PhasePanelPlacement.Choose(false,true)==PhasePanelPlacement.Side.Left&&PhasePanelPlacement.Choose(false,false)==PhasePanelPlacement.Side.Unavailable,"Stage3 placement handles occupied right / no side space");
        Check(PhasePanelPlacement.Fits(new Rect(-1,-1,2,2),Vector2.zero,MRGuidancePanel.WorldSize)&&!PhasePanelPlacement.Fits(new Rect(-1,-1,2,2),new Vector2(.79f,0),MRGuidancePanel.WorldSize),"enlarged panel bounds fit inside wall margin");
        panel.EditorForceLeft=true;panel.EditorReposition();Check(panel.PlacementSide==PhasePanelPlacement.Side.Left,"Stage3 visible left-side preview fallback");panel.EditorForceLeft=false;panel.EditorReposition();
        Vector3 p=panel.PanelRoot.position;Quaternion q=panel.PanelRoot.rotation;Vector3 e=eye.transform.position;Quaternion er=eye.transform.rotation;
        eye.transform.position+=Vector3.right*.12f;eye.transform.rotation*=Quaternion.Euler(0,15,0);yield return null;
        Check(Vector3.Distance(p,panel.PanelRoot.position)<.00001f&&Quaternion.Angle(q,panel.PanelRoot.rotation)<.001f,"Stage3 panel stays world locked as head moves");eye.transform.SetPositionAndRotation(e,er);
        Check(panel.PanelRoot.GetComponentsInChildren<Collider>(true).Length==0&&!panel.PanelRoot.GetComponentsInChildren<Graphic>(true).Any(g=>g.raycastTarget)&&panel.PanelRoot.GetComponentsInChildren<GraphicRaycaster>(true).Length==0,"Stage3 panel intercepts no gameplay rays");
        Check(panel.State==MRGuidancePanel.PanelState.Searching&&panel.CurrentSprite==panel.phaseAnchors&&panel.MainText=="Активируйте фазовые якоря.","Stage3 searching PNG and exact instruction");
        Check(panel.CompletedNodes==0&&panel.NodeUpdates==0,"Stage3 progress nodes start empty");
        Check(lore.ActiveCount==3&&lore.Instance&&lore.sourcePrefab.Props.Length==4,"Stage3 three echoes from reusable four-object set");
        Check(lore.Instance.GetComponentsInChildren<Collider>(true).Length==0&&lore.Instance.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable>(true).Length==0,"Stage3 lore has no colliders, grabbing or interactors");
        Check(lore.brightness<=.15f,"Stage3 echo brightness stays below active target intensity");
        reality.network.EditorInput(-1,false);yield return null;
        yield return Capture("02_Anchor_Panel",panel.PanelRoot.position,panel.PanelRoot.rotation,.50f);
        var anomaly=reality.network.AnomalyPose;yield return Capture("05_Lore_Echoes",anomaly.position+Vector3.up*.05f,anomaly.rotation*Quaternion.Euler(0,180,0),1.35f);
        var binder=lore.ActiveProps[0];var bounds=binder.GetComponentInChildren<Renderer>().bounds;
        foreach(var renderer in binder.GetComponentsInChildren<Renderer>())bounds.Encapsulate(renderer.bounds);
        Debug.Log("[Stage3QA] Lore binder bounds "+bounds+" rotation "+binder.localEulerAngles+" scale "+binder.lossyScale+" normal "+anomaly.rotation*Vector3.forward);
        yield return Capture("07_Lore_Binder_Closeup",bounds.center,anomaly.rotation*Quaternion.Euler(0,180,0),.40f);
        reality.network.EditorReleaseInput();
    }
    void Stage3Charge(PhaseCalibrationNetwork network,int index)
    {
        var panel=FindFirstObjectByType<MRGuidancePanel>();if(!panel)return;
        Check(Mathf.Abs(panel.DisplayedProgress-(index==PhaseCalibrationNetwork.CoreIndex?network.CoreProgress:network.AnchorProgress))<.04f,"Stage3 UI reads actual gameplay charge "+index);
        Check(index==PhaseCalibrationNetwork.CoreIndex?panel.CurrentSprite==panel.stabilizeCore&&panel.State==MRGuidancePanel.PanelState.Core:panel.CurrentSprite==panel.holdTrigger&&panel.State==MRGuidancePanel.PanelState.Holding,"Stage3 correct hover / core illustration "+index);
    }
    void Stage3Nodes(PhaseCalibrationNetwork network,int count)
    {var panel=FindFirstObjectByType<MRGuidancePanel>();if(panel)Check(panel.CompletedNodes==count&&panel.NodeUpdates==count,"Stage3 panel counts each node exactly once "+count);}
    IEnumerator Stage3Core(RealityShiftController reality)
    {var panel=reality.GetComponent<MRGuidancePanel>();Check(panel.MainText=="Стабилизируйте ядро.","Stage3 exact core instruction");yield return Capture("03_Core_Panel",panel.PanelRoot.position,panel.PanelRoot.rotation,.50f);}
    IEnumerator Stage3Won(RealityShiftController reality)
    {
        yield return new WaitForSeconds(.9f);var panel=reality.GetComponent<MRGuidancePanel>();var lore=reality.GetComponent<ScientistLoreEchoes>();
        Check(panel.State==MRGuidancePanel.PanelState.Calibrated&&panel.XBadgeVisible&&panel.MainText=="Удерживайте X, чтобы вернуться.","Stage3 green completion panel and separate X badge");
        Check(lore.Dissolved&&lore.ActiveCount==0,"Stage3 lore drawn into core and dissolved");
        Check(reality.StateEventCount>5,"Stage3 future monitor state events available without a monitor");
        yield return Capture("06_Calibrated_Panel",panel.PanelRoot.position,panel.PanelRoot.rotation,.5f);
    }
    IEnumerator Stage3Returned(RealityShiftController reality)
    {
        var holo=FindFirstObjectByType<TomographStatusHologram>();Check(holo.State==TomographStatusHologram.Status.Unlocking,"Stage3 return starts hologram unlock transition");
        yield return new WaitForSeconds(.8f);
        Check(holo.State==TomographStatusHologram.Status.Calibrated&&holo.UnlockCount==1&&holo.StatusText=="Калибровка подтверждена.","Stage3 one green calibrated hologram");
        Check(!reality.GetComponent<MRGuidancePanel>().IsVisible&&reality.GetComponent<ScientistLoreEchoes>().ActiveCount==0,"Stage3 MR presentation fades on return");
        yield return Capture("04_Calibrated_Tomograph",holo.Display.position-holo.transform.up*.01f,holo.transform.rotation,.56f);
    }
    IEnumerator Stage3Completed()
    {
        var holo=FindFirstObjectByType<TomographStatusHologram>();if(!holo)yield break;
        Check(holo.State==TomographStatusHologram.Status.Completed,"Stage3 scanning event completes hologram");yield return new WaitForSeconds(2.2f);
        Check(holo.IsFaded&&!holo.Display.gameObject.activeSelf,"Stage3 hologram fades before shard focus");
    }
    IEnumerator Capture(string name,Vector3 target,Quaternion facing,float distance)
    {
        if(!CaptureStage3Screenshots)yield break;
        System.IO.Directory.CreateDirectory(ScreenshotDirectory);
        Vector3 p=eye.transform.position;Quaternion q=eye.transform.rotation;bool enabledPose=poseDriver&&poseDriver.enabled;
        try
        {
            if(poseDriver)poseDriver.enabled=false;
            eye.transform.SetPositionAndRotation(target-facing*Vector3.forward*distance,facing);ShowGame();
            yield return new WaitForSecondsRealtime(.4f);yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(ScreenshotDirectory+"/"+name+".png");yield return new WaitForEndOfFrame();
            Debug.Log("[Stage3QA] Screenshot "+name+".png (Editor framed game camera, not Quest).");
        }
        finally{eye.transform.SetPositionAndRotation(p,q);if(poseDriver)poseDriver.enabled=enabledPose;}
    }
    IEnumerator CaptureFlightFrame(BlueShardGrabSequence.ShardState state)
    {
        yield return new WaitForSeconds(state==BlueShardGrabSequence.ShardState.Flying?1.4f:.2f);
        if(!CaptureStage3Screenshots||!followFlight||shard.State!=state)yield break;
        System.IO.Directory.CreateDirectory(ScreenshotDirectory);
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(ScreenshotDirectory+"/Flight_"+state+".png");
    }
    public void PreviewStage3Hologram(){var h=FindFirstObjectByType<TomographStatusHologram>();View(h.transform.position+h.transform.up*.25f-h.transform.forward*.65f,h.transform.position+h.transform.up*.25f);ShowGame();}
    public void PreviewStage3Panel(){var p=FindFirstObjectByType<MRGuidancePanel>();if(p&&p.IsVisible)View(p.PanelRoot.position-p.PanelRoot.forward*.55f,p.PanelRoot.position);ShowGame();}
    public void PreviewStage3Left(){var p=FindFirstObjectByType<MRGuidancePanel>();if(p&&p.IsVisible){p.EditorForceLeft=!p.EditorForceLeft;p.EditorReposition();PreviewStage3Panel();}}
}
#endif
