using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Capsule-only checkpoints for the current app/Play session. Scene reloads retain these values;
/// opening the main menu or starting a new app/Play session clears them. No disk/PlayerPrefs save.
/// Existing blue/purple progress deliberately remains owned by its existing controllers.
/// </summary>
public static class CapsuleSession
{
    static readonly Dictionary<string, CapsuleCheckpoint> checkpoints = new Dictionary<string, CapsuleCheckpoint>();
    public static event Action Reset;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Initialize()
    {
        checkpoints.Clear();
        Reset = null;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == SpatialRiftFlow.MenuScene) Clear();
    }

    public static bool TryRead(string key, out CapsuleCheckpoint checkpoint)
    {
        checkpoint = default;
        return !string.IsNullOrWhiteSpace(key) && checkpoints.TryGetValue(key, out checkpoint);
    }

    public static bool TryWrite(string key, CapsuleCheckpoint checkpoint)
    {
        if (string.IsNullOrWhiteSpace(key) || !checkpoint.IsValid) return false;
        checkpoints[key] = checkpoint;
        return true;
    }

    /// <summary>A deliberate new-run boundary, not a scene/view disable callback.</summary>
    public static void Clear()
    {
        checkpoints.Clear();
        Reset?.Invoke();
    }

#if UNITY_EDITOR
    /// <summary>Removes an isolated test slot without resetting the real run.</summary>
    public static void EditorRemove(string key) => checkpoints.Remove(key);
#endif
}
