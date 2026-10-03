#if UNITY_EDITOR

using System.Linq;
using UnityEditor;
using UnityEngine;

public static class AnimationEventCleaner
{
    [MenuItem("Tools/Remove Empty Events From Selected Clip")]
    private static void RemoveEmptyEvents()
    {
        AnimationClip clip = Selection.activeObject as AnimationClip;

        if (clip == null)
        {
            Debug.LogError("Сначала выбери Animation Clip в окне Project.");
            return;
        }

        AnimationEvent[] events =
            AnimationUtility.GetAnimationEvents(clip);

        AnimationEvent[] validEvents = events
            .Where(animationEvent =>
                !string.IsNullOrWhiteSpace(animationEvent.functionName))
            .ToArray();

        int removedCount = events.Length - validEvents.Length;

        AnimationUtility.SetAnimationEvents(clip, validEvents);
        EditorUtility.SetDirty(clip);
        AssetDatabase.SaveAssets();

        Debug.Log(
            $"Из {clip.name} удалено пустых Animation Event: " +
            removedCount
        );
    }
}

#endif