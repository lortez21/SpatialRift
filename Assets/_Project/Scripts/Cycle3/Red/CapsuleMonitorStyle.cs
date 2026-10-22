using TMPro;
using UnityEngine;

/// <summary>Authored monitor typography and palette. Presenters may refresh only when Revision changes.</summary>
[CreateAssetMenu(fileName = "MonitorStyle", menuName = "Spatial Rift/Cycle 3/Monitor Style")]
public sealed class CapsuleMonitorStyle : ScriptableObject
{
    public const string ResourcePath = "Cycle3/MonitorStyle";

    [Header("Typography")]
    [Tooltip("Optional override. When empty, the monitor keeps its configured font.")]
    public TMP_FontAsset font;
    [Range(.75f, 1.5f)] public float titleScale = 1f;
    [Range(.75f, 1.5f)] public float labelScale = 1f;
    [Range(.75f, 1.5f)] public float detailScale = 1f;
    [Range(.75f, 1.5f)] public float numberScale = 1f;

    [Header("Surfaces")]
    [ColorUsage(false)] public Color background = new Color(.018f, .025f, .032f);
    [ColorUsage(false)] public Color panel = new Color(.032f, .044f, .055f);
    [ColorUsage(false)] public Color raised = new Color(.053f, .068f, .081f);
    [ColorUsage(false)] public Color line = new Color(.15f, .21f, .25f);

    [Header("Information")]
    [ColorUsage(false)] public Color muted = new Color(.53f, .63f, .69f);
    [ColorUsage(false)] public Color text = new Color(.89f, .94f, .97f);
    [ColorUsage(false)] public Color accent = new Color(.78f, .025f, .065f);
    [ColorUsage(false)] public Color alert = new Color(.98f, .36f, .40f);
    [ColorUsage(false)] public Color success = new Color(.28f, .83f, .65f);

    [SerializeField, HideInInspector] int revision = 1;
    public int Revision => revision;

    void OnValidate()
    {
        titleScale = ValidScale(titleScale);
        labelScale = ValidScale(labelScale);
        detailScale = ValidScale(detailScale);
        numberScale = ValidScale(numberScale);
        revision = revision == int.MaxValue ? 1 : revision + 1;
    }

    static float ValidScale(float value) => float.IsNaN(value) || float.IsInfinity(value)
        ? 1f : Mathf.Clamp(value, .75f, 1.5f);
}
