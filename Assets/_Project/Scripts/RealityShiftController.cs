using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using Unity.XR.CoreUtils;
using Meta.XR.MRUtilityKit;

[DisallowMultipleComponent]
[DefaultExecutionOrder(50)]
public sealed partial class RealityShiftController : MonoBehaviour
{
    public enum RealityLayer { Laboratory, TransitionToReality, Reality, TransitionToLaboratory, ReturningHome, Home }
    public enum CalibrationStage { NotRequested, ShiftRequired, Anchors, BarrierOpen, Stabilizing, Calibrated, RingsUnlocked, BlueInserted }
    public XROrigin origin;
    public RingPuzzleController puzzle;
    public BlueShardGrabSequence shard;
    public PortalProgressController portal;
    public LabPhaseDissolve dissolve;
    public PhaseCalibrationNetwork network;
    public MRUK roomUtility;
    public ARCameraManager arCamera;
    public TMPro.TMP_FontAsset guidanceFont; // Retained serialized reference; presentation owns text.
    public event Action StateChanged;
    public event Action<float> HoldChanged;
    public int StateEventCount { get; private set; }
    public float holdSeconds=.4f;
    public float transitionSeconds=1.0f;
    public float approachDistance=2.7f;
    public RealityLayer Layer { get; private set; }
    public CalibrationStage Stage { get; private set; }
    public float HoldProgress { get; private set; }
    public int TransitionCount { get; private set; }
    public bool RoomUnavailable { get; private set; }
    public bool LoadingRoom { get; private set; }
    public int AutomaticSetupRequests { get; private set; }
    bool automaticSetupAttempted;
    public enum RoomFlow { Idle, Permission, Loading, NeedsSetup, SettingUp, ChooseDirection, Ready, Error }
    public RoomFlow RoomState { get; private set; }
    public string RoomStatus { get; private set; }
    public string RoomActionLabel => RoomState==RoomFlow.NeedsSetup?"Настроить комнату":RoomState==RoomFlow.ChooseDirection?"Разместить передо мной":"Повторить загрузку";
    public Pose GuidancePose { get; private set; }
    public bool HasGuidancePose { get; private set; }
    public bool IsEditorPassthrough { get; private set; }
    public string Message { get; private set; }
    public Vector3 OriginShiftError { get; private set; }
    public float OriginAngleError { get; private set; }
    public bool IsTransitioning => Layer==RealityLayer.TransitionToReality||Layer==RealityLayer.TransitionToLaboratory||Layer==RealityLayer.ReturningHome;
    InputAction primary;
    LocomotionProvider[] locomotion;
    bool[] locomotionEnabled;
    Camera eye;
    CameraClearFlags clearFlags;
    Color background;
    bool hdr,post;
    UniversalAdditionalCameraData cameraData;
    bool latched;
    float messageUntil;
    string transientMessage;
    RealityLayer publishedLayer;
    CalibrationStage publishedStage;
    bool publishedUnavailable, publishedLoading;
    string publishedMessage;
    float publishedHold=-1;
    Renderer[] ringVisuals;
    MaterialPropertyBlock ringBlock;
    Coroutine loadRoutine;
    System.Threading.Tasks.Task<MRUK.LoadDeviceResult> roomLoad;
#if !UNITY_EDITOR && UNITY_ANDROID
    bool appPaused,capturePending,captureLeftApp;
#endif
    Vector3 shiftPosition;
    Quaternion shiftRotation;
    // Additional Reality tasks (cycle 2+). The blue calibration stays the built-in default
    // phase; with no registered/active phase every code path below is the original one.
    static readonly System.Collections.Generic.List<IRealityPhase> phases=new System.Collections.Generic.List<IRealityPhase>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetPhases()=>phases.Clear();
    public static void RegisterPhase(IRealityPhase phase){if(phase!=null&&!phases.Contains(phase))phases.Add(phase);}
    public static void UnregisterPhase(IRealityPhase phase){phases.Remove(phase);}
    public static int RegisteredPhaseCount=>phases.Count;
    public IRealityPhase ActivePhase { get; private set; }
    public bool PhaseReady=>ActivePhase!=null?ActivePhase.Ready:network.Ready;
    public const string NoPhaseSignal="Фазовый сигнал не обнаружен";
    /// <summary>X was held but no shift happened (no task nearby / blocked). Presentation only.</summary>
    public event Action<string> ShiftDenied;
    public int DeniedCount { get; private set; }
    public string LastDenial { get; private set; }
    Color defaultPhaseColor;
    Material defaultParticleMaterial;
#if UNITY_EDITOR
    bool qaPrimaryEnabled,qaPrimary;
    public bool EditorMissingSurfaces;
    public MRUKRoom EditorRoomOverride;
    public void EditorPrimary(bool value){qaPrimaryEnabled=true;qaPrimary=value;}
    public void EditorReleasePrimary(){qaPrimaryEnabled=false;}
    public string EditorPrimaryControls=>string.Join(", ",primary.controls.Select(c=>c.path));
#endif

    void Awake()
    {
        eye=origin.Camera;cameraData=eye.GetComponent<UniversalAdditionalCameraData>();
        primary=new InputAction("SpatialRift Phase Shift",InputActionType.Button,"<XRController>{LeftHand}/primaryButton");
        locomotion=origin.GetComponentsInChildren<LocomotionProvider>(true);
        ringVisuals=puzzle.GetComponentsInChildren<MeshRenderer>(true);
        ringBlock=new MaterialPropertyBlock();
        network.CalibratedOnce+=OnCalibrated;
        if(arCamera)arCamera.enabled=false;
        defaultPhaseColor=dissolve.phaseColor;defaultParticleMaterial=dissolve.particleMaterial;
    }
    void OnEnable()=>primary?.Enable();
    void OnDisable(){primary?.Disable();}
    void Start()
    {
        puzzle.SetInteractionEnabled(false);SetRingLight(.08f);
        Message="Подойдите к томографу.";
    }
    void Update()
    {
        TryRestoreFinalLocomotion();
        if (FinalReturnInProgress || RunCompleted) { HoldProgress=0; PublishPresentation(); return; }
        if(Layer==RealityLayer.Laboratory&&Stage==CalibrationStage.NotRequested)
        {
            Vector3 delta=eye.transform.position-puzzle.transform.position;delta.y=0;
            if(delta.magnitude<approachDistance){Stage=CalibrationStage.ShiftRequired;Hint("Калибровочный сигнал отсутствует в текущем слое реальности.\nУдерживайте X, чтобы выполнить фазовый сдвиг.",7);}
        }
        if(Stage==CalibrationStage.RingsUnlocked&&portal.Count==1)Stage=CalibrationStage.BlueInserted;
        if(Layer==RealityLayer.Reality&&!network.Calibrated&&network.Ready)
            Stage=network.BarrierOpen?(network.CoreProgress>0?CalibrationStage.Stabilizing:CalibrationStage.BarrierOpen):CalibrationStage.Anchors;
        bool held=primary.IsPressed();
#if UNITY_EDITOR
        held|=Keyboard.current!=null&&Keyboard.current.f8Key.isPressed;
        if(qaPrimaryEnabled)held=qaPrimary;
#endif
        if(!held){HoldProgress=0;latched=false;}
        else if(!latched&&!IsTransitioning)
        {
            HoldProgress=Mathf.Clamp01(HoldProgress+Time.unscaledDeltaTime/holdSeconds);
            if(HoldProgress>=1){latched=true;HoldProgress=0;TryShift();}
        }
        else HoldProgress=0;
        PublishPresentation();
    }
    bool TryShift()
    {
        if (FinalReturnInProgress || RunCompleted) return false;
        // Finale owns the portal presentation until the voluntary terminal transition.
        if(portal && portal.Finale && (portal.Finale.IsRunning || portal.Finale.IsOpen))
        {Deny("Портал активирован. Подойдите к проходу.");return false;}
        var startup=origin.GetComponent<QuestTrackingBootstrap>();
        if(startup&&!startup.CanInteract)return false;
        if(IsTransitioning)return false;
        if(Layer==RealityLayer.Laboratory)
        {
            foreach(var phase in phases)if(phase!=null&&phase.ShiftBlocked){Deny("Фазовый сдвиг недоступен: процесс ещё не завершён.");return false;}
            if(Stage!=CalibrationStage.ShiftRequired)
            {
                var eyePosition=eye.transform.position;
                foreach(var phase in phases)if(phase!=null&&phase.IsAvailableAt(eyePosition)){ActivePhase=phase;StartCoroutine(Shift(true));return true;}
            }
            if(Stage==CalibrationStage.NotRequested){Hint("Сначала найдите томограф и осмотрите кольца.",3);Deny(NoPhaseSignal);return false;}
            if(Stage!=CalibrationStage.ShiftRequired){Hint("Калибровка уже восстановлена. Продолжайте работу с томографом.",3);Deny(NoPhaseSignal);return false;}
            StartCoroutine(Shift(true));return true;
        }
        if(RoomUnavailable&&!LoadingRoom){PerformRoomAction();return false;}
        if(ActivePhase!=null)
        {
            if(LoadingRoom||!ActivePhase.CanReturn){Deny(ActivePhase.ReturnBlockedReason);return false;}
            StartCoroutine(Shift(false));return true;
        }
        if(!network.Calibrated){Hint("Сначала восстановите две связи и стабилизируйте ядро.",3);return false;}
        StartCoroutine(Shift(false));return true;
    }
    IEnumerator Shift(bool toReality,bool cancelSetup=false)
    {
        Layer=toReality?RealityLayer.TransitionToReality:RealityLayer.TransitionToLaboratory;
        TransitionCount++;
        shiftPosition=origin.transform.position;shiftRotation=origin.transform.rotation;
        if(ActivePhase==null)puzzle.SetInteractionEnabled(false);
        if(toReality&&ActivePhase!=null)dissolve.SetPhaseStyle(ActivePhase.PhaseColor,ActivePhase.PhaseParticleMaterial);
        if(toReality)
        {
            locomotionEnabled=locomotion.Select(p=>p.enabled).ToArray();foreach(var p in locomotion)p.enabled=false;
            clearFlags=eye.clearFlags;background=eye.backgroundColor;hdr=eye.allowHDR;post=cameraData&&cameraData.renderPostProcessing;
            eye.clearFlags=CameraClearFlags.SolidColor;eye.backgroundColor=Color.clear;eye.allowHDR=false;if(cameraData)cameraData.renderPostProcessing=false;
#if UNITY_EDITOR
            IsEditorPassthrough=true;eye.backgroundColor=new Color(.035f,.055f,.068f,1);
#else
            arCamera.enabled=true;
            float cameraDeadline=Time.realtimeSinceStartup+4;
            while((arCamera.subsystem==null||!arCamera.subsystem.running)&&Time.realtimeSinceStartup<cameraDeadline)yield return null;
            if(arCamera.subsystem==null||!arCamera.subsystem.running)
            {
                RestoreCameraAndLocomotion();Layer=RealityLayer.Laboratory;
                if(ActivePhase!=null){var failed=ActivePhase;ActivePhase=null;RestorePhaseStyle();failed.EndReality(true);}
                Hint("Passthrough недоступен. Проверьте запуск OpenXR и Meta Quest: Camera в сборке.",12);
                Debug.LogWarning("[RealityShift] Passthrough camera subsystem did not start; laboratory kept visible.");
                yield break;
            }
#endif
            dissolve.Capture(eye.transform.position);
        }
        else{if(ActivePhase!=null)ActivePhase.SetVisible(false);else network.SetVisible(false);dissolve.PrepareVisuals();}
        float elapsed=0;
        while(elapsed<transitionSeconds)
        {
            elapsed+=Time.unscaledDeltaTime;float t=Mathf.Clamp01(elapsed/transitionSeconds);
            dissolve.SetProgress(toReality?t:1-t);yield return null;
        }
        OriginShiftError=origin.transform.position-shiftPosition;OriginAngleError=Quaternion.Angle(origin.transform.rotation,shiftRotation);
        if(OriginShiftError.sqrMagnitude>.000001f||OriginAngleError>.01f)Debug.LogError("[RealityShift] XR Origin changed during a transition.");
        if(toReality)
        {
            dissolve.Hide();Layer=RealityLayer.Reality;
            if(ActivePhase!=null){ActivePhase.BeginReality(eye.transform);BeginRoomSearch();}
            else{Stage=CalibrationStage.Anchors;BeginRoomSearch();}
        }
        else
        {
            dissolve.Restore();RestoreCameraAndLocomotion();
            IsEditorPassthrough=false;Layer=RealityLayer.Laboratory;
            if(ActivePhase!=null)
            {
                var phase=ActivePhase;ActivePhase=null;RestorePhaseStyle();
                RoomUnavailable=false;RoomState=RoomFlow.Idle;phase.EndReality(cancelSetup);
            }
            else if(cancelSetup)
            {
                Stage=CalibrationStage.ShiftRequired;RoomUnavailable=false;RoomState=RoomFlow.Idle;
                Hint("Калибровка не выполнена. Удерживайте X, чтобы повторить фазовый сдвиг.",7);
            }
            else
            {
                Stage=CalibrationStage.RingsUnlocked;puzzle.GrantCalibration();StartCoroutine(RingUnlockPulse());
                Hint("Калибровка восстановлена. Совместите кольца: луч + Trigger.",7);
            }
        }
        Debug.Log($"[RealityShift] {Layer}; stage={Stage}; origin delta={OriginShiftError.magnitude:F6}m / {OriginAngleError:F5}deg.");
    }
    void RestoreCameraAndLocomotion()
    {
        if(arCamera)arCamera.enabled=false;
        eye.clearFlags=clearFlags;eye.backgroundColor=background;eye.allowHDR=hdr;if(cameraData)cameraData.renderPostProcessing=post;
        for(int i=0;i<locomotion.Length;i++)locomotion[i].enabled=locomotionEnabled[i];
    }
    void BeginRoomSearch()
    {
        if(ActivePhase!=null)
        {
            if(LoadingRoom)return;
            if(ActivePhase.Ready){ActivePhase.SetVisible(true);RoomFeedback(RoomFlow.Ready,"Фазовые следы восстановлены в комнате.");return;}
            automaticSetupAttempted=false;RoomUnavailable=false;LoadingRoom=true;messageUntil=0;loadRoutine=StartCoroutine(LoadPhaseRoom());return;
        }
        if(LoadingRoom||network.Ready)return;
        automaticSetupAttempted=false;
        RoomUnavailable=false;LoadingRoom=true;messageUntil=0;loadRoutine=StartCoroutine(LoadRoom());
    }
    void RoomFeedback(RoomFlow state,string text,bool unavailable=false)
    {
        RoomState=state;RoomStatus=text;RoomUnavailable=unavailable;
        Debug.Log($"[RealityRoom] state={state}; {text}");StateChanged?.Invoke();
    }
    public void CancelRoomSetup()
    {
        if(Layer!=RealityLayer.Reality||LoadingRoom||PhaseReady)return;
        StartCoroutine(Shift(false,true));
    }
    public void PerformRoomAction()
    {
        if(Layer!=RealityLayer.Reality||LoadingRoom||PhaseReady)return;
        if(RoomState==RoomFlow.ChooseDirection&&ActivePhase!=null)
        {
            bool placed;
#if UNITY_EDITOR
            placed=!EditorMissingSurfaces&&(EditorRoomOverride?ActivePhase.PlaceInDirection(EditorRoomOverride,eye.transform,eye.transform.forward):PlacePhaseEditorPreview());
#else
            placed=ActivePhase.PlaceInDirection(roomUtility.GetCurrentRoom(),eye.transform,eye.transform.forward);
#endif
            if(placed)PhaseSpawned();
            else RoomFeedback(RoomFlow.ChooseDirection,"Недостаточно свободного места. Посмотрите в сторону свободной стены и повторите. Не подходите к мебели.",true);
        }
        else if(RoomState==RoomFlow.ChooseDirection)
        {
            Pose[] poses=null;
#if UNITY_EDITOR
            if(!EditorMissingSurfaces)
            {
                if(EditorRoomOverride)PhaseRoomPlacement.TryDirection(EditorRoomOverride,eye.transform,eye.transform.forward,out poses);
                else poses=PhaseRoomPlacement.EditorTestWalls(eye.transform);
            }
#else
            PhaseRoomPlacement.TryDirection(roomUtility.GetCurrentRoom(),eye.transform,eye.transform.forward,out poses);
#endif
            if(poses!=null)SpawnRoom(poses);
            else RoomFeedback(RoomFlow.ChooseDirection,"Недостаточно свободного места. Посмотрите в сторону свободной стены или двери и повторите. Не подходите к мебели.",true);
        }
        else if(RoomState==RoomFlow.NeedsSetup)
        {LoadingRoom=true;RoomUnavailable=false;loadRoutine=StartCoroutine(CaptureAndReload());}
        else BeginRoomSearch();
    }
#if !UNITY_EDITOR && UNITY_ANDROID
    void OnApplicationPause(bool paused){appPaused=paused;if(capturePending&&paused)captureLeftApp=true;}
    void OnApplicationFocus(bool focused){if(capturePending&&!focused)captureLeftApp=true;}
#endif
    IEnumerator CaptureAndReload()
    {
        automaticSetupAttempted=true;
        RoomFeedback(RoomFlow.SettingUp,"Откроется системная настройка пространства Quest. Отметьте пол, стены и дверь, затем вернитесь в игру.");
        yield return null;
#if !UNITY_EDITOR && UNITY_ANDROID
        // This XRI project has no OVRManager event pump. RequestSpaceSetup's OVRTask
        // would never resolve here. Use its native request and the actual app focus lifecycle.
        capturePending=true;captureLeftApp=false;
        if(!OVRPlugin.RequestSceneCapture(out ulong requestId))
        {capturePending=false;LoadingRoom=false;RoomFeedback(RoomFlow.NeedsSetup,"Не удалось открыть системную настройку. Выполните «Настройку пространства» в Quest и повторите.",true);yield break;}
        Debug.Log($"[RealityRoom] Requested native Space Setup id={requestId}");
        float activeWait=0;
        float returnedFor=0;
        while(returnedFor<.75f)
        {
            bool focused=!appPaused&&Application.isFocused&&OVRPlugin.hasVrFocus&&OVRPlugin.hasInputFocus;
            if(!focused)captureLeftApp=true;
            if(captureLeftApp&&focused)returnedFor+=Time.unscaledDeltaTime;else returnedFor=0;
            if(!captureLeftApp&&focused)activeWait+=Time.unscaledDeltaTime;
            if(activeWait>15)
            {
                capturePending=false;LoadingRoom=false;RoomFeedback(RoomFlow.Error,"Quest не открыл настройку пространства. Откройте её в системных настройках, вернитесь и повторите загрузку.",true);yield break;
            }
            yield return null;
        }
        capturePending=false;Debug.Log("[RealityRoom] Returned from Space Setup; reloading actual room data (return alone is not success).");
#endif
        // A successful system return can also mean cancellation: always reload and validate.
        yield return new WaitForSecondsRealtime(.5f);
        yield return ActivePhase!=null?LoadPhaseRoom():LoadRoom();
    }
    IEnumerator MissingRoom(string reason)
    {
        // Only one automatic system request per entry/retry. Cancellation must never
        // reopen Quest setup in a loop, and a saved valid room never reaches this path.
        if(!automaticSetupAttempted)
        {
            automaticSetupAttempted=true;AutomaticSetupRequests++;
            Debug.Log("[RealityRoom] No usable saved room: opening system Space Setup automatically. "+reason);
            yield return CaptureAndReload();
        }
        else
        {
            LoadingRoom=false;
            RoomFeedback(RoomFlow.NeedsSetup,"Настройка не завершена или разметка неполная. Повторите системную настройку пространства Quest.",true);
        }
    }
    IEnumerator LoadRoom()
    {
        Pose[] poses=null;
        RoomFeedback(RoomFlow.Loading,"Загружаем разметку комнаты…");
#if UNITY_EDITOR
        yield return null;
        if(EditorMissingSurfaces){yield return MissingRoom("Editor missing-room test");yield break;}
        if(EditorRoomOverride)
        {
            if(!PhaseRoomPlacement.HasRoom(EditorRoomOverride,eye.transform))
            {yield return MissingRoom("Editor room is incomplete");yield break;}
            PhaseRoomPlacement.TryPlace(EditorRoomOverride,eye.transform,out poses);
            if(poses==null){LoadingRoom=false;RoomFeedback(RoomFlow.ChooseDirection,"Недостаточно свободного места. Посмотрите в свободную сторону и удерживайте X.",true);yield break;}
        }
        else poses=PhaseRoomPlacement.EditorTestWalls(eye.transform);
#else
        const string permission=OVRPermissionsRequester.ScenePermission;
        if(!UnityEngine.Android.Permission.HasUserAuthorizedPermission(permission))
        {
            RoomFeedback(RoomFlow.Permission,"Разрешите доступ к пространственным данным в системном окне Quest.");
            bool answered=false;
            var callbacks=new UnityEngine.Android.PermissionCallbacks();
            callbacks.PermissionGranted+=_=>answered=true;callbacks.PermissionDenied+=_=>answered=true;
            UnityEngine.Android.Permission.RequestUserPermission(permission,callbacks);
            float until=Time.realtimeSinceStartup+30;
            while(!answered&&Time.realtimeSinceStartup<until)yield return null;
        }
        if(!UnityEngine.Android.Permission.HasUserAuthorizedPermission(permission))
        {LoadingRoom=false;RoomFeedback(RoomFlow.Error,"Нет разрешения на пространственные данные. Разрешите его для приложения в настройках Quest и повторите загрузку.",true);yield break;}
        if(roomUtility)
        {
            roomUtility.gameObject.SetActive(true);
            yield return null;
            RoomFeedback(RoomFlow.Loading,"Ищем сохранённую комнату. Осмотритесь, оставаясь в игровой зоне.");
            float startupDeadline=Time.realtimeSinceStartup+10;
            while(!OVRPlugin.initialized&&Time.realtimeSinceStartup<startupDeadline)yield return null;
            if(!OVRPlugin.initialized){LoadingRoom=false;RoomFeedback(RoomFlow.Error,"Meta OpenXR ещё не готов. Подождите и повторите загрузку.",true);yield break;}
            if(roomLoad==null)roomLoad=roomUtility.LoadSceneFromDevice(false);
            var load=roomLoad;
            float until=Time.realtimeSinceStartup+20;
            while(!load.IsCompleted&&Time.realtimeSinceStartup<until)yield return null;
            if(load.IsFaulted)Debug.LogWarning("[RealityShift] Room load failed: "+load.Exception?.GetBaseException().Message);
            if(!load.IsCompleted)
            {LoadingRoom=false;RoomFeedback(RoomFlow.Error,"Загрузка комнаты ещё не ответила. Подождите и повторите проверку.",true);yield break;}
            roomLoad=null;
            if(load.IsCompletedSuccessfully)
            {
                Debug.Log($"[RealityRoom] LoadSceneFromDevice result={load.Result}; rooms={roomUtility.Rooms.Count}");
                if(load.Result==MRUK.LoadDeviceResult.NoRoomsFound)
                {yield return MissingRoom("NoRoomsFound");yield break;}
                if(load.Result!=MRUK.LoadDeviceResult.Success)
                {LoadingRoom=false;RoomFeedback(RoomFlow.Error,"Комната не загружена: "+load.Result+". Проверьте освещение, доступ к пространству и повторите.",true);yield break;}
                var room=roomUtility.GetCurrentRoom();
                if(!PhaseRoomPlacement.HasRoom(room,eye.transform))
                {yield return MissingRoom("No measured floor/walls in current room");yield break;}
                PhaseRoomPlacement.TryPlace(room,eye.transform,out poses);
                if(poses==null)
                {LoadingRoom=false;RoomFeedback(RoomFlow.ChooseDirection,"Посмотрите на свободную стену или дверь. Нажмите «Разместить передо мной» или удерживайте X.",true);yield break;}
            }
        }
#endif
        LoadingRoom=false;loadRoutine=null;
        if(!this||Layer!=RealityLayer.Reality)yield break;
        if(poses==null)
        {
            RoomFeedback(RoomFlow.Error,"Комната недоступна. Повторите загрузку.",true);
            Debug.Log("[RealityShift] No suitable room surfaces; calibration not awarded. Room Setup / retry required.");yield break;
        }
        SpawnRoom(poses);
    }
    void SpawnRoom(Pose[] poses)
    {
        GuidancePose=PhaseRoomPlacement.Guidance(poses[0]);HasGuidancePose=true;
        network.Spawn(poses);
        LoadingRoom=false;messageUntil=0;RoomFeedback(RoomFlow.Ready,"Комната готова. Активируйте фазовые якоря.");
        Debug.Log($"[RealityRoom] Placement={PhaseRoomPlacement.LastPlacement}; center={poses[0].position:F3}; left={poses[1].position:F3}; right={poses[2].position:F3}");
#if UNITY_EDITOR
        network.EditorCreateRoomPreview(eye.transform);
#endif
    }
    void Deny(string reason){DeniedCount++;LastDenial=reason;ShiftDenied?.Invoke(reason);}
    void RestorePhaseStyle()=>dissolve.SetPhaseStyle(defaultPhaseColor,defaultParticleMaterial);
    void PhaseSpawned()
    {
        LoadingRoom=false;loadRoutine=null;messageUntil=0;
        RoomFeedback(RoomFlow.Ready,"Комната готова. Найдите фазовые следы.");
    }
#if UNITY_EDITOR
    bool PlacePhaseEditorPreview(){ActivePhase.PlaceEditorPreview(eye.transform);return ActivePhase.Ready;}
#endif
    /// <summary>Room acquisition for an additional phase. Reuses an already loaded MRUK room;
    /// never spawns the blue network and never moves MRUK anchors or the XR Origin.</summary>
    IEnumerator LoadPhaseRoom()
    {
        bool placed=false;
        RoomFeedback(RoomFlow.Loading,"Загружаем разметку комнаты…");
#if UNITY_EDITOR
        yield return null;
        if(EditorMissingSurfaces){yield return MissingRoom("Editor missing-room test");yield break;}
        if(EditorRoomOverride)
        {
            if(!PhaseRoomPlacement.HasRoom(EditorRoomOverride,eye.transform)){yield return MissingRoom("Editor room is incomplete");yield break;}
            placed=ActivePhase.PlaceInRoom(EditorRoomOverride,eye.transform);
        }
        else placed=PlacePhaseEditorPreview();
#else
        const string permission=OVRPermissionsRequester.ScenePermission;
        if(!UnityEngine.Android.Permission.HasUserAuthorizedPermission(permission))
        {
            RoomFeedback(RoomFlow.Permission,"Разрешите доступ к пространственным данным в системном окне Quest.");
            bool answered=false;
            var callbacks=new UnityEngine.Android.PermissionCallbacks();
            callbacks.PermissionGranted+=_=>answered=true;callbacks.PermissionDenied+=_=>answered=true;
            UnityEngine.Android.Permission.RequestUserPermission(permission,callbacks);
            float until=Time.realtimeSinceStartup+30;
            while(!answered&&Time.realtimeSinceStartup<until)yield return null;
        }
        if(!UnityEngine.Android.Permission.HasUserAuthorizedPermission(permission))
        {LoadingRoom=false;RoomFeedback(RoomFlow.Error,"Нет разрешения на пространственные данные. Разрешите его для приложения в настройках Quest и повторите загрузку.",true);yield break;}
        if(!roomUtility){LoadingRoom=false;RoomFeedback(RoomFlow.Error,"Комната недоступна. Повторите загрузку.",true);yield break;}
        roomUtility.gameObject.SetActive(true);
        yield return null;
        var room=roomUtility.GetCurrentRoom();
        if(!PhaseRoomPlacement.HasRoom(room,eye.transform))
        {
            // No valid room in memory yet (or the player left it): load from device once.
            RoomFeedback(RoomFlow.Loading,"Ищем сохранённую комнату. Осмотритесь, оставаясь в игровой зоне.");
            float startupDeadline=Time.realtimeSinceStartup+10;
            while(!OVRPlugin.initialized&&Time.realtimeSinceStartup<startupDeadline)yield return null;
            if(!OVRPlugin.initialized){LoadingRoom=false;RoomFeedback(RoomFlow.Error,"Meta OpenXR ещё не готов. Подождите и повторите загрузку.",true);yield break;}
            if(roomLoad==null)roomLoad=roomUtility.LoadSceneFromDevice(false);
            var load=roomLoad;
            float until=Time.realtimeSinceStartup+20;
            while(!load.IsCompleted&&Time.realtimeSinceStartup<until)yield return null;
            if(load.IsFaulted)Debug.LogWarning("[RealityShift] Room load failed: "+load.Exception?.GetBaseException().Message);
            if(!load.IsCompleted){LoadingRoom=false;RoomFeedback(RoomFlow.Error,"Загрузка комнаты ещё не ответила. Подождите и повторите проверку.",true);yield break;}
            roomLoad=null;
            if(!load.IsCompletedSuccessfully||load.Result==MRUK.LoadDeviceResult.NoRoomsFound){yield return MissingRoom("Phase room: "+(load.IsCompletedSuccessfully?load.Result.ToString():"faulted"));yield break;}
            if(load.Result!=MRUK.LoadDeviceResult.Success){LoadingRoom=false;RoomFeedback(RoomFlow.Error,"Комната не загружена: "+load.Result+". Проверьте освещение, доступ к пространству и повторите.",true);yield break;}
            room=roomUtility.GetCurrentRoom();
            if(!PhaseRoomPlacement.HasRoom(room,eye.transform)){yield return MissingRoom("No measured floor/walls in current room");yield break;}
        }
        else Debug.Log("[RealityRoom] Reusing the already loaded MRUK room for the phase task.");
        placed=ActivePhase.PlaceInRoom(room,eye.transform);
#endif
        LoadingRoom=false;loadRoutine=null;
        if(!this||Layer!=RealityLayer.Reality||ActivePhase==null)yield break;
        if(!placed){RoomFeedback(RoomFlow.ChooseDirection,"Посмотрите на свободную стену. Нажмите «Разместить передо мной» или удерживайте X.",true);yield break;}
        PhaseSpawned();
    }
    void OnCalibrated(){Stage=CalibrationStage.Calibrated;Hint("Калибровка получена. Вернитесь в лабораторию.\nУдерживайте X.",60);}
    void Hint(string text,float seconds){transientMessage=text;messageUntil=Time.unscaledTime+seconds;}
    IEnumerator RingUnlockPulse()
    {
        for(float t=0;t<.7f;t+=Time.deltaTime){SetRingLight(Mathf.Sin(t/.7f*Mathf.PI)*.9f);yield return null;}
        foreach(var r in ringVisuals)if(r)r.SetPropertyBlock(null);
    }
    void SetRingLight(float strength)
    {
        ringBlock.Clear();ringBlock.SetColor("_EmissionColor",dissolve.phaseColor*strength);
        if(strength<=.1f)ringBlock.SetColor("_BaseColor",new Color(.12f,.16f,.18f));
        foreach(var r in ringVisuals)if(r)r.SetPropertyBlock(ringBlock);
    }
    void PublishPresentation()
    {
        string text=Time.unscaledTime<messageUntil?transientMessage:Layer==RealityLayer.Reality?(LoadingRoom?"Поиск поверхностей комнаты…":ActivePhase!=null?ActivePhase.Feedback:network.Feedback):Stage==CalibrationStage.NotRequested?"Подойдите к томографу.":Stage==CalibrationStage.ShiftRequired?"Удерживайте X, чтобы выполнить фазовый сдвиг.":"";
        if(IsTransitioning)text="Фазовый сдвиг…";
        if(FinalReturnInProgress || RunCompleted)text="";
        Message=text;
        if(publishedLayer!=Layer||publishedStage!=Stage||publishedUnavailable!=RoomUnavailable||publishedLoading!=LoadingRoom||publishedMessage!=Message)
        {
            publishedLayer=Layer;publishedStage=Stage;publishedUnavailable=RoomUnavailable;publishedLoading=LoadingRoom;publishedMessage=Message;
            StateEventCount++;StateChanged?.Invoke();
        }
        if(!Mathf.Approximately(publishedHold,HoldProgress)){publishedHold=HoldProgress;HoldChanged?.Invoke(HoldProgress);}
    }
    void OnDestroy(){network.CalibratedOnce-=OnCalibrated;primary?.Dispose();}
}
