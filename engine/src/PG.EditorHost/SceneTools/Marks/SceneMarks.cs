using System.Globalization;
using System.Numerics;
using System.Text.Json;
using PG.Core;
using PG.Pages;
using PG.Rendering;

namespace PG.EditorHost.SceneTools.Marks;

/// <summary>
/// Что показать поверх «Сцены», кроме ручек: это говорит редактор (scene_marks), потому что выбор, галочки «Гизмо» и цвета
/// темы — у него. Band — рамка выбора (точки окна), Hint — подсказка внизу слева (пусто — не показывать).
/// </summary>
public sealed record MarkState(
    IReadOnlyList<string> Chosen, Vector4[]? Band, bool Names, bool Axes, bool Lights, bool Cameras, string Hint,
    Vector4 Accent, Vector4 Back, Vector4 Text)
{
    public static readonly MarkState None = new([], null, false, false, false, false, "", Vector4.One, Vector4.Zero, Vector4.One);

    public static MarkState Read(ComponentReader r)
    {
        var band = r.Json("band");
        Vector4[]? box = band.ValueKind == JsonValueKind.Array && band.GetArrayLength() == 4
            ? [new Vector4(band[0].GetSingle(), band[1].GetSingle(), band[2].GetSingle(), band[3].GetSingle())] : null;
        var chosen = r.Json("chosen");
        List<string> ids = chosen.ValueKind == JsonValueKind.Array ? [.. chosen.EnumerateArray().Select(i => i.GetString() ?? "")] : [];
        return new MarkState(ids, box, r.Bool("names", false), r.Bool("axes", false), r.Bool("lights", false), r.Bool("cameras", false),
            r.Text("hint", ""), Colors.Hex(r.Text("accent", "#8b5cd6")), Colors.Hex(r.Text("back", "#181825")), Colors.Hex(r.Text("text", "#cdd6f4")));
    }
}

/// <summary>Всё, что нужно пометке, чтобы нарисовать себя: камера, сцена, что сказал редактор, размер и масштаб картинки.</summary>
public sealed record MarkScene(SceneLens Lens, SceneView View, MarkState State, Vector2 Screen, float Scale, IUiMeasure Measure)
{
    /// <summary>Вся картинка: за её край пометки не рисуются.</summary>
    public UiBox All => new(0, 0, Screen.X, Screen.Y);

    /// <summary>Отрезок мира на экране толщиной thick точек окна.</summary>
    public void Line(List<UiDraw> into, Vector3 a, Vector3 b, float thick, Vector4 color)
    {
        if (Lens.Segment(a, b) is { } line) into.Add(SceneTools.HandleDrawing.Line(line.A, line.B, thick * Scale, color, All));
    }

    /// <summary>Ломаная мира.</summary>
    public void Path(List<UiDraw> into, IReadOnlyList<Vector3> points, float thick, Vector4 color)
    {
        for (int i = 0; i + 1 < points.Count; i++) Line(into, points[i], points[i + 1], thick, color);
    }

    /// <summary>Строка текста: at — левый край и линия букв (как drawText у Qt), в точках картинки.</summary>
    public UiDraw Words(string text, Vector2 at, float size, Vector4 color, bool bold = false)
    {
        float wide = text.Sum(c => Measure.Advance(c, size, bold, ""));
        return new UiDraw(new UiBox(at.X, at.Y - size * .82f, wide, size), All, color) { Text = text, FontSize = size, Bold = bold };
    }
}

/// <summary>Пометка поверх «Сцены»: рамка выбора, кубик осей, значки света… Новая — класс и строка в <see cref="SceneToolHost"/>.</summary>
public interface ISceneMark
{
    void Paint(MarkScene scene, List<UiDraw> into);
}

/// <summary>Цвет из «#rrggbb» или «#rrggbbaa».</summary>
public static class Colors
{
    public static Vector4 Hex(string text)
    {
        text = text.TrimStart('#');
        if (text.Length is not (6 or 8) || !uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v)) return Vector4.One;
        if (text.Length == 6) v = (v << 8) | 255;
        return new Vector4((v >> 24 & 255) / 255f, (v >> 16 & 255) / 255f, (v >> 8 & 255) / 255f, (v & 255) / 255f);
    }
}
