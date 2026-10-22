using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;

/// <summary>One data/flow host, no camera or XR rig. Opens the editable result scene additively over the same passthrough.</summary>
public sealed class RunResultsHost : MonoBehaviour
{
    static RunResultsHost instance;
    bool loading, appPaused, focusLost;
    QuestTrackingBootstrap tracking;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetInstance() { instance = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        if (instance) return;
        var go = new GameObject("RunResults_Flow (runtime)");
        instance = go.AddComponent<RunResultsHost>(); DontDestroyOnLoad(go);
    }

    void OnEnable()
    {
        SpatialRiftFlow.GameCompleted += OnCompleted;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }
    void OnDisable()
    {
        SpatialRiftFlow.GameCompleted -= OnCompleted;
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }
    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        tracking = FindFirstObjectByType<QuestTrackingBootstrap>();
        if (mode == LoadSceneMode.Single) loading = false;
    }
    void Update()
    {
        bool paused = appPaused || focusLost || Time.timeScale <= 0 || (tracking && !tracking.CanInteract);
#if UNITY_ANDROID && !UNITY_EDITOR
        var head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
        if (head.isValid && head.TryGetFeatureValue(CommonUsages.userPresence, out bool present) && !present) paused = true;
#endif
        RunResults.Clock.SetPaused(paused, Time.unscaledTimeAsDouble);
    }
    void OnApplicationPause(bool value) { appPaused = value; Update(); }
    void OnApplicationFocus(bool focused)
    {
#if !UNITY_EDITOR
        focusLost = !focused; Update();
#endif
    }
    void OnCompleted()
    {
        if (!loading && !SceneManager.GetSceneByName(RunResults.ResultsScene).isLoaded) StartCoroutine(OpenResults());
    }
    IEnumerator OpenResults()
    {
        loading = true;
        if (!Application.CanStreamedLevelBeLoaded(RunResults.ResultsScene))
        {
            Debug.LogError("[RunResults] FinalResults_MR must be enabled in Build Settings."); loading = false; yield break;
        }
        var operation = SceneManager.LoadSceneAsync(RunResults.ResultsScene, LoadSceneMode.Additive);
        if (operation != null) yield return operation;
        loading = false;
    }
}
