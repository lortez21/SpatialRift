using UnityEngine;
using TMPro;

/// <summary>Compact world-space terminal next to the generator (TMP 3D text + LineRenderer glyphs).</summary>
[DisallowMultipleComponent]
public sealed class GeneratorTerminal : MonoBehaviour
{
    public TextMeshPro title;
    public TextMeshPro body;
    public TextMeshPro status;
    public Renderer screenFrame;
    public Transform glyphRow;
    public Material energyMaterial;
    [ColorUsage(false, true)] public Color color = new Color(.62f, .24f, 1f);
    public Color warningColor = new Color(1f, .55f, .35f);

    public string BodyText => body ? body.text : "";
    public string StatusText => status ? status.text : "";
    public int MessageCount { get; private set; }
    public bool SequenceVisible { get; private set; }

    LineRenderer[][] glyphs;
    LineRenderer[] arrows;
    MaterialPropertyBlock block;
    float flash, statusUntil;
    string baseStatus = "";
    int[] shown;
    int lit;

    void Awake() { block = new MaterialPropertyBlock(); }

    public void Show(string heading, string text, bool warning = false)
    {
        if (title && title.text != heading) title.text = heading;
        if (body && body.text != text) { body.text = text; MessageCount++; flash = .5f; }
        if (body) body.color = warning ? warningColor : new Color(.86f, .8f, .97f);
    }

    public void SetStatus(string text) { baseStatus = text ?? ""; if (Time.time >= statusUntil && status && status.text != baseStatus) status.text = baseStatus; }
    public void FlashStatus(string text, float seconds = 2.2f) { if (!status) return; status.text = text; statusUntil = Time.time + seconds; flash = .5f; MessageCount++; }

    /// <summary>Shows the stored reflector order as glyphs: g0 → g1 → g2.</summary>
    public void ShowSequence(int[] sequence)
    {
        if (glyphs == null) BuildGlyphs(sequence);
        SequenceVisible = sequence != null;
        if (glyphRow) glyphRow.gameObject.SetActive(SequenceVisible);
    }
    public void SetSequenceProgress(int litCount) => lit = litCount;

    void BuildGlyphs(int[] sequence)
    {
        if (!glyphRow || sequence == null) return;
        shown = (int[])sequence.Clone();
        glyphs = new LineRenderer[shown.Length][]; arrows = new LineRenderer[shown.Length - 1];
        for (int i = 0; i < shown.Length; i++)
        {
            var slot = PhaseVisuals.Child("Order " + (i + 1), glyphRow).transform; slot.localPosition = new Vector3((i - 1) * .12f, 0, 0);
            glyphs[i] = PhaseGlyphs.Build(shown[i], slot, energyMaterial, .03f, .0035f);
            if (i < shown.Length - 1)
            {
                arrows[i] = PhaseVisuals.Line("Arrow " + (i + 1), glyphRow, energyMaterial, .0025f,
                    new Vector3((i - 1) * .12f + .045f, 0, 0), new Vector3((i - 1) * .12f + .075f, 0, 0), new Vector3((i - 1) * .12f + .065f, .008f, 0), new Vector3((i - 1) * .12f + .075f, 0, 0), new Vector3((i - 1) * .12f + .065f, -.008f, 0));
            }
        }
    }

    public void Tick(float dt)
    {
        flash = Mathf.Max(0, flash - dt);
        if (status && Time.time >= statusUntil && status.text != baseStatus) status.text = baseStatus;
        if (screenFrame) PhaseGlyphs.Tint(screenFrame, block, color * (.25f + flash * 1.5f));
        if (glyphs == null || !SequenceVisible) return;
        for (int i = 0; i < glyphs.Length; i++)
            foreach (var g in glyphs[i]) PhaseGlyphs.Tint(g, block, color * (i < lit ? 1.5f : .55f));
        foreach (var a in arrows) PhaseGlyphs.Tint(a, block, color * .35f);
    }

    public void ResetState() { flash = 0; statusUntil = 0; lit = 0; SequenceVisible = false; if (glyphRow) glyphRow.gameObject.SetActive(false); }
}
