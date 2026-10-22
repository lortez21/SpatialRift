using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>World-locked instrument UI and local affordances. Reads puzzle state; never completes a step.</summary>
public sealed partial class RedWorkshop
{
    readonly List<Material> guideMaterials = new List<Material>();
    Material guideDark, guideCard, guideRed, guideWhite, guideMuted;
    TextMeshPro guideHeading, guideControl, guideControlHelp, guideStepLabel;
    Transform guideCursor, guideTarget, guideSecondCursor, guideSecondTarget; RedDrag guideDrag;
    LineRenderer guideLeader, guideSecondLeader; TextMeshPro guideCursorText, guideSecondText;
    Socket guideDestination;
    bool guideBuilt, guideDeviceCompleted; float guideUpdateAt;
#if UNITY_EDITOR
    // Review fixtures may use a different camera than the XR rig. Never included in a device build.
    public Transform EditorGuidanceEye { get; private set; }
    public void EditorSetGuidanceEye(Transform eye)
    {
        EditorGuidanceEye = eye;
        if (!guideBuilt) return;
        guideUpdateAt = 0;
        UpdateWorkshopGuidance();
        UpdateGuideTarget();
    }
#endif
    static readonly Color GuideInk = new Color(.90f, .94f, .96f);
    static readonly Color GuideSecondary = new Color(.49f, .58f, .62f);
    readonly struct GuideStep
    {
        public readonly string title, detail, control, count, cue, help;
        public readonly Transform target, second; public readonly RedDrag drag; public readonly Socket destination;
        public GuideStep(string title, string detail, string control, string count, Transform target = null, RedDrag drag = null,
            Transform second = null, string cue = null, string help = null, Socket destination = null)
        { this.title = title; this.detail = detail; this.control = control; this.count = count; this.target = target; this.drag = drag;
          this.second = second; this.cue = cue; this.help = help; this.destination = destination; }
    }

    Material GuideMaterial(string name, Color color)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "C3 E / " + name };
        m.SetColor("_BaseColor", color); guideMaterials.Add(m); return m;
    }
    void ReleaseGuideMaterials() { foreach (var m in guideMaterials) if (m) Destroy(m); guideMaterials.Clear(); }
    TextMeshPro GuideText(string name, string value, float size, Vector2 box, Vector3 pos, Color color)
    {
        var t = RedShapes.Text(name, statusPanel, kit.font, value, size, box, pos, color);
        t.alignment = TextAlignmentOptions.MidlineLeft; t.fontStyle = FontStyles.Normal;
        t.textWrappingMode = TextWrappingModes.Normal; t.overflowMode = TextOverflowModes.Ellipsis;
        return t;
    }
    void PlaceGuideText(TextMeshPro t, float size, Vector2 box, Vector3 pos, Color color)
    {
        t.fontSize = size; t.rectTransform.sizeDelta = box; t.transform.localPosition = pos;
        t.alignment = TextAlignmentOptions.MidlineLeft; t.fontStyle = FontStyles.Normal;
        t.textWrappingMode = TextWrappingModes.Normal; t.overflowMode = TextOverflowModes.Ellipsis; t.color = color;
    }
    void BuildWorkshopGuidance()
    {
        guideDark = GuideMaterial("graphite", new Color(.008f, .014f, .018f));
        guideCard = GuideMaterial("inset", new Color(.024f, .036f, .043f));
        guideRed = GuideMaterial("crimson", new Color(.80f, .015f, .052f));
        guideWhite = GuideMaterial("mark", new Color(.78f, .87f, .90f));
        guideMuted = GuideMaterial("divider", new Color(.12f, .18f, .21f));
        statusPanel.Find("Plate").GetComponent<Renderer>().sharedMaterial = guideDark;
        foreach (var pip in stagePips) pip.gameObject.SetActive(false);
        PlaceGuideText(statusTitle, .20f, new Vector2(.60f,.032f), new Vector3(-.105f,.147f,-.006f), GuideSecondary);
        statusTitle.text = "R–03   /   СБОРКА КОНТЕЙНЕРА";
        guideStepLabel = GuideText("Chapter", "", .20f, new Vector2(.18f,.032f), new Vector3(.32f,.147f,-.006f), GuideSecondary);
        guideStepLabel.alignment = TextAlignmentOptions.MidlineRight;
        RedShapes.Box("Header divider", statusPanel, guideMuted, new Vector3(0,.122f,-.004f), new Vector3(.81f,.001f,.001f));
        guideHeading = GuideText("Current operation", "", .40f, new Vector2(.81f,.062f), new Vector3(0,.080f,-.006f), GuideInk);
        PlaceGuideText(statusHint, .29f, new Vector2(.81f,.082f), new Vector3(0,.008f,-.006f), GuideInk);
        RedShapes.Box("Control inset", statusPanel, guideCard, new Vector3(0,-.084f,-.003f), new Vector3(.81f,.066f,.002f));
        RedShapes.Box("Control accent", statusPanel, guideRed, new Vector3(-.402f,-.084f,-.006f), new Vector3(.004f,.055f,.001f));
        guideControl = GuideText("Control badge", "GRIP", .27f, new Vector2(.145f,.048f), new Vector3(-.31f,-.084f,-.007f), GuideInk);
        guideControlHelp = GuideText("Gesture", "", .23f, new Vector2(.57f,.052f), new Vector3(.105f,-.084f,-.007f), GuideSecondary);
        PlaceGuideText(statusCount, .215f, new Vector2(.81f,.033f), new Vector3(0,-.146f,-.006f), GuideSecondary);
        // Two world-locked locators only when the operation really needs both hands.
        BuildGuideCursor("Current grip locator", out guideCursor, out guideCursorText, out guideLeader);
        BuildGuideCursor("Second grip locator", out guideSecondCursor, out guideSecondText, out guideSecondLeader);
        // Exposed red tabs on the original rotary pivots. Keep the same interactable/collider objects and state rules.
        for (int i=0;i<legs.Length;i++)
        {
            var leg=legs[i]; var grip=leg.transform;
            grip.localPosition = new Vector3(.14f, 0, -.055f);
            RedShapes.Box("Exposed support tab arm", leg.pivot, kit.metal, new Vector3(.07f,0,-.055f), new Vector3(.14f,.012f,.022f));
            RedShapes.Box("Exposed support tab", grip, kit.redPaint, Vector3.zero, new Vector3(.056f,.02f,.038f));
            var numeral=RedShapes.Text("Support number", grip, kit.font, (i+1).ToString(), .13f, new Vector2(.03f,.025f), new Vector3(0,.012f,0), GuideInk);
            numeral.transform.localRotation=Quaternion.Euler(90,0,0);
        }
        // A larger, high-contrast level target and a visible red grasp surface on its regulator.
        var vial=levelVial.transform.parent;
        var target=vial.Find("Vial ring"); if(target) { target.localScale=Vector3.one*1.4f; target.GetComponent<Renderer>().sharedMaterial=guideWhite; }
        bubble.localScale*=1.25f; bubble.GetComponent<Renderer>().sharedMaterial=guideRed;
        RedShapes.Cyl("Level regulator grip", levelKnob.pivot, kit.redPaint, new Vector3(0,.018f,0), .047f,.015f);
        completionPanel.Find("Plate").GetComponent<Renderer>().sharedMaterial=guideDark;
        completionPanel.Find("Title").GetComponent<TextMeshPro>().text="Контейнер восстановлен";
        completionPanel.Find("Title").GetComponent<TextMeshPro>().fontSize=.30f;
        completionPanel.Find("Return").GetComponent<TextMeshPro>().text="Удерживайте X\nВернуться в лабораторию";
        completionPanel.Find("Return").GetComponent<TextMeshPro>().fontSize=.24f;
        guideBuilt=true;
    }

    void BuildGuideCursor(string name, out Transform cursor, out TextMeshPro text, out LineRenderer leader)
    {
        cursor = RedShapes.Node(name, root, Vector3.zero);
        RedShapes.Box("Label back", cursor, guideDark, new Vector3(0,0,.003f), new Vector3(.24f,.046f,.003f));
        RedShapes.Box("Current operation accent", cursor, guideRed, new Vector3(-.116f,0,-.001f), new Vector3(.004f,.036f,.002f));
        text = RedShapes.Text("Grip label", cursor, kit.font, "ВЗЯТЬ · GRIP", .19f, new Vector2(.222f,.039f), new Vector3(.003f,0,-.001f), GuideInk);
        text.textWrappingMode = TextWrappingModes.NoWrap;
        leader = RedShapes.Line("Grip locator stem", cursor, guideWhite, .0014f, Color.white, Vector3.zero, Vector3.zero);
        leader.useWorldSpace = true;
        cursor.gameObject.SetActive(false);
    }

    void UpdateWorkshopGuidance()
    {
        if(Time.unscaledTime<guideUpdateAt)return;
        guideUpdateAt=Time.unscaledTime+.12f;
        statusPanel.gameObject.SetActive(!completionPanel.gameObject.activeSelf);
        var step=ReadGuideStep();
        if(guideHeading.text!=step.title)guideHeading.text=step.title;
        if(statusHint.text!=step.detail)statusHint.text=step.detail;
        guideControl.text=step.control;
        guideControlHelp.text=step.help ?? (step.control=="TRIGGER" ? "Указательный палец · нажмите" : step.control=="2 РУКИ" ? "Grip на обеих рукоятях" : step.control=="X" ? "Левый контроллер · удерживайте" : step.control=="GRIP" ? "Боковая кнопка · удерживайте и двигайте" : "Дождитесь завершения");
        if(step.drag && step.drag.RemoteHeld) guideControlHelp.text=step.drag.remoteLiftDegreesPerMetre!=0
            ? "Удерживайте Grip · кисть вверх / вниз" : step.drag.mode==RedDrag.Mode.Rotary
                ? "Удерживайте Grip · вращайте кисть" : "Удерживайте Grip · тяните рукоять";
        statusCount.text=step.count;
        int chapter=P.containerSealed?4:P.coreInstalled?4:P.ContainerAssembled?3:P.frameLocked?2:1;
        guideStepLabel.text=chapter.ToString("00")+" / 04";
        guideTarget=step.target; guideDrag=step.drag; guideSecondTarget=step.second; guideDestination=step.destination;
        guideCursorText.text=step.cue ?? (step.control=="TRIGGER"?"НАЖАТЬ":step.control=="2 РУКИ"?"ВЗЯТЬ · GRIP":guideDrag?
            (guideDrag.mode==RedDrag.Mode.Rotary?"ПОВЕРНУТЬ":"ПОТЯНУТЬ"):step.control=="GRIP"?"ВЗЯТЬ · GRIP":step.control);
        guideSecondText.text="ВЗЯТЬ · GRIP";
        if(hints.All(h=>Time.time>=h.Value.until))Feedback=step.title+". "+step.detail;
    }
    void UpdateGuideTarget()
    {
        if(!guideCursor)return;
        var cam=Camera.main;
        var eye=cam?cam.transform:null;
#if UNITY_EDITOR
        if(EditorGuidanceEye)eye=EditorGuidanceEye;
#endif
        bool show=GuideTargetVisible(guideTarget,eye);
        UpdateStorageFocus(show?guideTarget:null);
        PlaceGuideCursor(guideCursor,guideLeader,guideTarget,eye,show);
        PlaceGuideCursor(guideSecondCursor,guideSecondLeader,guideSecondTarget,eye,GuideTargetVisible(guideSecondTarget,eye));
    }

    bool GuideTargetVisible(Transform target, Transform eye)
    {
        if (!target || !target.gameObject.activeInHierarchy || P.containerSealed || !eye
            || Vector3.Distance(eye.position,target.position)>=2.5f) return false;
        // Once a handle is held, leave the OTHER hand's locator visible. Socket locators survive item pickup.
        var control=target.GetComponent<XRBaseInteractable>();
        return !control || !control.isSelected;
    }
    void PlaceGuideCursor(Transform cursor, LineRenderer leader, Transform target, Transform eye, bool show)
    {
        cursor.gameObject.SetActive(show); if(!show)return;
        var item=target.GetComponent<RedGrabItem>();
        var collider=item ? item.PickupBodyColliders.FirstOrDefault(c=>c && c.enabled) : target.GetComponent<Collider>();
        var point=collider?collider.bounds.center:target.position;
        // Keep the plate beside the action, not across the cartridge pattern or pressure marks.
        float labelSide=Vector3.Dot(point-station.TransformPoint(new Vector3(0,1.1f,-.2f)),eye.right)>=0?1:-1;
        cursor.position=point+Vector3.up*.18f+eye.right*(labelSide*.16f);
        if(guideTarget && guideSecondTarget && Vector3.Distance(guideTarget.position,guideSecondTarget.position)<.30f)
        {
            var other=target==guideTarget?guideSecondTarget:guideTarget;
            float side=Vector3.Dot(target.position-other.position,eye.right)>=0?1:-1;
            cursor.position+=eye.right*(side*.14f); // Close shell grips need separate, non-overlapping labels.
        }
        cursor.rotation=Quaternion.LookRotation(cursor.position-eye.position);
        leader.SetPosition(0,cursor.position-Vector3.up*.026f);
        leader.SetPosition(1,point+Vector3.up*.008f);
    }

    GuideStep G(string title,string detail,string control,string count,Component target=null,RedDrag drag=null,
        Component second=null,string cue=null,string help=null,Socket destination=null)
        =>new GuideStep(title,detail,control,count,target?target.transform:null,drag,second?second.transform:null,cue,help,destination);
    GuideStep ReadGuideStep()
    {
        var p=P;
        string parts=$"Восстановлено {p.RepairedCount}/5 узлов  ·  Проверено деталей: {p.DiagnosedCount}";
        if(p.containerSealed)return SealPresentationDone?G("Контейнер готов","Контейнер восстановлен. Вернитесь в лабораторию.","X","Следующий этап · стабилизация капсулы"):G("Герметизация","Дождитесь завершения герметизации контейнера.","ПРОВЕРКА","04 · Герметизация");
        var held=items.FirstOrDefault(it=>it && it.Held);
        if(TransferModuleBusy)return TransferGuide();
        if(held)return GuideHeldPart(held,parts);
        if(!p.frameDocked)return G("Установите основание","Возьмите складной каркас. Поставьте в круглое гнездо стола и отпустите.","GRIP","01 · Подготовка каркаса",Item(RedPart.Frame));
        if(!p.frameLocked)
        {
            int n=p.legs.Count(v=>v); string count=$"Опоры {n}/3  ·  Уровень: "+(p.levelled?"выставлен":"не выставлен");
            if(n<3){int i=System.Array.FindIndex(p.legs,v=>!v);return G("Разложите опоры",$"Возьмите красную ручку {i+1}. Отогните опору вниз до упора и отпустите.","GRIP",count,legs[i],legs[i]);}
            return G("Выровняйте основание","Поверните красный регулятор: точка должна попасть в центр светлого кольца. Отпустите.","GRIP",count,levelKnob,levelKnob);
        }
        // Device state takes precedence over the suggested part: players may inspect parts in any order.
        if(diagnosing)return G("Проверяем компонент",Name((RedPart)diagnosing.part)+" · дождитесь остановки прибора.","ПРОВЕРКА",parts);
        var loaded=deviceSocket.occupant;
        if(loaded)
        {
            if(!guideDeviceCompleted && (p.diag[loaded.part]==RedDiag.Unknown || p.Repaired((RedPart)loaded.part)))
            {
                if(deviceLid.value>8)return G("Закройте прибор","Опустите красную рукоять спереди прибора. Тянуться за деталь не нужно.","GRIP",Name((RedPart)loaded.part),deviceLid,deviceLid,cue:"РУКОЯТЬ ВНИЗ");
                return G("Проверните рукоятку","Вращайте переднюю рукоятку: два оборота вперёд. Можно взять её лучом и вращать кисть.","GRIP",$"Диагностика · {Mathf.Clamp(deviceCrank.TotalPositive/360f,0,2):F1} / 2 оборота",deviceCrank,deviceCrank);
            }
            var result=guideDeviceCompleted?diagResult:p.diag[loaded.part];
            string verdict=Name((RedPart)loaded.part)+" · "+(result==RedDiag.Healthy?"исправна":result==RedDiag.Rejected?"непригодна":"нужен ремонт");
            if(deviceLid.value<70)return G("Откройте прибор",verdict+".\n"+(result==RedDiag.Rejected?"Рукоять вверх — деталь уйдёт в лоток.":"Рукоять вверх. Достаньте деталь."),"GRIP",parts,deviceLid,deviceLid,cue:"РУКОЯТЬ ВВЕРХ");
            return G("Достаньте компонент",verdict+".\nВозьмите за корпус, а не за подвижные регуляторы.","GRIP",parts,loaded,cue:"ЗА КОРПУС");
        }
        foreach(var part in new[]{RedPart.Gyro,RedPart.Power,RedPart.Cooling,RedPart.Pressure})
        {
            if(Installed(part))continue;
            if(p.diag[(int)part]==RedDiag.Unknown)return GuideDiagnosis(part,parts);
            if(!p.Repaired(part))return GuideRepair(part,parts);
            if(part==RedPart.Gyro)return p.gyroInstalled?G("Зафиксируйте гироскоп","Поверните гироскоп в основании до щелчка, затем отпустите.","GRIP",parts,gyroTwist,gyroTwist):G("Установите гироскоп","Опустите отремонтированный гироскоп в центр каркаса и отпустите.","GRIP",parts,Item(part));
            return G("Установите картридж","Вставьте «"+Name(part)+"» в гнездо с таким же символом и отпустите.","GRIP",parts,Item(part));
        }
        if(!p.lidClosed)return G("Закройте оболочку","Опустите верхнюю крышку контейнера до упора.","GRIP","Узлы установлены",lidDrag,lidDrag,cue:"ОПУСТИТЕ");
        if(p.preLatch.Any(v=>!v)){int i=System.Array.FindIndex(p.preLatch,v=>!v);return G("Защёлкните крышку","Нажмите три красных фиксатора на корпусе.","TRIGGER",$"Защёлки {p.preLatch.Count(v=>v)}/3",latches[i]);}
        if(!p.ringMounted)
        {
            if(p.diag[(int)RedPart.Ring]==RedDiag.Unknown)return GuideDiagnosis(RedPart.Ring,parts);
            if(!p.ringRepaired){int i=System.Array.FindIndex(p.ringPins,v=>!v);return G("Восстановите кольцо","Подберите штифт по форме отверстия. Вставьте его и отпустите.","GRIP",$"Штифты {p.ringPins.Count(v=>v)}/3",Item(new[]{RedPart.PinTriangle,RedPart.PinCircle,RedPart.PinDiamond}[i]));}
            return G("Наденьте кольцо","Поднесите восстановленное кольцо к верхней части контейнера и отпустите.","GRIP",parts,Item(RedPart.Ring));
        }
        if(!p.coreInstalled && !TransferModuleReady || p.coreInstalled && !TransferModuleStowed)return TransferGuide();
        if(!p.shellDocked)return G("Подготовьте ядро","Поставьте кристаллическую оболочку в левый держатель модуля перед вами.","GRIP","03 · Перенос ядра",Item(RedPart.Shell));
        if(p.clamps.Any(v=>!v)){int i=System.Array.FindIndex(p.clamps,v=>!v);return G("Зажмите оболочку","Нажмите оба боковых зажима держателя оболочки.","TRIGGER",$"Зажимы {p.clamps.Count(v=>v)}/2",clamps[i]);}
        if(!p.shellOpen)return GuidePair("Раскройте оболочку","Разведите обе защёлки одновременно в стороны.",shellLatches[0].Simple,shellLatches[1].Simple,"Ядро нельзя брать голыми руками");
        if(!p.coreInstalled)
        {
            if(coreState==CoreState.Returning)return G("Ядро возвращается","Дождитесь возвращения ядра на последнюю подставку.","ПРОВЕРКА","Контрольная точка сохранена");
            int hands=carrierHolders.Count(h=>h!=null);
            if(hands<2)return GuidePair("Возьмите переносчик","Удерживайте обе изолированные рукояти.",carrierHandles[0],carrierHandles[1],"Маршрут: I · II · контейнер");
            if(CoreCarried)return G("Перенесите ядро",p.coreCheckpoint<0?"Плавно опустите переносчик с ядром на подставку I.":p.coreCheckpoint==0?"Плавно опустите переносчик на подставку II.":"Опустите ядро в центральное гнездо контейнера.","2 РУКИ","Хват 2/2 · держите ровно, без резких движений",NextTarget,cue:"ОПУСТИТЕ",help:"Удерживайте оба Grip до установки");
            if(!captureArmed)return G("Отведите переносчик","Ядро осталось на подставке. Отведите пустую чашу, затем подведите обратно к ядру.","2 РУКИ","Хват 2/2 · ядро на подставке",cradle,cue:"ОТВЕДИТЕ",help:"Не отпускайте обе рукояти");
            return G("Подхватите ядро","Подведите пустую чашу переносчика сверху к ядру.","2 РУКИ","Хват 2/2 · двигайтесь плавно",core,cue:"ПОДВЕДИТЕ",help:"Удерживайте оба Grip");
        }
        if(!p.lidPressed)return G("Прижмите крышку","Нажмите на верхнюю прижимную площадку контейнера.","TRIGGER","04 · Герметизация",pressPlate);
        if(p.finalLatches<3)return G("Закройте замки по порядку","Нажимайте фиксаторы по меткам: I, затем II, затем III.","TRIGGER",$"Замки {p.finalLatches}/3",latches[p.finalLatches]);
        if(!p.ringTight)return GuidePair("Затяните кольцо","Поверните кольцо обеими руками до фиксации.",ringGrips[0].Simple,ringGrips[1].Simple,"04 · Герметизация");
        return G("Заблокируйте контейнер","Переведите рычаг в положение LOCK и отпустите.","GRIP","Последнее действие",lever,lever);
    }

    GuideStep GuidePair(string title,string motion,XRBaseInteractable a,XRBaseInteractable b,string count)
    {
        int hands=(a.isSelected?1:0)+(b.isSelected?1:0);
        return G(title,hands==1?"Не отпускайте первую рукоять. Возьмите вторую свободной рукой.":hands==0?"Возьмите обе отмеченные рукояти. "+motion:motion,
            "2 РУКИ",$"Хват {hands}/2  ·  "+count,a,second:b,help:hands==2?"Оба Grip удерживать · двигайте руками":"Grip на каждой рукояти");
    }
    GuideStep GuideHeldPart(RedGrabItem item,string count)
    {
        // Follow the actual held object, not the recommended order. Prefer installation to an optional recheck.
        Socket target=null;
        foreach(var socket in sockets)
        {
            if(socket.occupant || !socket.anchor.gameObject.activeInHierarchy || socket.open!=null&&!socket.open() || !socket.accepts(item))continue;
            if(target==null || target==deviceSocket && socket!=deviceSocket)target=socket;
        }
        if(target!=null)
        {
            // Release uses the nearest open socket BEFORE acceptance. Do not claim ready over an overlapping wrong one.
            var nearest=sockets.Where(s=>!s.occupant && (s.open==null||s.open()) && s.anchor.gameObject.activeInHierarchy
                && Vector3.Distance(item.transform.position,s.anchor.position)<s.radius)
                .OrderBy(s=>Vector3.Distance(item.transform.position,s.anchor.position)).FirstOrDefault();
            bool ready=nearest==target;
            if(target==deviceSocket && P.Repaired((RedPart)item.part) && !ready)
                return G("Компонент восстановлен","Можно проверить ещё раз или вернуть на держатель до сборки.","GRIP",Name((RedPart)item.part),
                    target.anchor,cue:"ПРОВЕРКА",help:"Повторная диагностика · по желанию",destination:target);
            return G(ready?"Отпустите компонент":"Поднесите к гнезду",Name((RedPart)item.part)+(target==deviceSocket?" · в открытый диагностический прибор.":" · к отмеченному месту установки."),
                "GRIP",count,target.anchor,cue:ready?"ОТПУСТИТЕ":"СЮДА",help:ready?"Отпустите Grip — деталь займёт гнездо":"Удерживайте Grip · поднесите к метке",destination:target);
        }
        var part=(RedPart)item.part;
        if(Diagnosable(part) && P.diag[item.part]==RedDiag.Unknown && !deviceSocket.occupant && deviceLid.value<70)
            return G("Откройте прибор","Держите деталь одной рукой. Другой поднимите переднюю красную рукоять.","GRIP",Name(part),deviceLid,deviceLid,cue:"РУКОЯТЬ ВВЕРХ");
        if(!TransferModuleStowed)return G("Верните компонент","Верните деталь на подписанный держатель. Площадка занята модулем ядра.","GRIP",Name(part),help:"Поднесите к своему держателю · отпустите Grip");
        return G("Положите компонент","Отпустите над площадкой РЕМОНТ. Или верните на подписанный держатель.","GRIP",Name(part),repairSurface,cue:"ПОЛОЖИТЕ СЮДА",help:"Площадка подсветится · отпустите Grip");
    }
    GuideStep GuideDiagnosis(RedPart part,string count)
    {
        if(deviceLid.value<70)return G("Откройте прибор","Возьмите красную рукоять спереди прибора и поднимите руку.","GRIP","Следующий компонент: "+Name(part),deviceLid,deviceLid,cue:"РУКОЯТЬ ВВЕРХ");
        return G("Проверьте компонент","Найдите «"+Name(part)+"». Поместите в открытый прибор справа и отпустите.","GRIP",count,Item(part));
    }
    GuideStep GuideRepair(RedPart part,string count)
    {
        var item=Item(part);
        if(item.Moving)return G("Дождитесь детали","Деталь перемещается к безопасному месту.","ПРОВЕРКА",count);
        if(!OnTray(item))return G("Подготовьте место ремонта","Возьмите «"+Name(part)+"» за корпус и положите на площадку РЕМОНТ у переднего края стола.","GRIP",count,item,cue:"ЗА КОРПУС");
        if(part==RedPart.Gyro){int i=System.Array.FindIndex(P.gyroRingLocked,v=>!v);return G("Настройте гироскоп","Поворачивайте кольца: совместите метки с неподвижным указателем.","GRIP",$"Кольца {P.gyroRingLocked.Count(v=>v)}/3",gyroRings[i],gyroRings[i]);}
        if(part==RedPart.Power){int i=System.Array.FindIndex(P.powerSegments,v=>Mathf.Abs(Wrap180(v))>1);return i<0?G("Зафиксируйте питание","Молния совмещена. Нажмите боковой фиксатор картриджа.","TRIGGER",count,powerLatch):G("Восстановите питание","Поворачивайте сегменты картриджа, чтобы собрать непрерывную молнию.","GRIP",count,powerSegs[i],powerSegs[i]);}
        if(part==RedPart.Cooling)return Mathf.Abs(P.coolingValve-180)>1?G("Откройте охлаждение","Поверните клапан картриджа к символу снежинки.","GRIP",count,coolValve,coolValve):G("Прокачайте охлаждение","Двигайте рукоять насоса полностью вверх и вниз.","GRIP",$"Полные ходы {Mathf.Min(P.coolingStrokes,4)}/4",coolPump,coolPump);
        int piston=System.Array.FindIndex(P.pistons,v=>v<.55f||v>.72f); piston=Mathf.Max(0,piston);
        return G("Выровняйте давление","Подтягивайте три штока понемногу к светлой метке. Не допускайте сильного перекоса.","GRIP",count,pistons[piston],pistons[piston]);
    }
}
