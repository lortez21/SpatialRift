# Spatial Rift — аудит проекта перед разработкой головоломок 2 и 3

**Дата аудита:** 03.10.2026 (МСК)
**Проект:** `C:\UnityProjects\SpatialRift`
**Источник требований:** `Spatial_Rift_MR_Concept_FINAL 2.md` (версия от 26.09.2026)
**Режим работы:** только чтение. Ничего не исправлялось, не сохранялось, не собиралось и не коммитилось (подтверждение в разделе 18).

## Как получены сведения

| Метка | Метод | Что даёт |
|---|---|---|
| **[S]** | Статический анализ копий файлов: C#, YAML сцены и префабов, ProjectSettings, `.meta`, `packages-lock.json`. Сцена и префабы разобраны скриптом: GameObject, Transform, PrefabInstance, MonoBehaviour и реальные ссылки `fileID/guid` | Основной источник фактов |
| **[E]** | Play Mode в открытом Unity Editor на компьютере пользователя, управление через скриншоты | Короткая проверка; подробности в разделе 6.3 |
| **[Q]** | Проверка на Meta Quest 3S | **Не проводилась.** Всё, что помечено как работающее на Quest, взято со слов пользователя или из комментариев в коде |

---

## 1. Версии Unity, пакетов и целевая платформа [S]

### Движок и рендеринг

| Параметр | Значение | Источник |
|---|---|---|
| Unity | **6000.3.8f1** (Unity 6.3 LTS), ревизия 1c7db571dde0 | `ProjectSettings/ProjectVersion.txt`, `Library/EditorInstance.json` |
| Render Pipeline | **URP 17.3.0**, ассет `Assets/Settings/URP-Performant.asset`; все три уровня качества (Performant / Balanced / High Fidelity) используют его, текущий уровень — 1 | `GraphicsSettings.asset`, `QualitySettings.asset` |
| Цветовое пространство | Linear (`m_ActiveColorSpace: 1`) | `ProjectSettings.asset` |
| Graphics API для Android | только **Vulkan** (`m_APIs: 0b000000`, Automatic = 0) | `ProjectSettings.asset` |
| Stereo | Single Pass Instanced: OpenXR Android `m_renderMode: 1`, `m_StereoRenderingPath: 2` | `OpenXR Package Settings.asset`, `ProjectSettings.asset` |

### Сборка Android

| Параметр | Значение |
|---|---|
| Scripting backend | **IL2CPP** (`scriptingBackend Android: 1`) |
| Архитектура | **ARM64** (`AndroidTargetArchitectures: 2`) |
| Android SDK | Min 34, Target 34. Manifest: Horizon OS SDK min 60, target 205 |
| Поддерживаемые устройства | `quest\|quest2\|questpro\|quest3\|quest3s` |
| Application ID | **`com.unity.template.ar_mobile`**: остался от шаблона Mobile AR. Company `DefaultCompany`, Product `SpatialRift` |
| Scripting Define (Android) | `OVR_DISABLE_HAND_PINCH_BUTTON_MAPPING;UNITY_POST_PROCESSING_STACK_V2` |

### Build Profile и последняя сборка

- **Активная платформа:** Android. В `Library/EditorUserBuildSettings.asset`: `m_ActiveBuildTarget` = Android.
- **Собственных Build Profile-ассетов нет.** Используется платформенный профиль Android: `Library/BuildProfiles/PlatformProfile.4e3c….asset`, BuildTarget 13, `m_OverrideGlobalSceneList: 0`. Значит, список сцен берётся из глобальных Build Settings.
- **Последняя сборка:** `Build/SpatialRift_FirstCycle_Test.apk`, 231,9 МБ, 03.10.2026 02:00 МСК.
- **Цель развёртывания:** устройство с серийным номером `3487C10H4V01Y8`.

### Сцены в сборке

В сборку входит **одна сцена** — `Assets/_Project/Scenes/Maingame_MR.unity` (`EditorBuildSettings.asset`).

Сцены вне сборки (исторические или резервные):

- `ARGame_lab.unity`
- `ARGame_Main_MR_backup_before_recovery.unity`
- `ARGame.unity`
- `MR_Test.unity`
- `Assets/Scenes/SampleScene.unity`
- `Assets/_Recovery/0.unity`
- `Assets/_Recovery/0 (1).unity`

### Пакеты

Версии из `packages-lock.json` — это фактически разрешённые версии.

| Пакет | Манифест | Разрешено |
|---|---|---|
| com.meta.xr.sdk.all | 205.0.0 | 205.0.0: core 205, **mrutilitykit 205.0.0**, interaction 205, interaction.ovr 205, haptics 205, platform 205, audio 85, voice 85.0.1 |
| com.unity.xr.interaction.toolkit | 3.5.1 | 3.5.1 (импортированы Starter Assets, XR Interaction Simulator и XR Device Simulator из `Assets/Samples/.../3.5.1`) |
| com.unity.xr.openxr | 1.16.1 | **1.18.0** (подтянут зависимостью) |
| com.unity.xr.meta-openxr | 2.6.1 | 2.6.1 |
| com.unity.xr.arfoundation | 6.5.0 | **6.6.0** |
| com.unity.xr.management | 4.6.0 | **4.7.0** |
| com.unity.xr.hands | — (зависимость) | 1.7.3 |
| com.unity.xr.compositionlayers | — (зависимость) | 2.4.0 |
| com.unity.xr.core-utils | — | 2.6.0 |
| com.unity.inputsystem | 1.19.0 | 1.19.0 |
| URP / ShaderGraph / VFX Graph | 17.3.0 | 17.3.0 |
| com.unity.postprocessing | 3.5.1 | 3.5.1 (PPv2; в URP не используется, но define-символ есть) |
| com.unity.probuilder | 6.0.9 | 6.0.9 (кольца, рама портала и гнёзда сделаны на ProBuilder) |
| com.unity.xr.arcore / arkit | 6.5.0 | 6.5.0 (остались от мобильного шаблона; Android-загрузчик ARCore в XR Management **не** выбран) |

### Основные настройки XR [S]

**XR Plug-in Management:**

- Android: единственный загрузчик — **OpenXR** (`OpenXRLoader.asset`), `InitManagerOnStart: 1`.
- Standalone (Editor Play Mode): **загрузчиков нет**. Поэтому в Editor реального XR нет, работает только XR Interaction Simulator.

**Включённые OpenXR-фичи для Android:**

- `MetaXRFeature`
- `MetaQuestFeature`
- `OculusTouchControllerProfile`
- `ARSessionFeature` и `ARCameraFeature` (Meta OpenXR / AR Foundation: через них работает passthrough)
- `OpenXRCompositionLayersFeature`
- `OpenXRLifeCycleFeature`
- `MetaXRFoveationFeature`

**Отслеживание рук и контроллеров:**

- **Hand tracking выключен везде:** OpenXR `HandTracking`, `HandInteractionProfile`, `MetaHandTrackingAim` выключены; `OculusProjectConfig.handTrackingSupport: 0`; в manifest нет hand-tracking.
- **Используются только контроллеры:** профиль Oculus Touch.
- Визуальные модели рук (`Left Hand Model MR`, `Right Hand Model`) повторяют позу контроллеров через `GripHandVisualPose`. Это не отслеживание рук.

**OVR / Meta Project Config** (`Assets/Oculus/OculusProjectConfig.asset`):

- `sceneSupport: 2` (Required): нужно разрешение `com.oculus.permission.USE_SCENE`.
- `insightPassthroughEnabled: 0`: OVR-passthrough выключен. Passthrough работает через `ARCameraManager` (AR Foundation + Meta OpenXR).
- `focusAware: 1`.
- В `Assets/Plugins/Android/AndroidManifest.xml` нет явных разрешений USE_SCENE и passthrough. Вероятно, их добавляет процессор манифеста Meta при сборке. **Проверить можно только по итоговому манифесту APK [Q].**

### Система ввода [S]

- `activeInputHandler: 1`: **только новый Input System**.
- Собственных `.inputactions` в `_Project` **нет**. Используется `XRI Default Input Actions` из Samples. Привязки:
  - `Select` = Grip;
  - `Activate` = Trigger;
  - Move / Turn / Teleport = стики;
  - `Jump` = **правый A (PrimaryButton)**.
- Фазовый сдвиг создаётся кодом: `new InputAction("SpatialRift Phase Shift", Button, "<XRController>{LeftHand}/primaryButton")` = **левый X**. В Editor дополнительно работает клавиша `F8` (только `#if UNITY_EDITOR`).
- **Rig XRI** (`XR Origin (XR Rig)` из Starter Assets, вложен в `Assets/_Project/Assets/Prefabs/XR_Setup.prefab`):
  - левый контроллер: Smooth Motion = 1 (непрерывное движение левым стиком);
  - правый: Smooth Turn = 0 (дискретный поворот на 45° правым стиком);
  - на rig есть `GravityProvider`, `SnapTurnProvider`, `ContinuousTurnProvider`, `TeleportationProvider`, `ClimbProvider`, `GrabMoveProvider` ×2, `TwoHandedGrabMoveProvider`, `JumpProvider`, `LocomotionMediator`, `XRBodyTransformer`, `XRInputModalityManager` и `CharacterController`.
- **Overrides в префабе `XR_Setup`:**
  - камера: `ClearFlags = SolidColor`, alpha фона = 0;
  - у двух Near-Far Interactor `FarAttachMode = 0`;
  - `RaycastMask = Everything`;
  - **два GameObject во вложенном rig деактивированы** (fileID 5895826684305351068 и 9173983156334026967). По всей видимости, это Teleport Interactor-ы, но по имени это **не подтверждено**.
- **Overrides в сцене на `XR_Setup`:**
  - `ARCameraManager.m_Enabled = 0`;
  - `XROrigin.m_CameraYOffset = 1.65`;
  - `m_RequestedTrackingOriginMode = 2` (Floor);
  - добавлены компоненты `QuestTrackingBootstrap`, `XriMRUKCameraRig` и два `GripHandVisualPose`.

---

## 2. Структура проекта и основные сцены [S]

```
Assets/
  _Project/                 ← авторский контент
    Scripts/                ← 40 runtime/QA .cs (без asmdef → Assembly-CSharp)
    Scripts/Editor/         ← 12 Editor .cs (Assembly-CSharp-Editor)
    Scenes/                 ← Maingame_MR.unity (в сборке) + старые ARGame*, MR_Test
    Shaders/                ← 6 собственных шейдеров SpatialRift/*
    FirstCycle/             ← материалы/меши гнёзд, трещины, полёта (созданы FirstCycleSceneSetup)
    RealityMode/            ← материалы фазы, шрифт, иллюстрации MR-панели, Presentation (lore-префаб, меши)
    Materials/, Textures/, UI/, Animations/, Audio/, Models/, VFX/
    Assets/Holograms/       ← сторонний пакет голограмм (проектор, HologramVFX.prefab, Shader Graphs)
    Assets/SineVFX/         ← TranslucentCrystals (сторонний)
    Assets/Prefabs/XR_Setup.prefab
    XRSimulator/SpatialRift_SimulationEnvironment.prefab
  LAB/                      ← сторонний пакет лаборатории (префабы Pf_*, 3 скрипта: ActionController, CharacterMover, MouseLook)
  Hands/Oculus Hands/       ← модели рук (+ MR Ready-варианты)
  Samples/XR Interaction Toolkit/3.5.1/
  MobileARTemplateAssets/   ← остаток шаблона Mobile AR (ARTemplateMenuManager, GoalManager…; в сцене не используется)
  Vefects/, TextMesh Pro/, CompositionLayers/, Oculus/, Resources/, XR/, XRI/, Settings/, Plugins/Android/, _Recovery/
AuditBackups/               ← вне Assets (Unity не компилирует): 9 снимков 29.09–03.10 (скрипты, сцены, настройки)
Build/                      ← APK
```

### Корневые объекты сцены `Maingame_MR`

| Объект | Назначение |
|---|---|
| `XR_Setup` (PrefabInstance) | XR Origin, Main Camera, контроллеры, руки, EventSystem, XR Interaction Manager |
| `LabRoot` | вся геометрия лаборатории и лабораторные объекты головоломок. Этот объект целиком растворяется при Reality Shift |
| `XR Interaction Simulator` (PrefabInstance) | **неактивен** (`m_IsActive=0`), тег `EditorOnly` |
| `GameObject` | пустой объект в мировой позиции около (1.28, 0, −22.75). Назначение неизвестно |
| `RealityMode_System` | **вне LabRoot**: `RealityShiftController`, `PhaseCalibrationNetwork`, `LabPhaseDissolve`, `MRGuidancePanel`, `ScientistLoreEchoes`. Дочерний `MRUK_DeviceRoom` (неактивен, компонент `MRUK`) |
| `QuestStartupForward` | маркер стартового направления (мировые (−0.58, 0, −21.68), forward ≈ (−0.31, 0, 0.95)) |

### Комнаты внутри `LabRoot`

Позиции указаны мировые, приблизительно.

| Комната | Мировая позиция | Что внутри |
|---|---|---|
| `Room_Entrance` | (−2.7, 0, −15.2) | входной шлюз `Pf_Lab_Gateway` с двумя `ARAutoGatewayTrigger` |
| `Room_Hall` | (−5, 0, 0) | `PortalSystem` |
| `Room_Corridor` | (−5, 0, 8) | — |
| `Room_Laboratory` | (1.7, 0, 2) | — |
| `Room_Freezer` | (−5, 0, 7) | — |
| `"Room_Tomograph (головоломка1)"` | (−3, 0, 14) | `Pf_Tomograph` → `RingPuzzleRoot` |
| `"Room_Laboratory_2 ( головоломка2)"` | (−14, 0, 7) | **только типовая мебель LAB**. Генератора, отражателей и приёмника нет |
| `"Room_Tomograph_Control (головоломка3)"` | (−5, 0, 7) | **только типовая мебель и дверь**. Капсулы и терминала нет |
| `Light` | — | свет и пробы |
| `Floor` | — | — |
| `TomographStatusHologram` | (−2.3, 1.36, 11.9) | голограмма статуса томографа |

Точка спавна (`QuestTrackingBootstrap.spawnFloor`) = (−0.577, 0, −21.684), то есть **перед входным шлюзом**, а не в центральном зале.

---

## 3. Карта XR/MR-архитектуры [S]

```
XR_Setup (prefab instance)
 └─ XR Origin (XR Rig)  [XROrigin, CharacterController, + QuestTrackingBootstrap (exec −20000), + XriMRUKCameraRig : OVRCameraRig (exec −100)]
     ├─ Camera Offset (локальная Y = floorHeightCorrection 0.18 на Quest; 1.65 в Editor при наличии симулятора)
     │   ├─ Main Camera  [Camera, TrackedPoseDriver, ARCameraManager (выключен), UniversalAdditionalCameraData]
     │   ├─ Left Controller  → Near-Far Interactor (Left_NearFarInteractor.prefab), Poke, Teleport(вероятно выкл.), Controller Visual
     │   │     └─ Left Hand Model MR + GripHandVisualPose (hand=LeftHand)
     │   ├─ Right Controller → Near-Far Interactor, Poke, Teleport, Visual
     │   │     └─ RightHandOffset[HandAnimator] → Right Hand Model + GripHandVisualPose (hand=RightHand)
     │   └─ Gaze Interactor
     └─ Locomotion (Move=Continuous левый стик, Turn=Snap правый стик, Gravity, Jump, Teleport, Climb, GrabMove)
 ├─ EventSystem [XRUIInputModule]
 └─ XR Interaction Manager

RealityMode_System (ВНЕ LabRoot — не отключается при сдвиге)
 ├─ RealityShiftController (exec 50)  — X-hold, слои Lab/Reality, passthrough (ARCameraManager), MRUK-загрузка, стадии калибровки
 │     ссылки: origin=XROrigin, puzzle=RingPuzzleController, shard=BlueShardGrabSequence, portal=PortalProgressController,
 │             dissolve=LabPhaseDissolve, network=PhaseCalibrationNetwork, roomUtility=MRUK, arCamera=ARCameraManager(Main Camera)
 ├─ LabPhaseDissolve — labRoot=LabRoot, shader SpatialRift/LabPhaseDissolve, phaseColor (0.04,0.68,0.9)
 ├─ PhaseCalibrationNetwork — runtime-создание центральной аномалии, 2 якорей, барьера и ядра
 ├─ MRGuidancePanel (+ создаёт MRRoomSetupPanel в Start) — world-locked подсказка в MR
 ├─ ScientistLoreEchoes — визуальные «эхо» лабораторных предметов вокруг аномалии
 └─ MRUK_DeviceRoom (inactive) [MRUK: DataSource=Device, LoadSceneOnStartup=0, EnableWorldLock=0]

MRUK ↔ XRI: XriMRUKCameraRig наследует OVRCameraRig, подставляет XRI-камеру и контроллеры как якоря; OVRManager в сцене НЕТ
(в коде прямо сказано: «no OVRManager event pump» → Space Setup вызывается через OVRPlugin.RequestSceneCapture напрямую).

Passthrough: камера SolidColor + alpha 0; при сдвиге в реальность включается ARCameraManager (Meta OpenXR ARCameraFeature).
В Editor вместо passthrough — тёмно-синий фон (IsEditorPassthrough) и «EditorOnly_TestRoomSurfaces».
```

### Карта связей «сцена → скрипт»

Все ссылки проверены по `fileID` в YAML.

**Томограф и первая головоломка**

- **`RingPuzzleController`** (`LabRoot/Room_Tomograph (головоломка1)/Pf_Tomograph/RingPuzzleRoot`):
  - `requiresCalibration = 1`;
  - `tomographAnimator` = Animator `Pf_Tomograph`;
  - `energyCore` = `RingPuzzleRoot/EnergyCore`;
  - `crumbParticles` = `PS_RingCrumbs`;
  - `hologramShard` = `Shard_Hologram`;
  - `physicalShard` = `Shard_Physical` (оба — экземпляры одного префаба, guid `8ad137f6808375f4e885d60451f0c4fc`; путь не определялся);
  - `projectorRoot` = `VFX_ShardProjector` (`Assets/_Project/Assets/Holograms/Prefabs/HologramVFX.prefab`);
  - тайминги: `disintegrationDuration 4`, `hologramPreviewDuration 3`, `shardRevealDuration 1.2`.
- **`RingPuzzleInput`** на том же объекте: мышь и тачскрин, тело `#if UNITY_EDITOR`.
- **`Ring_Inner` / `Ring_Middle` / `Ring_Outer`:** `RingPiece`, `RingXRInput`, `XRSimpleInteractable`, `MeshCollider` (ProBuilder). Дочерние `Path_*` — энергетические метки.
- **`TomographAnimationEventRelay`** на объекте `Pf_Tomograph`: следит за состоянием `Tomograph_Scan`, на 39,025% (8 с из 20,5 с) вызывает `RingPuzzleController.BeginDisintegrationFromAnimationEvent()`.

**Осколок**

- **`Shard_Physical`** (компоненты добавлены в сцене): `XRGrabInteractable`, `Rigidbody`, `BoxCollider`, `BlueShardIdleEffect`, `BlueShardFlightVFX`, `BlueShardGrabSequence`, а также дочерние `PS_ShardSpawn_Blue` (`ShardSpawnBurst`) и `ShardHandAttach`.
- **Ссылки `BlueShardGrabSequence`:**
  - `snapPoint` = `PortalSystem/FirstCycle_Authored/Socket_Blue/Seat/ShardSnapPoint_Left`;
  - `approachPoint` = `…/ShardApproachPoint_Left`;
  - `flightWaypoints` = `BlueFlightRoute/Waypoint_0..4`;
  - `transitDoors` = `ARAutoDoor` двери в **`Room_Tomograph_Control (головоломка3)`**;
  - `onShardInserted` → `PortalProgressController.RegisterBlueShard`.
- **Тайминги:** hold 2 с, prep 0,5 с, slip 0,5 с, signal 0,4 с, flight 3,6 с, approach 0,6 с, insert 0,3 с.

**Портал**

- **`PortalProgressController`** (`LabRoot/Room_Hall/PortalSystem`):
  - `inactivePortal` = `FirstCycle_Authored/PortalSurface_Inactive`;
  - `activePortal` = `Portal_Active_Purple` (PrefabInstance);
  - `framePulse` = `PortalFramePulse` на `FirstCycle_Authored` (rails: `Conduit_Left/Right/Top/Bottom`);
  - `blueVfxAnchor` = `Socket_Blue/VFXAnchor`;
  - `socketBurst` = `…/InsertionBurst`;
  - `blueCrackObject` и `blueCrackRenderer` = `PortalCracks/"Сrack_01_blue"`. **Первая «С» в имени — кириллическая (U+0421)**;
  - `blueSocketRenderer` = `Socket_Blue/Visuals/EnergyRim`;
  - `blueSocketLight` = None;
  - **`supportedShardMask = 1`** (принимается только голубой).
- **Гнёзда:**
  - `Socket_Blue`: мир (−4.87, 1.48, −1.38), слева от игрока, стоящего лицом к порталу;
  - `Socket_Future_Right`: (−6.43, 1.48, −1.38), справа;
  - `Socket_Future_Top`: (−5.65, 2.56, −1.38), вверху по центру.
  - У «будущих» гнёзд есть `Visuals` (такие же меши) и **пустые** `Seat` и `VFXAnchor`: нет Snap/Approach-точек и нет `InsertionBurst`.
- **В `PortalSystem` также лежат:** `PortalFrame` (текущая рама и гнёзда на ProBuilder), `PortalFrame_Old` (неактивен), `Portal_Inactive_Gray` (PrefabInstance, смешанные override-ы `m_IsActive`; роль не ясна, вопрос 26), `Portal_Active_Purple`.

**Двери, шлюз и голограмма статуса**

- **`ARAutoDoor`** ×8 (`Pf_Lab_Doors`): открытие при расстоянии ≤ 2 м, закрытие при ≥ 3 м, или по transit-запросу летящего осколка.
- **`ARAutoGatewayTrigger`** ×2 на `Pf_Lab_Gateway`: `animatorAction` 1 и 2, `activationDistance 2.5`, `playerCamera` = Main Camera. При приближении один раз ставит триггер аниматора `Action_N`.
- **`TomographStatusHologram`** (`LabRoot/TomographStatusHologram`): `puzzle` = `RingPuzzleController`, `reality` = `RealityShiftController`.

---

## 4. Авторские runtime-скрипты [S]

Обозначения:

- **APK** — попадает ли скрипт в Android-сборку;
- **Переисп.** — можно ли безопасно переиспользовать во 2-й и 3-й головоломках.

Все скрипты лежат в `Assets/_Project/Scripts/`, assembly — `Assembly-CSharp`.

| Скрипт | Назначение и жизненный цикл | Публичные API и события; состояние | В сцене | APK | Переисп. |
|---|---|---|---|---|---|
| `RealityShiftController` | Центральный контроллер слоёв. **Awake:** создаёт `InputAction` X, кэширует локомоцию, подписывается на `network.CalibratedOnce`. **Start:** блокирует кольца. **Update:** триггер приближения к томографу, удержание X (0,4 с), `TryShift` → корутина `Shift` (1,0 с), загрузка комнаты (`LoadRoom` / `CaptureAndReload` / `MissingRoom`), `SpawnRoom` | События `StateChanged`, `HoldChanged`. Свойства `Layer` (Laboratory / TransitionToReality / Reality / TransitionToLaboratory), `Stage` (NotRequested / ShiftRequired / Anchors / BarrierOpen / Stabilizing / Calibrated / RingsUnlocked / BlueInserted), `RoomState`, `Message`. Методы `PerformRoomAction()`, `CancelRoomSetup()` | RealityMode_System | да | **Частично.** Переход, passthrough и MRUK-загрузка общие, но стадии и условия жёстко привязаны к 1-й головоломке |
| `LabPhaseDissolve` | Снимок рендереров, коллайдеров, интерактивов, света, аудио и аниматоров под `LabRoot`. Подмена материалов на `SpatialRift/LabPhaseDissolve`, сферическая волна от глаз, частицы на кромке, `Hide` / `Restore` | `Capture(origin)`, `PrepareVisuals()`, `SetProgress(f)`, `Hide()`, `Restore()`, `phaseColor`, `Hidden` | RealityMode_System | да | **Да.** Цвет задаётся полем `phaseColor`; цикл Capture → Restore многоразовый |
| `PhaseCalibrationNetwork` | Головоломка MR-1: runtime-создание центральной аномалии (кольцо, барьер, 2 сегмента связи), двух якорей (`SphereCollider` r 0,2 + `XRSimpleInteractable` + `PhaseCalibrationTarget`), движущегося ядра. Строгий порядок якорей (по 0,85 с), барьер открывается через 0,7 с, ядро держится 1,8 с | `Spawn(Pose[3])`, `SetVisible`, события `CalibratedOnce`, `PresentationChanged`. Свойства `CompletedAnchors`, `BarrierOpen`, `Calibrated`, `AnchorProgress`, `CoreProgress`, `AnomalyPose`, `Feedback`, `AnchorCount = 2` | RealityMode_System | да | **Нет как есть** (одноразовый `Spawn`, только 2 якоря, логика голубой головоломки). Приёмы — LineRenderer-визуал, hold-прогресс, Burst — можно повторить |
| `PhaseCalibrationTarget` | Обёртка над `XRSimpleInteractable`: «наведён» = hover; «удерживается» = `activateInput.ReadIsPerformed()` у ховер-интерактора | `IsAimed`, `IsHeld`, `SetInteractable` | создаётся в runtime | да | **Да** (сканирование лучом + Trigger) |
| `PhaseRoomPlacement` (static) | Размещение по MRUK: дверной проём → отступ внутрь 0,85–1,65 м → центр композиции на высоте пол + 1,35 м. Иначе — направление взгляда на 1,2–1,9 м. Два якоря на **боковых** стенах на высоте 1,2–1,5 м, отступ от краёв 0,26 м, проверки проёмов, мебели (SceneVolume) и видимости | `TryPlace`, `TryDirection`, `HasRoom`, `TryGetFloorHeight`, `WallSensorSafe`, `HasApertureClearance`, `ValidateLayout`, `Guidance`, `Horizontal`. Часть утилит private (`InwardNormal`, `WithinPlane`, `FreeClear`, `Visible`) | — | да | **Утилиты — да**, композиция «центр + 2 боковые стены» — нет |
| `PhasePanelPlacement` (static) | Позиция панели рядом с аномалией и fallback перед глазами | `Beside`, `TryPlace`, `Failure` | — | да | Да |
| `PhaseVisuals` (static) | Примитивы: `Line`, `Arc`, `Tint` (`_BaseColor` / `_Opacity` / `_Dissolve`), `Text`, `Plate`, `Particles`, `Burst`; цвета Cyan / Green / Orange | — | — | да | **Да** |
| `MRGuidancePanel` | World-locked панель в MR: иллюстрация, текст, узлы 2 якорей, прогресс X / Trigger, «X»-бейдж. Только чтение состояния. В `Start` добавляет `MRRoomSetupPanel` | `State` (Hidden / Searching / Holding / Core / Calibrated / MissingRoom) | RealityMode_System | да | **Нет как есть** (жёстко на `network` и 2 узла). Внешний вид переиспользуем |
| `MRRoomSetupPanel` + `MRRoomSetupAction` | Панель восстановления только при ошибке комнаты; кнопка по Trigger вызывает `reality.PerformRoomAction` | — | runtime | да | **Да** (общий для всех MR-этапов) |
| `ScientistLoreEchoes` / `ScientistLorePropSet` | Визуальные «эхо» предметов учёного вокруг аномалии; растворяются после калибровки | `ActiveCount`, `Dissolved` | RealityMode_System, префаб | да | Можно повторить в другом цвете |
| `XriMRUKCameraRig` | `OVRCameraRig`-адаптер для MRUK поверх XRI; не пишет позы | — | XR Origin | да | **Да** (общая инфраструктура) |
| `QuestTrackingBootstrap` | Ждёт Floor-трекинг и стабильную позу 0,75 с; поворачивает и смещает XR Origin к `spawnFloor` / `startupForward`; абсолютная коррекция высоты `Camera Offset.y = 0.18`; скрывает вид до готовности; блокирует локомоцию; сохраняет мир при recenter. Активен **только на Android** (`runtimeEnabled`) | `Ready`, `CanInteract`, `Status`, `AlignToEntrance()` | XR Origin | да | Да, не трогать |
| `GripHandVisualPose` (exec 10000) | Ставит модель руки по grip-позе контроллера; в Editor корректирует ось симулятора | `Configure`, `HasTrackedPose` | 2 руки | да | Да, не трогать |
| `HandAnimator` | Trigger / Grip → параметры аниматора руки | — | `RightHandOffset` | да | Да |
| `RingPuzzleController` | Кольца + **весь** сценарий томографа: блок до калибровки, решение → `Action_2` → распад колец (4 с) → голограмма (3 с) → материализация (1,2 с) → выключение проектора и EnergyCore → `shard.SetAvailable(true)` | События `StateChanged(CycleState)` (Rings / Scanning / Disintegrating / Hologram / Materializing / ShardAvailable), `CalibrationRestored`, `LockedInteractionAttempted`. Методы `GrantCalibration()`, `SetInteractionEnabled()`, `IsSolved` | RingPuzzleRoot | да | **Нет** (материализация вшита в контроллер колец). Для новых головоломок нужно выделить отдельный материализатор |
| `RingPiece` | Кольцо: шаг 45° (8 положений), `Scramble` 1..7 при Start, «решено» при шаге 0 | `TryRotateOneStep(dir)`, событие `Rotated`, `IsSolved` | 3 кольца | да | Шаблон пошагового вращения подходит для отражателей |
| `RingXRInput` | Trigger (`activateInput`) по наведённому кольцу → +1 шаг; подсветка; в заблокированном состоянии — уведомление о попытке | — | 3 кольца | да | Шаблон да, копировать нельзя (привязан к `RingPuzzleController`) |
| `RingPuzzleInput` | Мышь / тач для колец; тело только в Editor | — | RingPuzzleRoot | компилируется, логика пустая | — |
| `TomographAnimationEventRelay` | Опрос состояния `Tomograph_Scan` → распад колец на 39% | — | Pf_Tomograph | да | Шаблон |
| `TomographStatusHologram` | Голограмма статуса (Locked → Unlocking → Calibrated → Completed): отказ (звук, хаптик, частицы), разблокировка | `State`, `DenialCount`, `UnlockCount` | LabRoot | да | Шаблон для генератора и капсулы |
| `BlueShardGrabSequence` (**файл `BlueShardGrabSequance.cs`**) | Захват Grip → 2 с удержания (`idleEffect.SetActivation`) → Preparing → Slipping → Signaling → Flying (по маршруту waypoint-ов, Hermite + вес у дверей) → Approaching → Inserting → `Inserted` → `onShardInserted`. Отпускание раньше времени → `ReturnHome` | `State` (11 состояний), `HoldProgress`, `IsInserted`, `InsertionCount`, `ReturnCount`, `SetAvailable` | Shard_Physical | да | **Логика — да**, но жёсткие «голубые» вызовы `portal.SetBlueArrivalCue`; UnityEvent → `RegisterBlueShard` |
| `BlueShardFlightVFX` | Хвост, импульс маршрута, кольцо в ладони, искры, процедурные тоны, хаптика | `Begin` / `Charge` / `Signal` / `StartFlight` / `Flight` / `Approach` / `Land` / `ResetEffects` | Shard_Physical | да | Логика да; **цвет зашит константами** (Blue) |
| `BlueShardIdleEffect` | Парение, вращение, пульс света и эмиссии | `PauseMovement`, `ResumeMovementFromCurrentPosition`, `SetActivation`; цвет — serialized поле | Shard_Physical | да | **Да** |
| `ShardVisualGeometry` (static) | Синхронизация меша голограммы с физическим осколком; `Reveal` (рост от визуального центра) | `MatchHologram`, `VisibleBounds`, `Reveal` | — | да | **Да** |
| `ShardSpawnBurst` | Всплеск частиц при включении | — | PS_ShardSpawn_Blue | да | Да |
| `PortalProgressController` | Маска осколков (Blue / Purple / Red); реакция гнезда, рамы и трещины **только для голубого**; `TryActivatePortal` при 3/3 | `Count`, `CanActivate`, `IsActive`, `IsSettled`, событие `ProgressChanged(int)` (подписчиков нет), `RegisterBlueShard()`, `TryRegisterShard(id)`, `SetBlueArrivalCue`, `TryActivatePortal()` | PortalSystem | да | **Расширять.** Структура маски готова, визуал purple / red отсутствует |
| `PortalFramePulse` | Бегущая волна эмиссии по рейкам рамы, цвет — параметр | `Play(pos, color)` | FirstCycle_Authored | да | **Да** («shared by all future shard colors») |
| `ARAutoDoor` | Двери по дистанции + transit-запросы | `SetTransitRequest(owner, bool)` | 8 дверей | да | Да |
| `ARAutoGatewayTrigger` | Шлюз: один раз запускает `Action_N` при приближении | — | Pf_Lab_Gateway ×2 | да | — |
| `ARLabPlacement`, `ARVirtualMovement` | Наследие мобильной AR-версии | — | **в сцене нет** | компилируются | Не использовать |

**Сторонние скрипты в сцене:** `Assets/LAB/Scripts/ActionController.cs` (на `Room_Freezer/Pf_HW_Table (3)/HW_Supply` и используется шлюзом), `CharacterMover`, `MouseLook` (в сцене не найдены).

---

## 5. Editor-, QA- и диагностические скрипты [S]

Ни один Editor-скрипт **не запускается сам**: нет `[InitializeOnLoad]`, `DidReloadScripts`, `IPreprocessBuild`, `IProcessScene`. Всё вызывается из меню или окон.

### Runtime-файлы в папке Scripts

| Файл | Защита | Попадает в Android | Что делает |
|---|---|---|---|
| `FirstCycleQADriver.cs` + `.Presentation.cs` + `.Reality.cs` | `#if UNITY_EDITOR` (весь файл) | **Нет** | Play Mode QA первого цикла: перемещение Origin к томографу или порталу, решение колец, удержание осколка, ассерты, скриншоты Stage 3. Создаёт `EditorOnly_FirstCycleQA` (DontSave) |
| `BetaRiftRegression.cs` | `#if UNITY_EDITOR` | Нет | Регрессия «Beta Rift / Four fixes»; включает симулятор, добавляет `EditorSimulatorPose`, отключает `XRInputModalityManager` |
| `QuestVideoRegression.cs` | `#if UNITY_EDITOR` | Нет | Регрессия по видео с Quest: комната, луч, панели |
| `QuestStartupPlayProbe.cs` | `#if UNITY_EDITOR` | Нет | Лог прохода через CharacterController |
| `EditorSimulatorPose.cs` | `#if UNITY_EDITOR` | Нет | При `AfterSceneLoad`, **только если активен** `XRInteractionSimulator`, ставит `Camera Offset.y = 1.65` |
| **`QuestStartupTelemetry.cs`** | `#if UNITY_ANDROID && !UNITY_EDITOR` | **Да** | Автоматически (`RuntimeInitializeOnLoadMethod`) вешается на XR Origin в `Maingame_MR`. 180 с пишет в logcat позу, устройства, контакты CharacterController (каждые 0,25 с первые 10 с, затем раз в 5 с). Диагностика, **влияет на Android-сборку** (лог и небольшая нагрузка) |
| `RingPuzzleInput.cs` | тело под `UNITY_EDITOR` | компилируется пустым | — |
| Editor-хуки внутри runtime-классов | `#if UNITY_EDITOR` | Нет | `RealityShiftController.EditorPrimary` / `EditorRoomOverride` / `EditorMissingSurfaces`, `F8`; `PhaseCalibrationNetwork.EditorInput` / `EditorCreateRoomPreview`; `RingPuzzleController.EditorSolveRings`; `QuestTrackingBootstrap.Editor*`; `GripHandVisualPose.EditorApplyGripPose` и т. д. |

### Скрипты в `Scripts/Editor/`

Assembly-CSharp-Editor, в APK **не попадают**.

| Файл | Тип | Меняет сцену или ассеты? |
|---|---|---|
| `FirstCycleQAWindow` (меню *Tools/Spatial Rift/First Cycle QA*, Ctrl+Shift+F8) | Окно QA; кнопки Apply* и Run | Кнопки Apply* **меняют несохранённую сцену** |
| `FirstCycleSceneSetup.Apply` | Создаёт гнёзда, трещину и материалы в `_Project/FirstCycle` | **Да** (ассеты и сцена) |
| `RealitySceneSetup.Apply` | Создаёт `RealityMode_System`, материалы и шрифт | **Да** |
| `Stage3SceneSetup.Apply` | Голограмма томографа, панель, lore-меши | **Да** |
| `FlightPresentationSetup` (меню) | Материал полёта | **Да** |
| `BetaRiftAudit.Apply` / `Inspect` | Beta-изменения и инспекция | Apply — да |
| `QuestFourFixAudit` (Ctrl+Shift+F10) | Пол, хваты, голограмма, коллайдер осколка | Apply и FitCollider — да |
| `QuestStartupAudit` | Шлюз, стартовая калибровка, трассировки | FixAirlock и ApplyStartup — да |
| `QuestFourFixChecks` (Ctrl+Shift+F9) | Проверки, «read only» | Нет |
| `BetaRiftPlacementChecks`, `BetaRiftTrackingChecks` | Наборы проверок | Нет |
| `AnimationEventCleaner` (меню) | Удаляет пустые события клипа | **Да** (`SaveAssets`) |

**Вывод.** Setup- и Apply-скрипты — это инструменты, которыми сцена создавалась поэтапно. **Повторный запуск любого Apply может перезаписать ручные исправления, сделанные на Quest.** На этапе аудита ничего из этого не запускалось.

---

## 6. Полный поток первого игрового цикла

### 6.1 Последовательность [S]

| # | Этап | Классы, методы, объекты |
|---|---|---|
| 0 | **Порядок старта** | `QuestTrackingBootstrap` (exec −20000) → `XriMRUKCameraRig` (−100) → прочие (0) → `RealityShiftController` (50) → `GripHandVisualPose` (10000). На Android `QuestTrackingBootstrap.Awake` скрывает вид (`cullingMask = 0`, чёрный фон) и выключает локомоцию и `XRBodyTransformer`. `QuestStartupTelemetry` добавляется после загрузки сцены. `RingPuzzleController.Awake` скрывает голограмму, осколок и проектор, кэширует материалы и блокирует кольца (`requiresCalibration`). `PortalProgressController.Awake`: mask = 0, активный портал выключен, неактивная поверхность включена, трещина скрыта. `RingPiece.Start` перемешивает кольца случайно (1..7 шагов по 45°). `RingPuzzleController.Start` ставит триггер томографа `Action_1`. `RealityShiftController.Start` блокирует кольца и гасит их подсветку (0,08) |
| 1–2 | **Высота и направление** | `QuestTrackingBootstrap.Update` / `ProcessTracking`: запрос Floor, ожидание стабильной позы 0,75 с → `TryAlignTrackedStartup`: поворот по `QuestStartupForward` + сдвиг XR Origin так, чтобы голова оказалась над `spawnFloor` (−0.577, 0, −21.684). `ApplyFloorCorrection`: `Camera Offset.y = 0.18` (абсолютное значение каждый LateUpdate). `TryRevealTrackedView` показывает мир и включает локомоцию. Recenter: `OriginUpdated` → `PreserveWorldPoseAfterRecenter` |
| 3 | **Входной шлюз** | `ARAutoGatewayTrigger` ×2 на `Room_Entrance/Pf_Lab_Gateway`: когда горизонтальная дистанция камеры ≤ 2,5 м, один раз ставится `Action_1` / `Action_2` аниматора шлюза. Двери по пути (`ARAutoDoor`) открываются на 2 м. **Шлюз не связан с Reality Mode кодом** |
| 4 | **Запрос Reality Mode** | `RealityShiftController.Update`: если `Layer == Laboratory`, `Stage == NotRequested` и горизонтальная дистанция камеры до `RingPuzzleRoot` < **2,7 м** → `Stage = ShiftRequired` + `Hint("Калибровочный сигнал отсутствует…\nУдерживайте X…")`. Удержание X 0,4 с → `TryShift()`: проверка `QuestTrackingBootstrap.CanInteract` и стадии → `StartCoroutine(Shift(true))` |
| 4a | **Переход в реальность** | `Shift(true)`: `Layer = TransitionToReality`; сохраняется поза Origin; кольца блокируются; локомоция выключается (запоминаются флаги); камера: SolidColor, alpha 0, без HDR и пост-обработки; на Android `arCamera.enabled = true` и ожидание `subsystem.running` до 4 с (иначе откат и хинт «Passthrough недоступен»). Затем `dissolve.Capture(eye)` и волна `SetProgress` за 1,0 с → проверка, что Origin не сдвинулся (`LogError`, если сдвинулся) → `dissolve.Hide()`, `Layer = Reality`, `Stage = Anchors`, `BeginRoomSearch()` |
| 5 | **Комната** | `LoadRoom()` (Android): разрешение `OVRPermissionsRequester.ScenePermission` (системный диалог, ожидание 30 с) → активация `MRUK_DeviceRoom` → ожидание `OVRPlugin.initialized` (10 с) → `MRUK.LoadSceneFromDevice(false)` (20 с). `NoRoomsFound` или неполная комната → `MissingRoom` → **один** автоматический `CaptureAndReload()` (`OVRPlugin.RequestSceneCapture`, ожидание ухода и возврата фокуса, повторная загрузка). Ошибки → `RoomFeedback(...)` → `MRRoomSetupPanel` с кнопкой «Повторить / Настроить / Разместить передо мной» (Trigger или X). В Editor вместо этого `PhaseRoomPlacement.EditorTestWalls` и `EditorCreateRoomPreview` |
| 5a | **Размещение** | `PhaseRoomPlacement.TryPlace(room, eye)` → `Pose[3]` = {центр, левый якорь, правый якорь}; `ChooseDirection` → `TryDirection`. Затем `SpawnRoom` → `network.Spawn(poses)` и `GuidancePose` над центром (+0,64 м) |
| 6 | **MR-элементы** | `PhaseCalibrationNetwork.Spawn`: `Calibration network (runtime)` → `Central anomaly` (граница, барьер, мембрана, 2 сегмента связи) + `Phase anchor 1/2` + неактивное `Moving calibration core`. Параллельно `MRGuidancePanel.Sync` размещает панель, а `ScientistLoreEchoes.Sync` создаёт эхо-предметы |
| 7 | **Решение MR** | `PhaseCalibrationNetwork.Update`: якорь `CompletedAnchors` надо держать лучом и Trigger 0,85 с (`PhaseCalibrationTarget.IsHeld`); неверный якорь даёт фидбэк. После 2/2 через 0,7 с открывается барьер и появляется движущееся ядро; удержание 1,8 с → `CompleteCalibration()` → `CalibratedOnce` → `RealityShiftController.OnCalibrated`: `Stage = Calibrated`, хинт «Вернитесь… X». Сеть сворачивается за 0,8 с (`root.SetActive(false)`) |
| 8 | **Возврат** | X 0,4 с → `TryShift` (нужен `network.Calibrated`) → `Shift(false)`: `network.SetVisible(false)`, `dissolve.PrepareVisuals()`, обратная волна 1,0 с → `dissolve.Restore()` (материалы, коллайдеры, интерактивы, свет, громкость, скорость аниматоров), восстановление камеры и локомоции → `Stage = RingsUnlocked`, `puzzle.GrantCalibration()` (→ `CalibrationRestored` → `TomographStatusHologram.Unlock`: звук, хаптик левого контроллера, замок исчезает) + `RingUnlockPulse` |
| 9 | **Кольца** | `RingXRInput.Update`: наведение лучом + `activateInput.ReadWasPerformedThisFrame()` (Trigger) → `RingPiece.TryRotateOneStep(+1)` (только в одну сторону, 45°). После каждого поворота `Rotated` → `RingPuzzleController.OnRingRotated`: если все три `IsSolved` (шаг 0) → `CompletePuzzle()` |
| 10 | **Томограф** | `CompletePuzzle`: `State = Scanning`, взаимодействие выключено, `tomographAnimator.SetTrigger("Action_2")`. `TomographStatusHologram.CycleChanged(Scanning)` → `Completed` (затухание). `TomographAnimationEventRelay` на 39% клипа `Tomograph_Scan` → `BeginDisintegrationFromAnimationEvent()` → `DisintegratePuzzle()` (4 с: коллайдеры off, материалы в Transparent, масштаб до 0,75, крошки) |
| 11–12 | **Голограмма → осколок** | `MaterializePhysicalShard()`: `State = Hologram`, `ShardVisualGeometry.MatchHologram`, `Shard_Hologram` и `VFX_ShardProjector` включаются → 3 с → `State = Materializing`, `Shard_Physical` включается с `Reveal` 0..1 за 1,2 с, голограмма сжимается с 75% → проектор и EnergyCore выключаются → `idle.ResumeMovement`, `shard.SetAvailable(true)` (Grab и коллайдеры включены, «дом» запомнен), `State = ShardAvailable`. `ShardSpawnBurst` срабатывает в `OnEnable` |
| 13 | **Захват** | `XRGrabInteractable.selectEntered` → `HandleSelectEntered`: `State = Held`, двери на маршруте открываются (transit), `heldTime = 0`. Отпустил раньше 2 с → `ReturnHome()` (0,35 с) |
| 14 | **Полёт** | `Update`: `heldTime ≥ 2` → `PlayInsertionSequence()`: Preparing (0,5 с, заряд и хаптика) → grab выключен, Slipping (0,5 с, sphere-cast ограничивает отход) → `BuildRoute` (slip → Waypoint_0..4 → preApproach) → Signaling (0,4 с, импульс по маршруту, `portal.SetBlueArrivalCue`) → Flying (3,6 с) → Approaching (0,6 с) → Inserting (0,3 с) → привязка к `ShardSnapPoint_Left` |
| 15–16 | **Регистрация 1/3** | `IsInserted = true`, `State = Inserted`, `flightVFX.Land()` → UnityEvent `onShardInserted` → `PortalProgressController.RegisterBlueShard()` → `TryRegisterShard(Blue)` (бит 1 разрешён маской 1) → `registeredMask = 1`, `Count = 1`, `ProgressChanged(1)` (подписчиков нет) |
| 17 | **Голубая трещина** | `PlayBlueShardReaction()`: `framePulse.Play(голубой)`, `socketBurst`, пространственное раскрытие трещины от `VFXAnchor` (0,18 с вспышка, 2,2 с раскрытие, 0,65 с затухание) → `settled` → idle-пульс. `TryActivatePortal()` возможен только при 3/3 и **нигде в игре не вызывается** |
| — | **Состояние после 1/3** | `RealityShiftController.Update`: `RingsUnlocked && portal.Count == 1` → `Stage = BlueInserted`. Дальше X в лаборатории только выставляет невидимый хинт. Следующей задачи нет |

### 6.2 Сброс при новом запуске [S]

- Всё состояние в памяти. `PlayerPrefs`, файлов сохранения и `DontDestroyOnLoad`-объектов проекта **нет**. Новый запуск приложения равен свежей загрузке сцены.
- Статика `PhaseRoomPlacement` сбрасывается через `RuntimeInitializeOnLoadMethod(SubsystemRegistration)`.
- **Игровой функции «пройти снова» или сброса без перезапуска нет.**
- MRUK-комната хранится системой Quest. При следующем входе в MR она загружается заново.

### 6.3 Проверка в Play Mode [E]

**Что сделано:**

1. До начала проверки заголовок окна был `SpatialRift - Maingame_MR - Android - Unity 6.3 LTS (6000.3.8f1) <DX12>`, без «*», то есть несохранённых изменений не было.
2. Очищена Console, нажат Play.
3. Объект `XR Interaction Simulator` включён **во время Play Mode**, через галочку в Inspector. Это runtime-изменение, после Stop оно откатилось.
4. Удержание W в Game view (3 с).
5. Stop.

**Console:**

- При старте: **14 сообщений Info, 0 Warning, 0 Error.** Это сообщения SDK: `MRUK Shared … mruk_config.dat … default`, «OpenXR is not available. MRUK will not be able to use OpenXR features.», MRUK Graphics init, Meta XR Audio (acoustic settings, spatial voice limit 64, «No Meta XR Audio Room found»), [HRT] Rules/Prompt provider, [TestRunnerTools].
- После включения симулятора: +1 Info — «XRUIInputModule mouse and touch input will be disabled while the simulated devices are active».
- Итого 15 Info, 0 Warning, 0 Error. Логов проекта (`[RealityShift]`, `[QuestStartup]`, `[RealityPose]`) не было, что ожидаемо.

**Наблюдения:**

- Камера стоит на уровне пола. Причина: `EditorSimulatorPose` срабатывает только если симулятор активен в момент `AfterSceneLoad`, а в сцене он выключен. QA-инструменты проекта обходят это, добавляя компонент вручную.
- Клавиша W в XR Interaction Simulator двигает саму HMD, а не CharacterController через стик. Голова прошла в геометрию, и экран стал сплошным. **Это не эквивалент реального перемещения левым стиком на Quest.**

**Честный блокер полного прохождения в симуляторе:**

1. Симулятор выключен в сцене, Editor-офсет высоты не применяется без QA-инструментов.
2. Ручная навигация примерно на 40 м (шлюз → зал → коридор → томограф) WASD-перемещением HMD сквозь коллизии не отражает реальный путь.
3. Passthrough и MRUK в Editor недоступны: используется заглушка `EditorTestWalls` и тёмный фон, MRUK пишет «OpenXR is not available».
4. Точное наведение луча с удержанием Trigger 0,85 с и 1,8 с на движущемся ядре через скриншоты слишком ненадёжно.

**Полный цикл в Play Mode не воспроизводился.** Я **не** запускал `FirstCycleQADriver` или `BetaRiftRegression`, потому что они подменяют реальный путь (переносят Origin, эмулируют ввод).

---

## 7. Состояние головоломок и портала [S]

Единого `GameStateManager` **нет**. Состояние распределено по классам:

| Где | Что хранит |
|---|---|
| `RealityShiftController` | `Layer` (видимый слой) и `Stage` (`CalibrationStage` — только стадии голубой головоломки), `RoomState`, сообщения |
| `PhaseCalibrationNetwork` | прогресс MR-калибровки (якоря, барьер, ядро) |
| `RingPuzzleController` | `CycleState` томографа, `CalibrationGranted`, `puzzleSolved` |
| `RingPiece` ×3 | шаг кольца |
| `BlueShardGrabSequence` | `ShardState`, `IsInserted` |
| `PortalProgressController` | `registeredMask` (биты Blue = 1, Purple = 2, Red = 4), `IsActive` |
| `TomographStatusHologram` | визуальный статус |

Связи построены на прямых ссылках и событиях (`CalibratedOnce`, `CalibrationRestored`, `StateChanged`, UnityEvent `onShardInserted`). Дополнительно `RealityShiftController.Update` опрашивает `portal.Count`.

**Отсутствует:**

- таймер;
- подсказки и монитор;
- учёт подсказок;
- рекорд;
- меню;
- пролог;
- финал;
- `GameStage` из концепта (§22).

---

## 8. Что сделано качественно и подходит для переиспользования

1. **`LabPhaseDissolve`.** Волна растворения лаборатории с цветной кромкой и частицами; восстанавливает коллайдеры, интерактивы, свет, звук и аниматоры, не трогая иерархию. Цвет вынесен в `phaseColor`. Это прямое соответствие требованию концепта «один эффект — разные цвета».
2. **Каркас Reality Shift.** Удержание X 0,4 с, переход 1,0 с, контроль неизменности Origin, отключение и восстановление локомоции, passthrough через `ARCameraManager` с откатом при сбое.
3. **Загрузка MRUK-комнаты.** Разрешение, Space Setup без цикла повторных открытий, обработка `NoRoomsFound`, панель восстановления `MRRoomSetupPanel`.
4. **Геометрические утилиты `PhaseRoomPlacement`.** Высота пола под точкой, безопасная точка на стене, проёмы, мебель, видимость, детерминированный порядок стен по UUID.
5. **`PhaseCalibrationTarget`.** Универсальный «луч + удержание Trigger» на `XRSimpleInteractable`.
6. **`PhaseVisuals`.** Библиотека LineRenderer-визуалов.
7. **`PhasePanelPlacement` и внешний вид `MRGuidancePanel`.**
8. **Механика осколка:** `BlueShardGrabSequence` (удержание, возврат, маршрут с waypoint-ами, transit-двери), `BlueShardIdleEffect`, `ShardVisualGeometry`, `ShardSpawnBurst`.
9. **Портал:** `PortalFramePulse` (параметр цвета), маска осколков в `PortalProgressController`, шейдер `SpatialRift/CrackReveal` с пространственным раскрытием от точки.
10. **`QuestTrackingBootstrap`, `XriMRUKCameraRig`, `GripHandVisualPose`.** Решённые проблемы старта, высоты, recenter и MRUK-без-OVRManager. Их нельзя трогать.
11. **Готовые гнёзда** `Socket_Future_Right` и `Socket_Future_Top` (геометрия на месте).

---

## 9. Хрупкие места и технические риски

| # | Риск | Последствие |
|---|---|---|
| R1 | `RealityShiftController` жёстко завязан на голубую головоломку: `CalibrationStage`, `network`, `puzzle`, `TryShift` разрешает вход только в `ShiftRequired`, возврат — только при `network.Calibrated` | Для 2-й и 3-й головоломки его **придётся** расширять. Это ядро уже проверенного на Quest цикла: нужна обязательная регрессия на Quest |
| R2 | После 1/3 кнопка X «молчит»: `Message` не выводится нигде в runtime | Игрок не получает обратной связи |
| R3 | `PhaseCalibrationNetwork.Spawn` одноразовый, `AnchorCount = 2` — константа, на ней же завязаны `MRGuidancePanel`, `PhaseRoomPlacement.ValidateLayout`, `ScientistLoreEchoes` | Копировать для 2/3 нельзя: нужны новые MR-компоненты |
| R4 | Материализация осколка вшита в `RingPuzzleController` | Для фиолетового и красного нужен отдельный материализатор, а не копия контроллера колец |
| R5 | Файл `BlueShardGrabSequance.cs` содержит класс `BlueShardGrabSequence`: имя файла не совпадает с именем класса. В Play Mode предупреждений не было, и со слов пользователя на Quest это работает | Классическое ограничение Unity — совпадение имени файла и класса MonoBehaviour. Переименование или рефакторинг этого файла — риск потери ссылки в сцене. Не трогать без отдельной проверки |
| R6 | Имя трещины `"Сrack_01_blue"` начинается с кириллической «С» (U+0421) | Поиск по имени (`Find`, `Crack_*`) не сработает; путаница при добавлении `Crack_Purple` и `Crack_Red` |
| R7 | Маршрут полёта голубого осколка проходит через дверь `Room_Tomograph_Control (головоломка3)` (`transitDoors`) | Капсула и терминал 3-й головоломки не должны блокировать коридор и маршрут. Нужен повторный тест полёта после наполнения комнаты |
| R8 | Setup- и Apply-скрипты (`FirstCycleSceneSetup`, `RealitySceneSetup`, `Stage3SceneSetup`, `BetaRiftAudit`, `QuestFourFixAudit`, `QuestStartupAudit`) создают и перезаписывают объекты и материалы | Случайный запуск может откатить Quest-правки |
| R9 | `QuestStartupTelemetry` попадает в APK и 180 с пишет в logcat | Незначительная нагрузка; это диагностический код в релизе |
| R10 | Application ID `com.unity.template.ar_mobile`, Company `DefaultCompany` | При смене ID Quest увидит новое приложение (новые разрешения, новая комната) — не менять без решения |
| R11 | `JumpProvider` активен на правой A; `Teleport` и `Climb` присутствуют в rig | Возможные непреднамеренные действия; концепт их не предусматривает (не трогать без согласования) |
| R12 | Лаборатория — тысячи объектов (1121 PrefabInstance); `LabPhaseDissolve.Capture` проходит по всем рендерерам и создаёт материалы при каждом сдвиге | Производительность сдвига на Quest. Каждый новый сдвиг (3 головоломки × 2) повторяет нагрузку; нужен профайлинг [Q] |
| R13 | VFX Graph (`HologramProjectionRay_VFX`) и множество прозрачных эффектов на Vulkan / Quest | Производительность и overdraw [Q] |
| R14 | Портал: в сцене одновременно `PortalSurface_Inactive` (используется), `Portal_Inactive_Gray` (смешанные override-ы активности), `PortalFrame_Old` (выключен), пустой `GameObject` в корне | Неясно, что из этого актуально (вопрос 26) |
| R15 | Хинты лаборатории (`Message`) и цвет перехода фиксированы на голубой (`LabPhaseDissolve.phaseColor`, `PhaseCalibrationNetwork.color`, `BlueShardFlightVFX.Blue`, `RingXRInput`-подсветка) | При добавлении цветов легко сломать голубой, если менять общие поля вместо параметризации |
| R16 | В Editor нет XR-загрузчика; симулятор выключен в сцене; `EditorSimulatorPose` не срабатывает без QA-инструментов | Ручные Editor-тесты нерепрезентативны; полноценный тест — только на Quest или через QA-драйверы с явной пометкой |
| R17 | Нет Git-коммита или ветки перед будущими изменениями (по концепту §24 он нужен) | Откат возможен только по `AuditBackups/` |

---

## 10. Требования концепта ко второй головоломке (генератор и отражатели) [S, из концепта]

### Сектор и цвет

- Сектор 2 — «генератор». Основной цвет — **фиолетовый**.
- Объекты сектора: источник энергетического луча, **три отражателя**, приёмник.
- Награда — фиолетовый осколок.
- Задача на мониторе: «Найдите энергетический генератор» → «Восстановите порядок энергетического маршрута» → «Проведите луч через отражатели к приёмнику» → «Активируйте фиолетовый осколок».

### Этап 1 — VR, диагностика

- Источник даёт фиолетовый луч, схема маршрутизации повреждена.
- На **трёх отражателях** видны неактивные фазовые символы.
- Терминал сообщает: «Маршрут энергетического потока рассеян между слоями реальности».

### Этап 2 — MR

- Фазовый сдвиг (X).
- На **разных поверхностях** появляются **три фиолетовых энергетических следа**.
- Первый след заметен сразу. После его сканирования появляется **тонкая линия ко второму**, второй так же указывает на третий.
- В каждом следе свой символ, соответствующий одному отражателю.
- После сканирования всех трёх игра **сохраняет порядок символов**.
- Следы размещаются на безопасном расстоянии, доступны лучом, касаться стен не нужно.
- Общие MR-правила (§6): высота 1,0–1,8 м, не у углов, без перекрытий, приоритет поверхностей перед игроком и по бокам; для пустой комнаты 2×2 или 3×3 м достаточно стен и пола; мебель необязательна.

### Этап 3 — VR, настройка

- Возврат (X).
- Полученные символы **загораются на отражателях**.
- Игрок **вращает отражатели** и последовательно проводит луч.
- При попадании луча отражатель вспыхивает, активный участок цепи светится, правильное соединение сопровождается коротким звуком.
- При попадании в **конечный приёмник** система запускается и материализуется фиолетовый осколок.
- **MR показывает порядок, но не углы.** Основное решение — в лаборатории.

### Осколок и портал

- Общая механика: Grip, удержание 2 с, выскальзывание, полёт по дуге во **второе** гнездо, гнездо загорается фиолетовым.
- Портал **2/3**: фиолетовая трещина `Crack_Purple` соединяется с голубой ближе к центру, серое мерцание заметнее, гул сильнее, проход закрыт.

### Reality Shift и подсказки

- **Reality Shift:** тот же эффект, частицы и кромка **фиолетовые**, свой звуковой акцент.
- **Подсказки:** подробная подсказка (замок, Trigger, подтверждение) усиливает пульсацию нужных MR-объектов. Голограмма-подсказка показывает принцип, но не углы. Текущая задача на мониторе. *Монитор и система подсказок пока не существуют.*
- **Звуки:** работа генератора, попадание луча в отражатели, короткий фиолетовый мотив, сканирование и успешное получение данных.

### Чего концепт не определяет

Это вопросы раздела 16:

- ось и шаг вращения;
- способ взаимодействия с отражателем;
- символы;
- длительность сканирования;
- форма «линии к следующему следу»;
- что делать при недостатке поверхностей;
- является ли порядок символов порядком прохождения луча;
- место материализации.

---

## 11. Требования концепта к третьей головоломке (капсула) [S, из концепта]

### Сектор и цвет

- Сектор 3 — «капсула». Основной цвет — **красный**.
- Объекты сектора: закрытая стабилизационная капсула, терминал, системы **питания** (молния), **охлаждения** (снежинка), **давления** (круговая шкала).
- Награда — красный осколок с **«более тревожным эффектом»**.

### Этап 1 — VR

- При первом запуске терминал показывает **повторяющуюся последовательность из трёх символов** — порядок устранения утечек.
- Последовательность можно повторно просмотреть.

### Этап 2 — MR

- Фазовый сдвиг.
- На **трёх поверхностях** появляются красные аномалии с символами систем.
- Их нужно сканировать **в порядке терминала**.
- Правильный выбор: аномалия запечатывается и перестаёт пульсировать.
- Ошибка: уже выбранные элементы **мягко сбрасываются**, штрафа времени нет.
- После правильной последовательности исчезают все утечки.

### Этап 3 — VR

- Возврат к капсуле.
- Терминал получает **точные допустимые диапазоны**.
- Игрок регулирует питание, охлаждение и давление. **Изменение одного параметра может немного влиять на другие.**
- Нужно **одновременно удержать** все три в зелёных зонах.
- Защитный контур отключается, капсула открывается, материализуется красный осколок.

### Осколок, портал и финал

- **Осколок:** общая механика, полёт в **третье, верхнее центральное** гнездо.
- **Портал 3/3:** красная трещина `Crack_Red`, все три линии соединяются, общий импульс по раме, **центральный узел становится интерактивным**.
- **Финальная активация:** луч на центральный узел + Trigger → трещины расширяются → `PortalSurface_Inactive` исчезает → включается полный фиолетовый `VFX_ActivePortal`. **Не автоматически.**
- **Финал (§17–18):**
  - все гнёзда горят, импульсы по лаборатории;
  - основная музыка сменяется финальной темой;
  - монитор предлагает вернуться;
  - активация узла → портал формируется;
  - игрок сам входит → эхо-переход → passthrough → портал растворяется → голографический экран результата: время, рекорд, число подсказок, «НОВЫЙ РЕКОРД», «ПРОЙТИ СНОВА», «ГЛАВНОЕ МЕНЮ»;
  - таймер останавливается при входе в портал;
  - «ПРОЙТИ СНОВА» сбрасывает всё.
- **Reality Shift:** **красные** частицы и кромка; в финальном портале допустимо сочетание трёх цветов.
- **Блокировки X** (§4): во время материализации, полёта, удержания важного предмета и уже идущего перехода. При этом отрицательный звук и слабая вибрация.

### Чего концепт не определяет

Это вопросы раздела 16:

- случайна ли последовательность;
- тип регуляторов;
- диапазоны;
- формула взаимовлияния;
- нужно ли удерживать зелёные значения какое-то время или есть дрейф;
- как терминал показывает последовательность;
- длительность сканирования утечки;
- где именно находится сектор капсулы.

---

## 12. Предлагаемая архитектура второй и третьей головоломок

> Предложение. **Реализация не начиналась.** Всё, что затрагивает существующие файлы, требует вашего подтверждения (раздел 16).

### 12.1 Принципы

- Первый цикл не переписывается. Существующие классы голубой головоломки остаются как есть; к ним добавляются адаптеры и наблюдатели.
- Один Reality Shift на всю игру, цвет — параметр (`LabPhaseDissolve.phaseColor` уже существует).
- Новые головоломки — новые компоненты. Копирование `RingPuzzleController`, `PhaseCalibrationNetwork` и `BlueShardGrabSequence` запрещено.
- Все управляющие компоненты новых головоломок — вне `LabRoot`, иначе `LabPhaseDissolve` отключит их коллайдеры, интерактивы, свет, звук и аниматоры. Лабораторная визуальная часть генератора и капсулы — **внутри `LabRoot`**, чтобы растворялась вместе с лабораторией.

### 12.2 Новые и расширяемые компоненты

| Компонент | Тип | Суть |
|---|---|---|
| `GameProgress` (кандидат на `GameStateManager` из концепта) | **новый**, на `RealityMode_System` или новом корне вне `LabRoot` | Единое состояние `GameStage` (FindGenerator … ActivatePortal). Для голубого — только **наблюдает** существующие события (`RingPuzzleController.StateChanged`, `PortalProgressController` и т. п.), ничего в них не меняя. Определяет «активную MR-задачу» и её цвет |
| `IRealityPhase` / `RealityPhaseBase` | **новый** интерфейс | `bool WantsReality`, `bool CanReturn`, `Color PhaseColor`, `OnRealityEntered(MRUKRoom, eye)`, `OnRealityExiting()`, `string GuidanceText`. Реализации: `BlueCalibrationPhase` (адаптер над существующим `PhaseCalibrationNetwork`, повторяющий текущее поведение 1:1), `PurpleTracePhase`, `RedLeakPhase` |
| `RealityShiftController` | **расширение** (самое рискованное место) | Минимальная правка: если активна не голубая фаза, `TryShift`, `SpawnRoom` и `OnCalibrated` делегируют решение текущей `IRealityPhase`. Ветка голубой головоломки остаётся побайтно прежней. Перед сдвигом выставляется `dissolve.phaseColor`. Добавить «Фазовый сигнал не обнаружен» и блокировки (вопрос 2) |
| `PhaseSurfacePlacement` | **новый** static | Размещение N точек на стенах и полу (1,0–1,8 м, разнесение, не у углов, не друг на друге) на утилитах `PhaseRoomPlacement`. Нужно сделать public 3–4 private-метода (`InwardNormal`, `WithinPlane`, `FreeClear`, `Visible`) — **минимальная правка общего файла**, поведение не меняется |
| `PhaseTrace` (фиолетовый след), `PhaseLeak` (красная утечка) | **новые** | Runtime-визуал на `PhaseVisuals` + `XRSimpleInteractable` + `PhaseCalibrationTarget` (наведение и удержание Trigger). Символ, состояние, пульс |
| `PurpleTraceChain` / `RedLeakSequence` | **новые** | Логика цепочки 1 → 2 → 3 с линией-указателем; проверка порядка, мягкий сброс |
| `ReflectorPuzzleController`, `Reflector`, `BeamRenderer`, `BeamReceiver`, `GeneratorTerminal` | **новые**, VR | Лучевой маршрут (`LineRenderer` + сегментная проверка), пошаговое вращение по шаблону `RingPiece` / `RingXRInput`, символы с подсветкой по данным `PurpleTraceChain` |
| `CapsuleController`, `CapsuleTerminal`, `StabilizerDial` ×3 | **новые**, VR | Последовательность символов, диапазоны, взаимовлияние, удержание в зелёной зоне |
| `ShardMaterializer` | **новый** | Голограмма → физический осколок (логика вынесена по образцу `RingPuzzleController.MaterializePhysicalShard`). Голубой продолжает использовать старую реализацию |
| Осколки purple / red | **новые экземпляры** того же префаба осколка (guid `8ad137f6…`) + материалы | `BlueShardIdleEffect` (цвет — serialized). Для полёта нужен параметризуемый вариант `BlueShardGrabSequence` / `BlueShardFlightVFX` (цвет, вызов cue). Предпочтительно небольшое расширение: поле `ShardId`, цвет VFX, обобщённый `SetArrivalCue(id)`, со значениями по умолчанию, равными текущему голубому поведению. **Альтернатива** без касания голубого файла — новый класс-наследник или обёртка (вопрос 22) |
| `PortalProgressController` | **расширение** | Сериализуемые блоки `Purple` / `Red` (crack, socket renderer, VFX anchor, burst); обобщённая корутина реакции; `supportedShardMask` 1 → 3 → 7 по мере готовности; соединение трещин; центральный узел (`XRSimpleInteractable`) → `TryActivatePortal`. Голубые поля и поведение не меняются |
| Сцена | **новые объекты** | Генератор в `Room_Laboratory_2 (головоломка2)` (?), капсула в `Room_Tomograph_Control (головоломка3)` (?); `Seat/ShardSnapPoint_*` и `ShardApproachPoint_*`, `VFXAnchor/InsertionBurst` для `Socket_Future_Right` и `Socket_Future_Top`; маршруты `PurpleFlightRoute` и `RedFlightRoute`; `PortalCracks/Crack_Purple` и `Crack_Red` (спрайты + материал `CrackReveal`); центральный узел |
| Материалы, VFX, звуки | **новые** | Фиолетовые и красные варианты `PhaseEnergy`, `PhaseParticles`, `SocketEnergy`, `CrackReveal`, `ShardFlightEnergy`, голограммы осколка; процедурные тоны (как в `BlueShardFlightVFX` и `TomographStatusHologram`) или реальные аудиофайлы — вопрос 24 |
| QA | **новые** Editor-only | Драйверы по образцу `FirstCycleQADriver` для цикла 2 и 3, с явной пометкой «синтетический тест». Регрессия первого цикла после каждого изменения общих файлов |

### 12.3 Чего не делать

- Не копировать `RingPuzzleController` ради материализации.
- Не копировать `PhaseCalibrationNetwork` и не увеличивать `AnchorCount`.
- Не создавать второй `RealityShiftController` или второй эффект перехода.
- Не размещать управляющие скрипты внутри `LabRoot`.
- Не запускать существующие Setup- и Apply-инструменты для новой работы.
- Не переименовывать `"Сrack_01_blue"` и `BlueShardGrabSequance.cs` без отдельного решения.

---

## 13. Поэтапный план будущей реализации

Каждый шаг заканчивается Editor-проверкой, регрессией первого цикла и, если затронуты общие системы, проверкой на Quest.

| Этап | Содержание | Затрагивает существующее |
|---|---|---|
| 0 | Ответы на вопросы раздела 16; Git-коммит или ветка текущего состояния (делаете вы или по отдельному разрешению) | — |
| 1 | `GameProgress` в режиме наблюдателя за голубым циклом. Логи стадий. **Регрессия первого цикла на Quest** | только добавление объекта и скрипта |
| 2 | Абстракция `IRealityPhase` + `BlueCalibrationPhase`-адаптер; параметр цвета перехода; «Фазовый сигнал не обнаружен»; блокировки X с отрицательным звуком и вибрацией (по решению) | **`RealityShiftController`** — обязательная регрессия на Quest |
| 3 | Портал 2/3 и 3/3: точки посадки в будущих гнёздах, `Crack_Purple` / `Crack_Red`, обобщённая реакция, центральный узел, `TryActivatePortal` (пока через Editor-QA) | **`PortalProgressController`**, `PortalSystem` |
| 4 | Головоломка 2, VR-часть: генератор, 3 отражателя, луч, приёмник, символы (временно разблокированы через Editor-хук) | новые объекты в `Room_Laboratory_2` |
| 5 | Головоломка 2, MR: `PhaseSurfacePlacement`, `PhaseTrace` ×3, цепочка и линия, фиолетовый сдвиг; связь «порядок символов → отражатели». Quest-тест в комнатах 2×2, 3×3 и обычной | `PhaseRoomPlacement` (public-утилиты) |
| 6 | `ShardMaterializer` + фиолетовый осколок + маршрут во второе гнездо → 2/3 | возможно, `BlueShardGrabSequence` / `BlueShardFlightVFX` (параметризация) |
| 7 | Головоломка 3, VR: терминал и последовательность, капсула, 3 регулятора | новые объекты в `Room_Tomograph_Control` (проверить маршрут голубого полёта) |
| 8 | Головоломка 3, MR: `PhaseLeak` ×3, порядок, мягкий сброс, красный сдвиг | — |
| 9 | Красный осколок → 3/3 → активация центрального узла → `Portal_Active_Purple`; определённое «завершение основного цикла» (вопрос 21) | `PortalProgressController` |
| 10 | Полный проход на Quest без QA-хуков, профайлинг сдвигов, проверка всех трёх полётов | — |

**Вне этих этапов (по концепту, если подтвердите):** монитор задач, подсказки, таймер, рекорд, MR-меню, пролог, возвращение домой, экран результата.

---

## 14. План проверок

### Editor [E]

- **Компиляция:** без ошибок и новых предупреждений.
- **Ссылки Inspector:** нет Missing.
- **Код:** `#if UNITY_EDITOR` вокруг всех тестовых хуков.
- **Тест сохранения:** после Play Mode сцена не помечена «*».
- **Регрессия первого цикла:** существующие `FirstCycleQAWindow`, «Run full cycle + assertions» и `BetaRiftRegression`. В отчёте помечаются как **синтетические** (переносят Origin и эмулируют ввод).

### XR Interaction Simulator [E]

**Как запускать:**

- симулятор включать **только в Play Mode** (или через QA-драйвер, который добавляет `EditorSimulatorPose`);
- комната — `EditorTestWalls` или `EditorRoomOverride` (MRUK-комната из префаба), или `EditorMissingSurfaces` для негативного пути;
- X = F8.

**Что проверять:**

- порядок стадий;
- блокировки;
- сохранение повёрнутых отражателей и значений терминала через несколько сдвигов;
- позиция Origin неизменна (`OriginShiftError`);
- маски портала (1 → 3 → 7);
- отсутствие повторной регистрации;
- `TryActivatePortal` только при 3/3.

**Чего нельзя проверить:** passthrough, реальные стены, разрешения, Space Setup, точность луча на дистанции.

### Quest 3S [Q]

**Обязательно после каждого этапа, затрагивающего общие системы:**

1. Полный первый цикл до 1/3. Повторять как регрессию после этапов 2, 3, 6, 7, 9.
2. Passthrough: нет чёрного кадра; длительность перехода 0,8–1,2 с; цвета purple / red.
3. MRUK: размещение 3 следов и 3 утечек в пустой комнате 2×2 и 3×3, в комнате с мебелью, без двери; повторный вход; отказ разрешения; отмена Space Setup.
4. Читаемость символов и линий на дистанции; удобство луча и Trigger.
5. Полёты фиолетового и красного осколков: двери, коллизии, точность посадки.
6. Recenter и пауза приложения во время MR.
7. Производительность: стабильные 72 Гц во время сдвига (`LabPhaseDissolve.Capture`), лаборатория со всеми эффектами, логи `OVR Metrics`.
8. Хаптика и пространственный звук.
9. Полный проход 0/3 → 3/3 → активация портала без QA-хуков.

### Что невозможно проверить без Quest

- реальный passthrough;
- данные MRUK;
- системные разрешения и Space Setup;
- Floor-трекинг и коррекция высоты;
- эргономика луча, Grip и удержаний;
- хаптика;
- производительность и тепловой режим;
- итоговый Android-манифест (USE_SCENE, passthrough);
- поведение при recenter и паузе.

---

## 15. Расхождения между концептом и проектом

| # | Концепт | Проект | Статус |
|---|---|---|---|
| D1 | MR-часть 1-й головоломки: **одна крупная** голубая аномалия на ближайшей стене, удержание Trigger ~1 с | Центральная аномалия (свободно в комнате, от дверного проёма) + **2 якоря на боковых стенах** по порядку (0,85 с) + барьер + **движущееся ядро** (1,8 с) | Принято пользователем, третий якорь не возвращать. Фиксирую расхождение текста концепта |
| D2 | X доступна всегда; без MR-задачи показывается комната и «Фазовый сигнал не обнаружен» | X работает только в `ShiftRequired` (≤ 2,7 м от томографа); возврат — только после калибровки. После 1/3 X ничего не делает | **Вопрос 2** |
| D3 | Обучающая подсказка «Удерживайте X…» в лаборатории | Текст формируется в `RealityShiftController.Message`, но **в runtime его никто не отображает** (подписчик — только QA-проверка «future monitor»). В лаборатории есть только голограмма «Калибровка недоступна» с замком и отказ при попытке вращать кольцо | **Вопрос 3** |
| D4 | Отрицательный звук и вибрация при недоступном сдвиге; вибрация по завершении перехода | Нет | Вопрос 2 |
| D5 | Блокировки X: материализация, полёт, удержание предмета | Явных нет; косвенно блокируется стадией | Нужно для 2/3 |
| D6 | Портал: `Crack_Blue`, `Crack_Purple`, `Crack_Red`, `VFX_ActivePortal`, `PortalSurface_Inactive` | `"Сrack_01_blue"` (кириллическая С), `Portal_Active_Purple`, `PortalSurface_Inactive`, лишние `Portal_Inactive_Gray` и `PortalFrame_Old` | Вопросы 25 и 26 |
| D7 | Аномалии 1,0–1,8 м на стенах, полу и других поверхностях | Якоря на боковых стенах 1,2–1,5 м; центр не на стене (~1,35 м над полом) | Для 2/3 — вопрос 13 |
| D8 | Старт: MR-меню → пролог → центральный зал лицом к порталу | Старт сразу в лаборатории у входного шлюза (z ≈ −21,7) | Вне текущего этапа; вопрос 23 |
| D9 | Пользователь: «шлюз → запускается Reality Mode» | Шлюз только анимируется по близости; Reality Mode запускается удержанием X рядом с томографом | Уточнить формулировку (вопрос 1) |
| D10 | Сектор 2 «генератор», сектор 3 «капсула» | В сцене есть `Room_Laboratory_2 (головоломка2)` и `Room_Tomograph_Control (головоломка3)` с типовой мебелью; объектов генератора и капсулы нет | Вопрос 12 |
| D11 | `GameStateManager`, `GameStage`, монитор, подсказки, таймер, рекорд, экран результата | Отсутствуют | Вопрос 23 |
| D12 | §23 концепта: «не реализовано» — переключение, MRUK, гнёзда, трещина, испарение и т. д. | Всё перечисленное для 1-й головоломки уже реализовано | Раздел концепта устарел |
| D13 | §24: Git-коммит перед изменениями | Нет данных о коммите текущего состояния (в задаче коммиты запрещены) | Вопрос 27 |
| D14 | Переход: звук лаборатории фильтруется, MR-атмосфера, фильтрованная музыка | Звук лаборатории глушится (громкость 0), музыки и MR-атмосферы нет | Вопрос 24 |
| D15 | Кольца: «метки образуют единый контур» | Каждое кольцо — 8 положений по 45°, вращение только в одну сторону по Trigger | Соответствует по сути; фиксирую |
| D16 | Управление в концепте: прыжка нет | `JumpProvider` на правой A активен; Teleport и Climb в rig | Вопрос 28 |

---

## 16. Вопросы, без ответа на которые нельзя безопасно начинать разработку

### Общие

1. **Шлюз и Reality Mode.** В коде шлюз только открывается по близости, а Reality Mode запускается удержанием X в 2,7 м от томографа. Это и есть принятое поведение? Или шлюз должен быть связан с Reality Mode?
2. **Поведение X вне активной MR-задачи.** Нужно ли сейчас реализовать концептное поведение (показывать комнату + «Фазовый сигнал не обнаружен»; отрицательный звук и вибрация при блокировке)? Или оставить текущее (X работает только когда головоломка требует)? Это меняет `RealityShiftController`, то есть первый цикл.
3. **Подсказка «Удерживайте X».** В runtime она не отображается в лаборатории. На Quest это наблюдается так же? Это намеренно или пропуск? Если пропуск — исправлять ли сейчас, ведь это первый цикл?
4. **Разрешение на минимальное расширение общих файлов.** Можно ли расширять `RealityShiftController`, `PortalProgressController`, `PhaseRoomPlacement` (сделать public 3–4 private-утилиты), `BlueShardGrabSequence` / `BlueShardFlightVFX` (параметризация по `ShardId` с голубыми значениями по умолчанию)? Или нужен вариант без единой правки существующих файлов (дороже, с дублированием)?
5. **`GameStateManager` из концепта.** Вводить ли его сейчас (как наблюдатель, без переписывания голубого цикла)? Или ограничиться локальной логикой 2/3?
6. **Порядок прохождения.** Строго 1 → 2 → 3 (сектора 2 и 3 заблокированы до предыдущего осколка)? Или можно проходить в любом порядке? Если в любом — какой цвет перехода и какая MR-задача, когда активны две?

### Головоломка 2

7. **Отражатели.** Ось вращения, шаг (как у колец — 45°? другой?), направление (одно или оба), способ ввода (Trigger по наведению, как у колец? Grip и поворот?).
8. **Геометрия цепи.** Порядок символов, полученный в MR, — это порядок, в котором луч должен пройти отражатели? Расположение отражателей допускает несколько маршрутов, и порядок выбирает правильный? Или порядок только подсвечивает символы, а угол — отдельная задача? Сколько верных решений?
9. **Блокировка до MR.** Можно ли вращать отражатели до сканирования следов? Что происходит при неверной конфигурации (луч уходит в стену? обратная связь?)
10. **Символы.** Какие именно (фигуры, глифы)? Есть ли графика, или нарисовать процедурно, как в `PhaseVisuals`?
11. **Следы.** Время удержания Trigger при сканировании (0,85 с, как у якорей? 1 с, как в концепте?). Можно ли использовать пол? Минимальное расстояние между следами? Как выглядит «тонкая линия» ко второму и третьему следу (в пространстве комнаты от следа к следу)? Что делать, если безопасных поверхностей меньше трёх (fallback перед игроком, как в концепте §6)?
12. **Расположение секторов.** Генератор — в `Room_Laboratory_2 (головоломка2)`, капсула — в `Room_Tomograph_Control (головоломка3)`? Есть ли модели генератора, отражателей, приёмника, капсулы, терминала, или собирать из ProBuilder и LAB-префабов?
13. **Правила размещения.** Для 2/3 — концептные 1,0–1,8 м или текущие проверенные 1,2–1,5 м?
14. **Фиолетовый осколок.** Где материализуется (над приёмником? отдельный проектор, как у томографа — с голограммой `Shard_Hologram`)? Тот же меш, что у голубого? Подтвердите, что он летит в **правое** гнездо (`Socket_Future_Right`).

### Головоломка 3

15. **Последовательность.** Фиксированная или случайная для каждого прохождения? Каждый символ ровно один раз (перестановка 3 символов)? Как терминал её показывает (цикл символов с паузами? анимация?) и как её пересмотреть?
16. **Утечки.** Время удержания при сканировании; ошибка — сброс всех уже запечатанных (они снова начинают пульсировать)? Есть ли подсказка, какая следующая?
17. **Регуляторы.** Тип (ручки-«крутилки», ползунки, кнопки ±?), ввод (Trigger / Grip?), шаг, диапазон, ширина зелёных зон, точная модель взаимовлияния («немного влияет на другие» — коэффициенты?), есть ли дрейф во времени, сколько секунд держать всё в зелёной зоне?
18. **«Терминал получает точные допустимые диапазоны».** Что именно меняется после MR (зелёные зоны появляются только после MR? регуляторы заблокированы до MR?)
19. **Красный осколок.** Что такое «более тревожный эффект»; место материализации (внутри капсулы?); подтвердите полёт в **верхнее** гнездо.
20. **Маршрут голубого полёта.** Он проходит через дверь `Room_Tomograph_Control`. Подтвердите, что капсулу можно ставить в эту комнату и не перекрывать маршрут.

### Финал и рамки этапа

21. **«Основной игровой цикл завершается».** Что именно считается завершением на этом этапе: (a) 3/3 + интерактивный центральный узел; (b) + активация узла и включение `Portal_Active_Purple`; (c) + вход в портал, возврат в passthrough и экран результата?
22. **Параметризация полёта.** Допустима ли правка `BlueShardGrabSequence` и `BlueShardFlightVFX` (с сохранением голубых значений по умолчанию)? Или делать новые классы для фиолетового и красного?
23. **Остальной объём.** Монитор задач, подсказки, таймер, рекорд, MR-меню, пролог — входят в текущую работу или позже?
24. **Аудио.** Есть ли готовые аудиофайлы (мотивы, звуки генератора, капсулы, перехода)? Или пока процедурные тоны, как в текущем коде?
25. **Трещины.** Есть ли спрайты для `Crack_Purple` и `Crack_Red` (как для `"Сrack_01_blue"`)? Новые называть по концепту (`Crack_Purple`, `Crack_Red`), а голубую оставить с кириллической «С»?
26. **Объекты портала.** Что такое `Portal_Inactive_Gray`, `PortalFrame_Old` и пустой корневой `GameObject`? Это актуальные объекты или остатки (не трогать — просто уточнить роль)?
27. **Git.** Сделаете ли вы коммит или ветку текущего состояния перед началом? Разрешены ли мне коммиты на следующих этапах?
28. **Прыжок и телепорт.** `JumpProvider` на правой A и Teleport / Climb в rig — оставить как есть?

---

## 17. Просмотренные ключевые файлы

### Настройки и окружение

- `ProjectSettings/ProjectVersion.txt`
- `ProjectSettings/EditorBuildSettings.asset`
- `ProjectSettings/ProjectSettings.asset`
- `ProjectSettings/GraphicsSettings.asset`
- `ProjectSettings/QualitySettings.asset`
- `ProjectSettings/TagManager.asset`
- `ProjectSettings/EditorSettings.asset`
- `ProjectSettings/XRSettings.asset`
- `ProjectSettings/XRPackageSettings.asset`
- `Packages/manifest.json`
- `Packages/packages-lock.json`
- `Assets/XR/XRGeneralSettings.asset`
- `Assets/XR/Loaders/OpenXRLoader.asset`
- `Assets/XR/Settings/OpenXR Package Settings.asset`
- `Assets/XR/Settings/OpenXR Editor Settings.asset`
- `Assets/XR/UserSimulationSettings/*`
- `Assets/XRI/Settings/Resources/XRDeviceSimulatorSettings.asset`
- `Assets/XRI/Settings/Resources/XRInteractionRuntimeSettings.asset`
- `Assets/XRI/Settings/XRInteractionEditorSettings.asset`
- `Assets/Oculus/OculusProjectConfig.asset`
- `Assets/Resources/OculusRuntimeSettings.asset`
- `Assets/Resources/OVRBuildConfig.asset`
- `Assets/Resources/InputActions.asset`
- `Assets/Resources/DevAgentSettings.asset`
- `Assets/Plugins/Android/AndroidManifest.xml`
- `Assets/Settings/URP-Performant.asset`
- `Assets/Settings/URP-Performant-Renderer.asset`
- `Library/EditorUserBuildSettings.asset` (бинарный, строки)
- `Library/BuildSettings.asset`
- `Library/BuildProfileContext.asset`
- `Library/BuildProfiles/*.asset`
- `Library/LastSceneManagerSetup.txt`
- `Library/EditorInstance.json`
- `Library/EditorOnlyScriptingSettings.json`
- `Logs/Packages-Update.log`
- `Logs/AssetImportWorker0.log`

### Сцена и префабы

- `Assets/_Project/Scenes/Maingame_MR.unity` (полный разбор: 4345 YAML-документов, 1121 PrefabInstance, 160 MonoBehaviour)
- `Assets/_Project/Assets/Prefabs/XR_Setup.prefab`
- `Assets/Samples/XR Interaction Toolkit/3.5.1/Starter Assets/Prefabs/XR Origin (XR Rig).prefab`
- `XRI Default Input Actions.inputactions`
- `Assets/LAB/Prefabs/Pf_Tomograph.prefab`
- `.meta` файлы Pf_Tomograph, Pf_Lab_Gateway, Pf_Lab_Doors, Hands-префабов, Holograms-префабов
- `.meta` всех файлов `_Project/Scripts`, `Shaders`, `FirstCycle`, `RealityMode`, `Materials`
- `.meta` ключевых классов XRI (locomotion, `XRInputModalityManager`)
- `ScientistLorePropSet.prefab`
- `SpatialRift_SimulationEnvironment.prefab`

### Скрипты

Прочитаны полностью:

- `RealityShiftController`
- `PhaseCalibrationNetwork`
- `PhaseCalibrationTarget`
- `PhaseRoomPlacement`
- `PhasePanelPlacement`
- `PhaseVisuals`
- `LabPhaseDissolve`
- `MRGuidancePanel`
- `MRRoomSetupPanel`
- `ScientistLoreEchoes`
- `ScientistLorePropSet`
- `RingPuzzleController`
- `RingPiece`
- `RingPuzzleInput`
- `RingXRInput`
- `TomographAnimationEventRelay`
- `TomographStatusHologram`
- `BlueShardGrabSequance`
- `BlueShardFlightVFX`
- `BlueShardIdleEffect`
- `ShardSpawnBurst`
- `ShardVisualGeometry`
- `PortalProgressController`
- `PortalFramePulse`
- `QuestTrackingBootstrap`
- `XriMRUKCameraRig`
- `GripHandVisualPose`
- `HandAnimator`
- `EditorSimulatorPose`
- `ARAutoDoor`
- `ARAutoGatewayTrigger`
- `ARLabPlacement`
- `ARVirtualMovement`
- `QuestStartupTelemetry`
- `FirstCycleQAWindow`
- `LAB/Scripts/ActionController`

Просмотрены структурно (условная компиляция, точки входа, запись в сцену):

- `FirstCycleQADriver`, `FirstCycleQADriver.Presentation`, `FirstCycleQADriver.Reality`
- `BetaRiftRegression`
- `QuestVideoRegression`
- `QuestStartupPlayProbe`
- все 12 файлов `Scripts/Editor/*`

### Шейдеры

- `CrackReveal`
- `LabPhaseDissolve`
- `PhaseBarrier`
- `PhaseEcho`
- `PortalEnergy`
- `ShardFlightEnergy`

### Структура

Только листинги:

- `AuditBackups/` (9 снимков)
- `Assets/LAB/Prefabs`
- `Assets/Samples`
- `Assets/MobileARTemplateAssets`
- `Build/`
- `Temp/`

---

## 18. Подтверждение, что проект, сцены и файлы не изменялись

**Не делалось:**

- не было правок скриптов, сцен, префабов, материалов, шейдеров, Input Actions, Project Settings, пакетов и Build Profile;
- не запускались Build, Build And Run, установка на Quest;
- не было Git-коммитов;
- не обновлялись пакеты;
- не удалялись файлы;
- не применялось форматирование;
- не запускались Setup-, Apply- и QA-инструменты проекта;
- не сохранялись сцены.

**Как анализировались файлы.** Все файлы читались как копии в изолированном рабочем пространстве. В папку проекта ничего не записывалось.

**Действия в Unity Editor:**

1. Clear Console.
2. Play.
3. Включение `XR Interaction Simulator` **только в Play Mode**.
4. Удержание W в Game view.
5. Stop.

После Stop заголовок окна — `SpatialRift - Maingame_MR - Android - …` **без «*»**. Галочка активности `XR Interaction Simulator` снова выключена. Сцена не сохранялась.

**Сверка временных меток до и после Play Mode:**

- `Assets/_Project/**`: все 568 записей, **ни одна** не изменилась по mtime и размеру, добавленных или удалённых нет;
- `ProjectSettings/*`: совпадают;
- `Packages/*`: совпадают;
- `Assets/Resources`, `Assets/XR/**`, `Assets/XRI/Settings/Resources`, `Assets/Oculus`: совпадают;
- корневой список `Assets`: совпадает.

**Что могло измениться и не является файлами проекта:**

- в `Library/`, `Temp/`, `UserSettings/` Unity сам обновляет служебные файлы при входе в Play Mode;
- Console очищена (в памяти).

**Что было до моих действий:**

- `Temp/__Backupscenes/0.backup` с меткой 03.10.2026 01:55:57 МСК — создан Unity до начала моей работы;
- `Maingame_MR.unity` сохранён в то же время (01:55:57). Сама сцена не менялась.

**Отчёт сохранён** только в рабочем пространстве этой сессии (`SpatialRift_Audit_Report.md`). В папку проекта он не записывался.

**На этом этап аудита завершён. Реализацию не начинаю до вашего подтверждения плана и ответов на вопросы раздела 16.**
