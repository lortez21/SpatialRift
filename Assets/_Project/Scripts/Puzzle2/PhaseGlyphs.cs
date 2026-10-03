using UnityEngine;

/// <summary>Three readable phase symbols as unit polylines (−1…1). Drawn with LineRenderers only.</summary>
public static class PhaseGlyphs
{
    public const int Count = 3;
    public static readonly string[] Names = { "Треугольник", "Ромб", "Разряд" };
    static readonly Vector2[][][] Shapes =
    {
        // 0: triangle with a central stem
        new[]
        {
            new[] { new Vector2(0, .95f), new Vector2(.85f, -.6f), new Vector2(-.85f, -.6f), new Vector2(0, .95f) },
            new[] { new Vector2(0, .35f), new Vector2(0, -.6f) }
        },
        // 1: diamond with a cross-bar
        new[]
        {
            new[] { new Vector2(0, 1f), new Vector2(.75f, 0), new Vector2(0, -1f), new Vector2(-.75f, 0), new Vector2(0, 1f) },
            new[] { new Vector2(-.42f, 0), new Vector2(.42f, 0) }
        },
        // 2: discharge / bolt
        new[]
        {
            new[] { new Vector2(-.7f, .85f), new Vector2(.3f, .85f), new Vector2(-.25f, .05f), new Vector2(.7f, .05f), new Vector2(-.3f, -.95f) }
        }
    };
    public static int StrokeCount(int glyph) => Shapes[glyph].Length;

    /// <summary>Builds the glyph's strokes under parent (local XY plane, facing −Z/+Z both readable).</summary>
    public static LineRenderer[] Build(int glyph, Transform parent, Material material, float size, float width)
    {
        var shape = Shapes[glyph];
        var lines = new LineRenderer[shape.Length];
        for (int s = 0; s < shape.Length; s++)
        {
            var points = new Vector3[shape[s].Length];
            for (int i = 0; i < points.Length; i++) points[i] = new Vector3(shape[s][i].x * size, shape[s][i].y * size, 0);
            lines[s] = PhaseVisuals.Line("Glyph " + Names[glyph] + " stroke " + (s + 1), parent, material, width, points);
            lines[s].numCornerVertices = 2;
        }
        return lines;
    }

    /// <summary>Emissive tint for PhaseEnergy/PortalEnergy-style materials (opaque, emission driven).</summary>
    public static void Tint(Renderer r, MaterialPropertyBlock block, Color emission)
    {
        if (!r) return;
        block.Clear(); block.SetColor("_BaseColor", Color.black); block.SetColor("_EmissionColor", emission); r.SetPropertyBlock(block);
    }
}
