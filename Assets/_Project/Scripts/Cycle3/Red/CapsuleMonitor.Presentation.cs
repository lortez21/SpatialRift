using System.Collections.Generic;
using TMPro;
using UnityEngine;

public sealed partial class CapsuleMonitor
{
    sealed class TypeEntry
    {
        public TextMeshPro text;
        public float size;
        public int role, colorRole;
    }
    readonly List<TypeEntry> typography = new List<TypeEntry>();
    readonly Dictionary<Material,int> themeMaterials = new Dictionary<Material,int>();
    CapsuleMonitorStyle appliedStyle;
    int appliedStyleRevision = -1;
    CapsuleLabPresenter releasePresenter;
    RedCycleDirector monitorDirector;
    string releasePhaseKey;
    string shardPresentationKey;

    Color[] ThemeColors() => new[] { Ink,Card,Raised,Edge,Muted,White,Accent,RedLight,Green };
    int ColorRole(Color color)
    {
        var colors=ThemeColors();
        for(int i=0;i<colors.Length;i++)if(colors[i]==color)return i;
        return -1;
    }
    void BindPalette(Material material,Color color)
    {
        int role=ColorRole(color);
        if(role>=0)themeMaterials[material]=role;
    }
    float TypeScale(int role) => !style ? 1 : role==0 ? style.titleScale : role==1 ? style.labelScale : role==2 ? style.detailScale : style.numberScale;
    void RegisterTypography(TextMeshPro text,float size)
    {
        int role=text.name=="Actual number"?3:text.name=="Title"||text.name=="Main task"?0:size>=.18f?1:2;
        typography.Add(new TypeEntry {text=text,size=size,role=role,colorRole=ColorRole(text.color)});
        text.fontSize=size*TypeScale(role);
    }
    void SetTypographySize(TextMeshPro text,float size)
    {
        foreach(var entry in typography)if(entry.text==text){entry.size=size;text.fontSize=size*TypeScale(entry.role);return;}
    }
    void UpdateTypography()
    {
        int revision=style?style.Revision:0;
        if(!built||appliedStyle==style&&appliedStyleRevision==revision)return;
        appliedStyle=style;appliedStyleRevision=revision;
        var colors=ThemeColors();
        foreach(var entry in typography)
        {
            if(!entry.text)continue;
            entry.text.font=style&&style.font?style.font:uiFont?uiFont:kit.font;
            entry.text.fontSize=entry.size*TypeScale(entry.role);
            if(entry.colorRole>=0)entry.text.color=colors[entry.colorRole];
        }
        foreach(var pair in themeMaterials)
            if(pair.Key){pair.Key.SetColor("_BaseColor",colors[pair.Value]);pair.Key.SetColor("_Color",colors[pair.Value]);}
        RefreshTexts();DrawSteps();
        if(Current==Screen.Stabilize)Draw();else DrawOverview();
        releasePhaseKey=null;
        shardPresentationKey=null;
    }

    // Read-only presentation of the local release mechanism. No timers, commands or progress authority here.
    void DrawRelease()
    {
        if(!releasePresenter)releasePresenter=GetComponent<CapsuleLabPresenter>();
        if(!releasePresenter)releasePresenter=FindFirstObjectByType<CapsuleLabPresenter>(FindObjectsInactive.Include);
        string phase=releasePresenter&&releasePresenter.ReleaseRunning?releasePresenter.Phase:"ready";
        if(releasePhaseKey==phase)return;
        releasePhaseKey=phase;
        if(phase=="ready"){RefreshTexts();return;}
        title.text="Открытие капсулы";statusLabel.text="ВЫПОЛНЯЕТСЯ";statusLabel.color=White;
        string detail;
        switch(phase)
        {
            case "confirm": detail="Команда выпуска принята";break;
            case "calm": detail="Остановка гироскопа";break;
            case "lock 1": detail="Отпирание замка 1 из 3";break;
            case "lock 2": detail="Отпирание замка 2 из 3";break;
            case "lock 3": detail="Отпирание замка 3 из 3";break;
            case "vent": detail="Сброс давления";break;
            case "slide": detail="Отвод защитной оболочки";break;
            case "stabilise": detail="Подготовка осколка";break;
            default: detail="Последовательность выпуска";break;
        }
        Task("Дождитесь открытия",detail,"…","Выпуск выполняется · Повторное нажатие не требуется");
        Paint(actionBadge,Edge);
    }

    void DrawShardStatus()
    {
        if(!monitorDirector)monitorDirector=GetComponent<RedCycleDirector>();
        if(!monitorDirector)monitorDirector=FindFirstObjectByType<RedCycleDirector>(FindObjectsInactive.Include);
        var shard=monitorDirector?monitorDirector.redShard:null;
        if(!shard)return;
        string key=shard.State.ToString();
        if(shardPresentationKey==key)return;
        shardPresentationKey=key;
        RefreshTexts();
        switch(shard.State)
        {
            case PhaseShardSequence.ShardState.Held:
                statusLabel.text="В РУКЕ";
                Task("Удерживайте осколок","Держите Grip в течение 2 секунд","Grip","Осколок готовится к передаче");break;
            case PhaseShardSequence.ShardState.Returning:
                statusLabel.text="ВОЗВРАТ";
                Task("Осколок возвращается","Дождитесь его возвращения в капсулу","…","После возврата осколок можно взять снова");break;
            case PhaseShardSequence.ShardState.Preparing:
            case PhaseShardSequence.ShardState.Slipping:
            case PhaseShardSequence.ShardState.Signaling:
                statusLabel.text="ПОДГОТОВКА";
                Task("Подготовка передачи","Осколок соединяется с порталом","…","Дождитесь отправки осколка");break;
            case PhaseShardSequence.ShardState.Flying:
            case PhaseShardSequence.ShardState.Approaching:
            case PhaseShardSequence.ShardState.Inserting:
            case PhaseShardSequence.ShardState.Inserted:
                statusLabel.text="ПЕРЕДАЧА";
                Task("Осколок направляется к порталу","Ожидается подтверждение приёма","…","Следуйте к порталу");break;
        }
    }
}
