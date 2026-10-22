#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

public static partial class SpatialRiftBridgeCommands
{
    const string GameMusicLabPath = "Assets/_Project/Audio/Music/MUS_Laboratory_ThreeNotes.wav";
    const string GameMusicFinalPath = "Assets/_Project/Audio/Music/MUS_Finale_GatewayProtocol.wav";

    public static string MusicSpatialUpgrade(string args)
    {
        var scene = SceneManager.GetActiveScene();
        if (EditorApplication.isPlaying || scene.path != "Assets/_Project/Scenes/Maingame_MR.unity" || scene.isDirty)
            return "REFUSED: requires saved Maingame_MR in Edit Mode.";
        var music = UnityEngine.Object.FindObjectsByType<SpatialRiftGameMusic>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Single(x => x.gameObject.scene == scene);
        var lab = scene.GetRootGameObjects().Single(x => x.name == "LabRoot");
        if (!music.portal) return "REFUSED: portal binding missing.";
        Undo.RecordObject(music, "Spatial background music");
        music.laboratoryAnchor = lab.transform;
        music.laboratoryLocalPosition = lab.transform.InverseTransformPoint(new Vector3(-5, 2.6f, 4));
        music.portalLocalPosition = new Vector3(0, 1.58f, .15f);
        music.laboratory.volume = .075f;
        music.laboratory.minDistance = 8; music.laboratory.maxDistance = 45; music.laboratory.spread = 100;
        music.finale.volume = .11f;
        music.finale.minDistance = 2.5f; music.finale.maxDistance = 30; music.finale.spread = 70;
        EditorUtility.SetDirty(music); EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = music.gameObject;
        return MusicInspect("");
    }

    public static string MusicInstall(string args)
    {
        var scene = SceneManager.GetActiveScene();
        if (EditorApplication.isPlaying || scene.path != "Assets/_Project/Scenes/Maingame_MR.unity")
            return "REFUSED: install only in Maingame_MR Edit Mode.";
        foreach (var path in new[] { GameMusicLabPath, GameMusicFinalPath })
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (AudioImporter)AssetImporter.GetAtPath(path);
            var settings = importer.defaultSampleSettings;
            // Match the existing menu score: compressed in memory, not ~75 MiB decoded stereo PCM.
            settings.loadType = AudioClipLoadType.CompressedInMemory;
            settings.compressionFormat = AudioCompressionFormat.Vorbis; settings.quality = .7f;
            settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            settings.preloadAudioData = true;
            importer.defaultSampleSettings = settings;
            importer.forceToMono = false; importer.loadInBackground = false;
            importer.SaveAndReimport();
        }
        var existing = UnityEngine.Object.FindObjectsByType<SpatialRiftGameMusic>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(x => x.gameObject.scene == scene).ToArray();
        if (existing.Length > 1) return "REFUSED: multiple game music controllers.";
        var router = UnityEngine.Object.FindObjectsByType<SpatialRiftAudioRouter>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Single(x => x.gameObject.scene == scene);
        if (!router.musicGroup) return "REFUSED: Music mixer group missing.";
        SpatialRiftGameMusic music;
        if (existing.Length == 0)
        {
            var root = new GameObject("GameMusic_System");
            Undo.RegisterCreatedObjectUndo(root, "Install game music");
            music = Undo.AddComponent<SpatialRiftGameMusic>(root);
        }
        else { music = existing[0]; Undo.RecordObject(music, "Configure game music"); }
        music.musicGroup = router.musicGroup;
        music.reality = UnityEngine.Object.FindObjectsByType<RealityShiftController>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Single(x => x.gameObject.scene == scene);
        music.portal = music.reality.portal;
        if (!music.laboratoryAnchor)
        {
            music.laboratoryAnchor = scene.GetRootGameObjects().Single(x => x.name == "LabRoot").transform;
            music.laboratoryLocalPosition = music.laboratoryAnchor.InverseTransformPoint(new Vector3(-5, 2.6f, 4));
        }
        music.laboratory.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(GameMusicLabPath);
        music.finale.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(GameMusicFinalPath);
        EditorUtility.SetDirty(music); EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
        Selection.activeGameObject = music.gameObject;
        return MusicInspect("");
    }

    public static string MusicInspect(string args)
    {
        var music = UnityEngine.Object.FindFirstObjectByType<SpatialRiftGameMusic>();
        if (!music) return "NO MUSIC CONTROLLER";
        return $"playing={EditorApplication.isPlaying} path={Path(music.transform)} state={music.Current}\n"
            + $"lab={music.laboratory.clip?.name} valid={music.laboratory.Valid} length={music.laboratory.clip?.length:F3} "
            + $"gain={music.LaboratoryGain:F3} loop={music.LaboratoryLoop?.Running} cursor={music.LaboratoryLoop?.Cursor:F3} schedules={music.LaboratoryLoop?.ScheduledCount}\n"
            + $"finale={music.finale.clip?.name} valid={music.finale.Valid} length={music.finale.clip?.length:F3} "
            + $"gain={music.FinaleGain:F3} loop={music.FinaleLoop?.Running} cursor={music.FinaleLoop?.Cursor:F3} schedules={music.FinaleLoop?.ScheduledCount}\n"
            + $"mixer={music.musicGroup?.name} cutoff={music.FilterHz:F1} suspended={music.IsSuspended} children={music.transform.childCount}\n"
            + $"flowGameplay={SpatialRiftFlow.GameplayActive} flowCompleted={SpatialRiftFlow.IsGameCompleted}\n"
            + $"labEmitter={music.LaboratoryPosition} volume={music.laboratory.volume:F3} range={music.laboratory.minDistance}/{music.laboratory.maxDistance}\n"
            + $"portalEmitter={music.FinalePosition} volume={music.finale.volume:F3} range={music.finale.minDistance}/{music.finale.maxDistance}\n"
            + string.Join("\n", music.GetComponentsInChildren<AudioSource>().Select(x =>
                $"{x.name}: blend={x.spatialBlend} HRTF={x.spatialize} rolloff={x.rolloffMode} pos={x.transform.position} volume={x.volume:F3} playing={x.isPlaying}"));
    }

    public static string MusicChecks(string args)
    {
        var sb = new StringBuilder(); int pass = 0, fail = 0;
        void Check(bool ok, string message) { if (ok) pass++; else fail++; sb.AppendLine((ok ? "PASS " : "FAIL ") + message); }
        var music = UnityEngine.Object.FindFirstObjectByType<SpatialRiftGameMusic>();
        Check(music != null, "Music controller present");
        if (music)
        {
            Check(music.transform.parent == null, "Outside LabRoot / remains active in MR");
            Check(music.laboratory.Valid && music.finale.Valid, "Clip windows valid");
            Check(music.musicGroup && music.musicGroup.name == "Music", "Existing Music channel");
            Check(music.reality && music.portal == music.reality.portal, "Correct scene bindings");
            Check(music.laboratoryAnchor && music.laboratoryAnchor.name == "LabRoot", "Background anchored to laboratory, not listener");
            Check(Vector3.Distance(music.LaboratoryPosition, new Vector3(-5, 2.6f, 4)) < .01f, "Laboratory source placed above central space");
            Check(music.laboratory.volume <= .08f && music.finale.volume <= .12f, "Quieter background levels");
            Check(music.laboratory.minDistance > 0 && music.laboratory.maxDistance > music.laboratory.minDistance
                && music.finale.minDistance > 0 && music.finale.maxDistance > music.finale.minDistance, "Valid distance attenuation ranges");
            Check(UnityEngine.Object.FindObjectsByType<SpatialRiftGameMusic>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 1, "No duplicate music controller");
            foreach (var path in new[] { GameMusicLabPath, GameMusicFinalPath })
            {
                var importer = (AudioImporter)AssetImporter.GetAtPath(path);
                Check(importer.defaultSampleSettings.loadType == AudioClipLoadType.CompressedInMemory, path + " compressed");
                Check(!importer.forceToMono, path + " stereo");
            }
        }
        foreach (PortalFinaleController.State p in Enum.GetValues(typeof(PortalFinaleController.State)))
        foreach (RealityShiftController.RealityLayer l in Enum.GetValues(typeof(RealityShiftController.RealityLayer)))
        {
            Check(SpatialRiftGameMusic.Resolve(false, false, l, p, PortalReturnController.ReturnState.Waiting)
                == (l == RealityShiftController.RealityLayer.Home ? SpatialRiftGameMusic.MusicState.Completed : SpatialRiftGameMusic.MusicState.Silent), "No score before gameplay " + l + "/" + p);
            Check(SpatialRiftGameMusic.Resolve(true, true, l, p, PortalReturnController.ReturnState.Waiting)
                == SpatialRiftGameMusic.MusicState.Completed, "Completion wins " + l + "/" + p);
        }
        var lab = RealityShiftController.RealityLayer.Laboratory;
        var wait = PortalReturnController.ReturnState.Waiting;
        Check(SpatialRiftGameMusic.Resolve(true, false, lab, PortalFinaleController.State.Ready, wait) == SpatialRiftGameMusic.MusicState.Laboratory, "3/3 alone does not trigger finale score");
        Check(SpatialRiftGameMusic.Resolve(true, false, lab, PortalFinaleController.State.Converging, wait) == SpatialRiftGameMusic.MusicState.Finale, "Activation starts finale");
        Check(SpatialRiftGameMusic.Resolve(true, false, lab, PortalFinaleController.State.Open, PortalReturnController.ReturnState.PreparingPassthrough) == SpatialRiftGameMusic.MusicState.Finale, "Preparation does not stop score");
        Check(SpatialRiftGameMusic.Resolve(true, false, lab, PortalFinaleController.State.Open, PortalReturnController.ReturnState.Crossing) == SpatialRiftGameMusic.MusicState.Returning, "Committed crossing fades");
        Check(SpatialRiftGameMusic.Resolve(true, false, lab, PortalFinaleController.State.Open, wait) == SpatialRiftGameMusic.MusicState.Finale, "Failed crossing can recover");
        Check(PortalFinaleController.OpenSeconds == 6.4f, "Portal timing preserved");
        for (int i = 0; i <= 100; i++)
        {
            double t = 69 + i * .05;
            float a = GameMusicLoop.Envelope(t, 0, 74, 5, false);
            float b = GameMusicLoop.Envelope(t, 69, 129, 5, true);
            Check(Mathf.Abs(a*a + b*b - 1) < .0001f, "Equal-power overlap " + i);
        }
        Check(GameMusicLoop.Envelope(-1, 0, 74, 5, false) == 0, "No sound before schedule");
        Check(GameMusicLoop.Envelope(74, 0, 74, 5, false) == 0, "No sound after scheduled end");
        Check(GameMusicLoop.ResumeOffset(68.9f, 14, 74, 5) == 68.9f, "Pause before overlap preserves cursor");
        Check(GameMusicLoop.ResumeOffset(69, 14, 74, 5) == 14, "Pause at seam maps to incoming voice");
        Check(Mathf.Abs(GameMusicLoop.ResumeOffset(71.25f, 14, 74, 5) - 16.25f) < .001f, "Pause within overlap preserves incoming phrase offset");
        string result = $"PASS={pass} FAIL={fail}\n" + sb;
        File.WriteAllText(System.IO.Path.Combine(SpatialRiftDevBridge.Dir, "music_edit_checks.txt"), result);
        return result;
    }

    public static string MusicPlayChecks(string args) => GameMusicEditorQA.Begin();
}

/// <summary>Isolated state-driving audio checks, NOT a claim of completing the three puzzles in a headset.</summary>
static class GameMusicEditorQA
{
    static SpatialRiftGameMusic music;
    static GameMusicLoop loop;
    static GameObject fixture;
    static StringBuilder log;
    static double start;
    static int step, passed, failed, count;
    static float savedScale, savedVolume, savedCursor;
    static float firstLabGain;
    static void Check(bool ok, string s) { if (ok) passed++; else failed++; log.AppendLine((ok ? "PASS " : "FAIL ") + s); }
    static void Override(SpatialRiftGameMusic.MusicState state) { music.EditorStateOverride = state; }
    public static string Begin()
    {
        if (!EditorApplication.isPlaying || music) return "REFUSED: requires Play Mode and no active music QA.";
        music = UnityEngine.Object.FindFirstObjectByType<SpatialRiftGameMusic>();
        if (!music) return "NO CONTROLLER";
        log = new StringBuilder("Synthetic state/actual audio-source QA; original game state not modified.\n");
        passed = failed = step = 0; savedScale = Time.timeScale;
        savedVolume = SpatialRiftAudioSettings.Music;
        firstLabGain = music.LaboratoryGain;
        fixture = new GameObject("Music_QA_fixture (temporary)");
        loop = new GameMusicLoop(fixture.transform, "Short window", new GameMusicLoop.Settings
            { clip = music.laboratory.clip, introStart = 0, loopStart = 2, loopEnd = 8, overlap = 1, volume = 0 }, music.musicGroup);
        loop.Play();
        start = EditorApplication.timeSinceStartup;
        EditorApplication.update += Tick;
        return "Started ~35-second audio checks. Report: music_play_checks.txt";
    }
    static void Tick()
    {
        try
        {
            if (!EditorApplication.isPlaying || !music) { Finish("Interrupted"); return; }
            loop.Tick(0, 22000);
            double t = EditorApplication.timeSinceStartup - start;
            if (step == 0 && t > 1)
            {
                Check(music.Current == SpatialRiftGameMusic.MusicState.Laboratory && firstLabGain > .9f, "Real direct-scene gameplay starts laboratory score");
                Check(music.LaboratoryLoop.PlayingVoices > 0, "Actual lab audio source playing");
                Check(music.GetComponentsInChildren<AudioSource>().Length == 4, "Exactly four owned voices");
                var sources = music.GetComponentsInChildren<AudioSource>();
                Check(sources.All(x => x.outputAudioMixerGroup == music.musicGroup && x.spatialBlend == 1), "Full 3D music on existing Music channel");
                Check(sources.All(x => x.spatialize && x.GetComponent<MetaXRAudioSource>() && !x.GetComponent<MetaXRAudioSource>().EnableAcoustics), "Meta XR HRTF without extra room reverb");
                Check(sources.All(x => x.dopplerLevel == 0 && x.rolloffMode == AudioRolloffMode.Linear && x.maxDistance > x.minDistance), "Distance fade without Doppler pitch shifts");
                Check(sources.Where(x => x.name.StartsWith("Laboratory")).All(x => Vector3.Distance(x.transform.position, music.LaboratoryPosition) < .001f), "Both laboratory voices share world anchor");
                Check(sources.Where(x => x.name.StartsWith("Finale")).All(x => Vector3.Distance(x.transform.position, music.FinalePosition) < .001f), "Both finale voices share portal center");
                Check(sources.All(x => x.volume <= .12f), "Quiet source levels before distance attenuation");
                savedCursor = music.LaboratoryLoop.Cursor;
                Override(SpatialRiftGameMusic.MusicState.Reality); step++;
            }
            else if (step == 1 && t > 4)
            {
                Check(Mathf.Abs(music.LaboratoryGain - music.realityLevel) < .02f, "Reality volume attenuated");
                Check(Mathf.Abs(music.FilterHz - music.realityLowPassHz) < 2, "Reality low-pass applied");
                Check(music.LaboratoryLoop.Cursor > savedCursor, "Reality continues same recording position");
                Override(SpatialRiftGameMusic.MusicState.Laboratory); step++;
            }
            else if (step == 2 && t > 7)
            {
                Check(music.LaboratoryGain > .99f && music.FilterHz > 21990, "Laboratory restores volume and brightness");
                Override(SpatialRiftGameMusic.MusicState.Finale); step++;
            }
            else if (step == 3 && t > 10)
            {
                Check(music.FinaleGain > .99f && music.FinaleLoop.PlayingVoices > 0, "Finale crossfade completed / actual audio playing");
                Check(music.LaboratoryGain == 0 && !music.LaboratoryLoop.Running, "Lab stopped after finale crossfade");
                Check(loop.ScheduledCount >= 2 && loop.PlayingVoices > 0, "Short-window loop has crossed first seam");
                Override(SpatialRiftGameMusic.MusicState.Returning); step++;
            }
            else if (step == 4 && t > 12)
            {
                Check(music.FinaleGain == 0 && music.FinaleLoop.Running, "Crossing fades but retains position for rollback");
                savedCursor = music.FinaleLoop.Cursor;
                Override(SpatialRiftGameMusic.MusicState.Finale); step++;
            }
            else if (step == 5 && t > 15)
            {
                Check(music.FinaleGain > .99f && music.FinaleLoop.Cursor > savedCursor, "Failed crossing recovers without track restart");
                Check(loop.ScheduledCount >= 3, "Short loop has repeated twice");
                count = music.FinaleLoop.ScheduledCount;
                Time.timeScale = 0; step++;
            }
            else if (step == 6 && t > 16)
            {
                Check(music.IsSuspended && music.FinaleLoop.PlayingVoices == 0, "Game pause suspends voices");
                savedCursor = music.FinaleLoop.Cursor; step++;
            }
            else if (step == 7 && t > 17)
            {
                Check(Mathf.Abs(savedCursor - music.FinaleLoop.Cursor) < .01f, "Paused cursor stable");
                Time.timeScale = savedScale; step++;
            }
            else if (step == 8 && t > 19)
            {
                Check(!music.IsSuspended && music.FinaleLoop.PlayingVoices > 0, "Resume reschedules playback");
                Check(music.FinaleLoop.ScheduledCount == count + 1 && music.FinaleLoop.Cursor > savedCursor, "Resume continues position");
                SpatialRiftAudioSettings.SetMusic(music.musicGroup.audioMixer, 0, false); step++;
            }
            else if (step == 9 && t > 20)
            {
                music.musicGroup.audioMixer.GetFloat("MusicVolume", out float db);
                Check(db <= -79, "Music slider mutes new sources via existing mixer");
                SpatialRiftAudioSettings.SetMusic(music.musicGroup.audioMixer, savedVolume, false);
                Override(SpatialRiftGameMusic.MusicState.Completed); step++;
            }
            else if (step == 10 && t > 23)
            {
                Check(!music.LaboratoryLoop.Running && !music.FinaleLoop.Running && music.FinaleLoop.PlayingVoices == 0, "Completion stops all owned audio");
                Override(SpatialRiftGameMusic.MusicState.Silent); step++;
            }
            else if (step == 11 && t > 24)
            {
                Check(!music.LaboratoryLoop.Running && !music.FinaleLoop.Running, "Intro wait is silent");
                music.EditorStateOverride = null; step++;
            }
            else if (step == 12 && t > 27)
            {
                Check(music.Current == SpatialRiftGameMusic.MusicState.Laboratory && music.LaboratoryGain > .99f, "Return to real game state");
                music.enabled = false; step++;
            }
            else if (step == 13 && t > 28)
            {
                Check(music.GetComponentsInChildren<AudioSource>().Length == 0, "Disable removes owned audio / pending schedules");
                music.enabled = true; step++;
            }
            else if (step == 14 && t > 31)
            {
                Check(music.GetComponentsInChildren<AudioSource>().Length == 4 && music.LaboratoryGain > .99f, "Re-enable has no duplicate voices");
                Check(loop.ScheduledCount >= 5, "Multiple DSP loops without starvation");
                Finish("Completed");
            }
            if (t > 45 && music) Finish("TIMEOUT");
        }
        catch (Exception e) { Check(false, e.ToString()); Finish("EXCEPTION"); }
    }
    static void Finish(string reason)
    {
        EditorApplication.update -= Tick;
        Time.timeScale = savedScale;
        if (music)
        {
            music.EditorStateOverride = null; music.enabled = true;
            SpatialRiftAudioSettings.SetMusic(music.musicGroup.audioMixer, savedVolume, false);
        }
        loop?.Dispose(); loop = null;
        if (fixture) UnityEngine.Object.Destroy(fixture);
        File.WriteAllText(System.IO.Path.Combine(SpatialRiftDevBridge.Dir, "music_play_checks.txt"),
            $"{reason} PASS={passed} FAIL={failed}\n" + log);
        music = null;
    }
}
#endif
