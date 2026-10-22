using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public sealed partial class RedWorkshop
{
    RedPress transferToggle;
    TextMeshPro transferToggleLabel;
    bool transferPending, transferMoving, transferTarget;
    float transferBlend, transferClearTime, nextTransferHands;
    string transferBlock = "";
    XRBaseInteractor[] transferHands = new XRBaseInteractor[0];
    readonly Dictionary<XRBaseInteractable,int> transferMasks = new Dictionary<XRBaseInteractable,int>();
    // Includes the occupied carrier handles, shell and deck, with a little room for fingers.
    static readonly Bounds TransferSweep = new Bounds(new Vector3(0,1.02f,-.47f),new Vector3(1.16f,.90f,.58f));
    public bool TransferModuleBusy => transferPending || transferMoving;
    public bool TransferModuleReady => P.transferModuleDeployed && !TransferModuleBusy && wing && wing.gameObject.activeInHierarchy;
    bool TransferModuleStowed => !P.transferModuleDeployed && !TransferModuleBusy;
    bool CarrierParked => carrier && Vector3.Distance(carrier.localPosition,carrierHome)<.13f
        && Quaternion.Angle(carrier.localRotation,Quaternion.identity)<35f;

    void BuildTransferModuleControl()
    {
        Skin(wing,"Transfer deck",artGraphite,new Vector3(0,-.022f,0),new Vector3(1.02f,.044f,.44f),.012f);
        Skin(wing,"Transfer non-slip mat",artRubber,new Vector3(0,.003f,0),new Vector3(.98f,.006f,.40f),.01f);
        foreach(float x in new[]{-.43f,.43f})
            Skin(wing,"Cantilever rail",artAlloy,new Vector3(x,-.06f,.15f),new Vector3(.03f,.065f,.35f),.004f);
        foreach(float x in new[]{-.16f,.16f})
        {
            Skin(wing,"Carrier parking support",artAlloy,new Vector3(x,.072f,-.17f),new Vector3(.025f,.14f,.035f),.004f);
            Skin(wing,"Carrier parking pad",artRubber,new Vector3(x,.145f,-.17f),new Vector3(.055f,.014f,.045f),.003f);
        }
        var parking = RedShapes.Text("Carrier parking label",wing,kit.font,"ПЕРЕНОСЧИК",.16f,new Vector2(.30f,.035f),new Vector3(0,.017f,-.195f),RedKit.White);
        parking.transform.localRotation=Quaternion.Euler(65,0,0);
        Skin(station,"Module switch mounting arm",artAlloy,new Vector3(.46f,.765f,-.47f),new Vector3(.03f,.04f,.42f),.005f);
        var control=RedShapes.Node("Core module control",station,new Vector3(.46f,.79f,-.69f));
        Skin(control,"Control housing",artAlloy,Vector3.zero,new Vector3(.17f,.09f,.04f),.008f);
        var cap=Skin(control,"Control key",kit.redPaint,new Vector3(0,0,-.024f),new Vector3(.14f,.062f,.016f),.005f).transform;
        transferToggle=RedPress.Make(control.gameObject,cap,RedShapes.BoxCol(control.gameObject,new Vector3(0,0,-.02f),new Vector3(.17f,.09f,.05f)));
        transferToggle.pressOffset=new Vector3(0,0,.006f);
        transferToggle.label="core module switch";
        transferToggle.Pressed+=_=>RequestTransferModule();
        transferToggleLabel=RedShapes.Text("Module button label",cap,kit.font,"МОДУЛЬ",.19f,new Vector2(.13f,.047f),new Vector3(0,0,-.009f),RedKit.White);
        dissolveOnSeal.Add(wing.gameObject);
        dissolveOnSeal.Add(control.gameObject);
        wing.gameObject.SetActive(false);
    }

    void RequestTransferModule()
    {
        if(P.containerSealed || transferMoving)return;
        if(transferPending)
        {
            transferPending=false;transferClearTime=0;transferBlock="";
            Log("tabletop module request cancelled");RefreshAll();return;
        }
        if(P.coreInstalled && !P.transferModuleDeployed){Hint(transferToggle,"Ядро установлено. Завершите герметизацию контейнера.",3);return;}
        if(!P.ContainerAssembled){Hint(transferToggle,"Модуль ядра доступен после сборки контейнера.",3);return;}
        if(P.transferModuleDeployed && !P.coreInstalled){Hint(transferToggle,"Сначала перенесите ядро через I и II в контейнер.",3);return;}
        transferTarget=!P.transferModuleDeployed;
        if(!transferTarget && !CarrierParked){Hint(transferToggle,"Верните пустой переносчик на передние упоры модуля.",3);return;}
        transferPending=true; transferClearTime=0;
        transferBlock="Уберите руки из зоны модуля.";
        Click(transferToggle,transferToggle.LastInteractor);
        RefreshAll();
    }

    string TransferObstruction()
    {
        if(AnythingHeld || transferToggle.Simple.isSelected || transferMasks.Keys.Any(x=>x && x.isSelected))
            return "Отпустите предметы и рукояти. Уберите руки от площадки.";
        if(diagnosing || items.Any(x=>x && x.Moving) || CoreCarried || coreState==CoreState.Returning)
            return "Дождитесь остановки деталей и прибора.";
        if(!transferTarget && !CarrierParked)return "Верните переносчик на передние упоры и отпустите.";
        foreach(var item in items)
        {
            if(!item || !item.gameObject.activeInHierarchy || item.Seat!=null)continue;
            if(OnRepairPad(item))return "Верните «"+Name((RedPart)item.part)+"» с площадки на держатель.";
            // Use the actual part geometry, not only the pivot, for loose parts crossing the swept volume.
            if(TrayGeometryBounds(item.transform,station.worldToLocalMatrix*item.transform.localToWorldMatrix,null,out var bounds)
                && TransferSweep.Intersects(bounds))return "Уберите «"+Name((RedPart)item.part)+"» из зоны модуля на держатель.";
        }
        if(Time.unscaledTime>=nextTransferHands)
        {
            nextTransferHands=Time.unscaledTime+.4f;
            transferHands=FindObjectsByType<XRBaseInteractor>(FindObjectsSortMode.None);
        }
        foreach(var hand in transferHands)
            if(hand && hand.isActiveAndEnabled && TransferSweep.Contains(station.InverseTransformPoint(RedInput.RayOf(hand).origin)))
                return "Уберите руки от площадки — модуль ждёт свободного пространства.";
        return "";
    }

    void UpdateTransferModule(float dt)
    {
        if(!transferToggle)return;
        transferToggleLabel.text=transferPending?"ОТМЕНА":transferMoving?"ЖДИТЕ":P.transferModuleDeployed?"УБРАТЬ":P.coreInstalled?"ГОТОВО":"МОДУЛЬ";
        if(!TransferModuleBusy)return;
        transferBlock=TransferObstruction();
        if(transferBlock.Length>0){transferClearTime=0;return;}
        transferClearTime+=dt;
        if(transferClearTime<.25f)return;
        if(transferPending)
        {
            transferPending=false; transferMoving=true;
            transferMasks.Clear();
            foreach(var control in wing.GetComponentsInChildren<XRBaseInteractable>(true))
            {transferMasks[control]=control.interactionLayers.value;control.interactionLayers=0;}
            // Never relocate a selected object. Closing was explicitly requested with the empty carrier parked.
            if(!transferTarget){carrier.localPosition=carrierHome;carrier.localRotation=Quaternion.identity;}
            repairSurface.gameObject.SetActive(false);
            SetTransferModulePose(); wing.gameObject.SetActive(true);
        }
        transferBlend=Mathf.MoveTowards(transferBlend,transferTarget?1:0,dt/ .65f);
        SetTransferModulePose();
        if(Mathf.Abs(transferBlend-(transferTarget?1:0))>.0001f)return;
        P.transferModuleDeployed=transferTarget;transferMoving=false;
        foreach(var pair in transferMasks)if(pair.Key)pair.Key.interactionLayers=pair.Value;
        transferMasks.Clear();
        wing.gameObject.SetActive(transferTarget);
        repairSurface.gameObject.SetActive(!transferTarget);
        lastCradle=cradle.position;speedSmoothed=0;
        Log(transferTarget?"tabletop core module deployed":"tabletop core module stowed");
        RefreshAll();
    }
    void SetTransferModulePose()
        =>wing.localPosition=new Vector3(0,TableTop-.24f*(1-Mathf.SmoothStep(0,1,transferBlend)),RepairZ);

    void RestoreTransferModule()
    {
        // Old session records had no module flag, but an unfinished extraction must remain accessible.
        if(P.shellDocked && !P.coreInstalled)P.transferModuleDeployed=true;
        if(P.containerSealed)P.transferModuleDeployed=false;
        transferPending=transferMoving=false;transferBlend=P.transferModuleDeployed?1:0;
        SetTransferModulePose();
        wing.gameObject.SetActive(P.transferModuleDeployed);
        repairSurface.gameObject.SetActive(!P.transferModuleDeployed && !P.containerSealed);
        lastCradle=cradle.position;speedSmoothed=0;
    }

    GuideStep TransferGuide()
    {
        if(TransferModuleBusy)return G(transferBlock.Length>0?"Освободите площадку":transferTarget?"Подготовка модуля":"Убираем модуль",
            transferBlock.Length>0?transferBlock:"Не подносите руки к движущейся площадке.","ЖДИТЕ",P.coreInstalled?"04 · Уборка модуля":"03 · Модуль переноса ядра",
            help:transferPending?"Кнопка ОТМЕНА · отменить ожидание":null);
        if(!P.transferModuleDeployed)return G("Подготовьте модуль ядра","Освободите площадку ремонта. Нажмите МОДУЛЬ на переднем краю справа.","TRIGGER","03 · Перенос ядра",transferToggle);
        if(!CarrierParked || AnythingHeld)return G("Верните переносчик","Поставьте пустой переносчик на передние упоры модуля и отпустите обе рукояти.","2 РУКИ","Ядро установлено · освободите доступ к замкам",carrier);
        return G("Освободите доступ к замкам","Нажмите УБРАТЬ на переднем краю справа. Отведите руки от модуля.","TRIGGER","04 · Подготовка к герметизации",transferToggle);
    }
}
