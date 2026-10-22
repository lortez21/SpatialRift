using UnityEngine;
using TMPro;
using System.Collections.Generic;

public sealed partial class CapsuleMonitor
{
    public float AtlasShellFraction { get; private set; }
    readonly float[] atlasBoltFractions = new float[3];
    public float AtlasBoltFraction(int topToBottom) => topToBottom >= 0 && topToBottom < 3 ? atlasBoltFractions[topToBottom] : 0;
    readonly List<int>[] atlasBoltMembers = { new List<int>(), new List<int>(), new List<int>() };
    CapsuleStateView atlasView;

    static void AtlasText(TextMeshPro label,string value)
    { if(label && label.text != value)label.text=value; }

    void SyncAtlas()
    {
        if(!damageRoot || !UsesAtlas)return;
        string heading;
        switch(Current)
        {
            case Screen.Idle:heading="Контейнер\n03";break;
            case Screen.Diagnostic:heading="Проверка\nсистем";break;
            case Screen.AwaitPhase:heading="Контейнер\nповреждён";break;
            case Screen.Complete:heading=releasePresenter&&releasePresenter.ReleaseRunning?"Открытие\nкапсулы":"Выпуск\nразрешён";break;
            case Screen.Released:heading="Капсула\nоткрыта";break;
            default:heading="Сектор\nвосстановлен";break;
        }
        AtlasText(damageTitle,heading);
        AtlasText(damageBody,body.text);
        AtlasText(damageAction,taskTitle.text);
        AtlasText(damageHint,hint.text);
        bool damaged=Current==Screen.AwaitPhase;
        bool complete=Current==Screen.Complete||Current==Screen.Released||Current==Screen.Delivered;
        var accent=damaged?RedLight:complete?Green:White;
        AtlasText(atlasCategory,damaged?"ФАЗОВОЕ СМЕЩЕНИЕ":statusLabel.text);
        atlasCategory.color=accent;damageHint.color=hint.color;
        Paint(atlasAccent,accent);Paint(atlasRailAccent,accent);
        if(atlasKey.text!=actionBadgeText.text)
        {
            AtlasText(atlasKey,actionBadgeText.text);
            SetTypographySize(atlasKey,actionBadgeText.text.Length>1?.13f:.22f);
        }
        for(int i=0;i<3;i++)
        {
            AtlasText(damageValues[i],summaryValues[i].text);
            damageValues[i].color=summaryValues[i].color;
            Paint(atlasAnchors[i],summaryValues[i].color);
        }
        int step=Current==Screen.Idle||Current==Screen.Diagnostic?0:damaged?1:3;
        for(int i=0;i<4;i++)
        {
            bool done=i<step||Current==Screen.Delivered;
            Paint(atlasSteps[i],done?Green:i==step?RedLight:Edge);
            atlasStepLabels[i].color=i==step?White:Muted;
        }
        AtlasText(atlasFigureLabel,Current==Screen.Diagnostic?"01 / ПРОВЕРКА КОНТУРОВ":complete?"01 / СОСТОЯНИЕ МЕХАНИЗМА":"01 / СХЕМА КОНСТРУКЦИИ");
    }

    static float AtlasTravel(Vector3 current,Vector3 closed,Vector3 open)
    {
        var axis=open-closed;
        return axis.sqrMagnitude<.0000001f?0:Mathf.Clamp01(Vector3.Dot(current-closed,axis)/axis.sqrMagnitude);
    }

    void BindAtlasMotion()
    {
        if(!releasePresenter)releasePresenter=GetComponent<CapsuleLabPresenter>();
        if(!releasePresenter)releasePresenter=FindFirstObjectByType<CapsuleLabPresenter>(FindObjectsInactive.Include);
        var view=releasePresenter?releasePresenter.view:null;
        if(!view || atlasView==view)return;
        atlasView=view;
        // Cache every bolt in each physical lock group, then sort the groups by actual height.
        // The release sequence is bottom to top; drawing index 0 is the top, not 'Lock_1'.
        for(int i=0;i<3;i++)atlasBoltMembers[i].Clear();
        for(int i=0;i<view.lockBolts.Length;i++)
        {
            var bolt=view.lockBolts[i];if(!bolt)continue;
            for(int group=0;group<3;group++)
                if(bolt.name.Contains("Lock_"+(group+1)+"_"))atlasBoltMembers[group].Add(i);
        }
        float GroupHeight(List<int> members)
        {float y=0;foreach(int index in members)y+=view.lockBolts[index].position.y;return members.Count==0?float.NegativeInfinity:y/members.Count;}
        for(int i=0;i<3;i++)for(int j=i+1;j<3;j++)
        {
            if(GroupHeight(atlasBoltMembers[j])>GroupHeight(atlasBoltMembers[i]))
            {var swap=atlasBoltMembers[i];atlasBoltMembers[i]=atlasBoltMembers[j];atlasBoltMembers[j]=swap;}
        }
    }

    void DrawAtlasMotion()
    {
        if(!atlasFigure||!UsesAtlas)return;
        BindAtlasMotion();
        bool release=Current==Screen.Complete||Current==Screen.Released||Current==Screen.Delivered;
        atlasFigure.localScale=release?new Vector3(.86f,.90f,1):Vector3.one;
        atlasFigure.localPosition=release?new Vector3(.019f,.001f,0):Vector3.zero;
        atlasGhost.gameObject.SetActive(Current==Screen.AwaitPhase);
        atlasScan.gameObject.SetActive(Current==Screen.Diagnostic);
        if(Current==Screen.Diagnostic)
        {
            float scan=diagStarted<0?0:Mathf.Clamp01((Time.time-diagStarted)/3.6f);
            atlasScan.localPosition=new Vector3(0,Mathf.Lerp(.124f,-.113f,scan),-.007f);
        }
        AtlasShellFraction=atlasView&&atlasView.carriage
            ?AtlasTravel(atlasView.carriage.localPosition,atlasView.closedCarriagePosition,atlasView.openCarriagePosition):0;
        atlasShell.localPosition=new Vector3(-.095f*AtlasShellFraction,0,0);
        for(int i=0;i<3;i++)
        {
            float t=1;bool known=atlasView&&atlasBoltMembers[i].Count>0;
            foreach(int bolt in atlasBoltMembers[i])
            {
                if(!atlasView||bolt>=atlasView.lockBolts.Length||bolt>=atlasView.engagedBoltPositions.Length||bolt>=atlasView.retractedBoltPositions.Length||!atlasView.lockBolts[bolt]){known=false;break;}
                t=Mathf.Min(t,AtlasTravel(atlasView.lockBolts[bolt].localPosition,atlasView.engagedBoltPositions[bolt],atlasView.retractedBoltPositions[bolt]));
            }
            atlasBoltFractions[i]=known?t:float.NaN;
            atlasBolts[i].gameObject.SetActive(known);
            atlasBolts[i].localPosition=known?new Vector3(t*.014f,-t*.0018f,0):Vector3.zero;
        }
        if(!monitorDirector)monitorDirector=GetComponent<RedCycleDirector>();
        var shard=monitorDirector?monitorDirector.redShard:null;
        bool inCapsule=Current!=Screen.Delivered;
        if(Current==Screen.Released&&shard)
            inCapsule=shard.State==PhaseShardSequence.ShardState.Available||shard.State==PhaseShardSequence.ShardState.Materializing;
        atlasCore.gameObject.SetActive(inCapsule);
    }
}
