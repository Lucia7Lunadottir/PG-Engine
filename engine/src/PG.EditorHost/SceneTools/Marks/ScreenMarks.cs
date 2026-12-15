using System.Numerics;
using PG.Pages;

namespace PG.EditorHost.SceneTools.Marks;

/// <summary>Рамка выбора: тянут мышью мимо объектов — что внутри, то и выбрано.</summary>
public sealed class BandMark : ISceneMark
{
    public void Paint(MarkScene scene, List<UiDraw> into)
    {
        if (scene.State.Band is not [var b]) return;
        float k = scene.Scale;
        var box = new UiBox(Math.Min(b.X, b.Z) * k, Math.Min(b.Y, b.W) * k, Math.Abs(b.Z - b.X) * k, Math.Abs(b.W - b.Y) * k);
        var accent = scene.State.Accent;
        into.Add(new UiDraw(box, scene.All, accent with { W = 40 / 255f }) { Border = 1.5f * k, BorderColor = accent });
    }
}

/// <summary>Имя последнего выделенного у него на экране и сколько выделено ещё.</summary>
public sealed class NameMark : ISceneMark
{
    public void Paint(MarkScene scene, List<UiDraw> into)
    {
        var state = scene.State;
        if (!state.Names || state.Chosen.Count == 0) return;
        string last = state.Chosen[^1];
        if (scene.View.Find(last) is not { } entity || !scene.View.Records.All.TryGetValue(last, out var record)) return;
        var place = entity.Transform.WorldMatrix.TranslationVector;
        if (scene.Lens.Point(new Vector3(place.X, place.Y, place.Z)) is not { } at) return;
        string more = state.Chosen.Count > 1 ? $"  (+{state.Chosen.Count - 1})" : "";
        into.Add(scene.Words(record.Name + more, at + new Vector2(14, -14) * scene.Scale, 13 * scene.Scale, state.Accent));
    }
}

/// <summary>Подсказка внизу слева: что делает инструмент и как двигать камеру. Строки — от редактора (переведённые).</summary>
public sealed class HintMark : ISceneMark
{
    /// <summary>Разбить строку по словам так, чтобы каждая часть была не шире room (как перенос слов у Qt).</summary>
    public static IEnumerable<string> Wrap(string text, float room, Func<string, float> width)
    {
        string now = "";
        foreach (string word in text.Split(' '))
        {
            string longer = now.Length == 0 ? word : now + " " + word;
            if (now.Length > 0 && width(longer) > room)
            {
                yield return now;
                now = word;
            }
            else now = longer;
        }
        yield return now;
    }

    public void Paint(MarkScene scene, List<UiDraw> into)
    {
        var state = scene.State;
        if (state.Hint.Length == 0) return;
        float k = scene.Scale;
        float size = 13 * k;
        float line = size * 1.35f;
        float room = scene.Screen.X - 48 * k;
        float Width(string text) => text.Sum(c => scene.Measure.Advance(c, size, false, ""));
        List<string> lines = [.. state.Hint.Split('\n').SelectMany(l => Wrap(l, room, Width))];
        float wide = lines.Max(Width);
        float tall = line * lines.Count;
        float left = 24 * k;
        float bottom = scene.Screen.Y - 22 * k;
        var plate = new UiBox(left - 12 * k, bottom - tall - 8 * k, wide + 24 * k, tall + 16 * k);
        into.Add(new UiDraw(plate, scene.All, state.Back with { W = 190 / 255f }) { Radius = 10 * k });
        for (int n = 0; n < lines.Count; n++)
            into.Add(scene.Words(lines[n], new Vector2(left, bottom - tall + line * (n + 1) - (line - size)), size, state.Text));
    }
}

/// <summary>Разбить строку по словам так, чтобы каждая часть была не шире room.</summary>
/// <summary>Оси в углу «Сцены»: щёлкнули по оси — смотрим вдоль неё (щелчок ловит редактор, scene/view_cube.py: числа те же).</summary>
public sealed class ViewCubeMark : ISceneMark
{
    private const float Arm = 34, Margin = 58, Ball = 10;

    private static readonly (string Name, Vector3 Way, string Color)[] Axes =
    [
        ("x", Vector3.UnitX, "#f0616d"), ("y", Vector3.UnitY, "#7bd88f"), ("z", Vector3.UnitZ, "#5ca8ff"),
        ("-x", -Vector3.UnitX, "#f0616d"), ("-y", -Vector3.UnitY, "#7bd88f"), ("-z", -Vector3.UnitZ, "#5ca8ff"),
    ];

    public void Paint(MarkScene scene, List<UiDraw> into)
    {
        if (!scene.State.Axes) return;
        float k = scene.Scale;
        var center = new Vector2(scene.Screen.X - Margin * k, Margin * k);
        float ring = (Arm + 16) * k;
        into.Add(new UiDraw(new UiBox(center.X - ring, center.Y - ring, ring * 2, ring * 2), scene.All, scene.State.Back with { W = 110 / 255f }) { Radius = ring });
        var balls = Axes.Select(a =>
        {
            var v = scene.Lens.Turned(a.Way);
            return (Depth: v.Z, a.Name, At: center + new Vector2(v.X, -v.Y) * Arm * k, a.Color);
        }).OrderBy(b => b.Depth);
        foreach (var (depth, name, at, hex) in balls)
        {
            var color = Colors.Hex(hex) with { W = .55f + .45f * (depth + 1) / 2 };
            bool main = name.Length == 1;
            float r = (main ? Ball : Ball - 3) * k;
            if (main) into.Add(SceneTools.HandleDrawing.Line(center, at, 3 * k, color, scene.All));
            var dot = new UiBox(at.X - r, at.Y - r, r * 2, r * 2);
            into.Add(main
                ? new UiDraw(dot, scene.All, color) { Radius = r }
                : new UiDraw(dot, scene.All, Vector4.Zero) { Radius = r, Border = 2 * k, BorderColor = color });
            if (!main) continue;
            float size = 12 * k;
            string letter = name.ToUpperInvariant();
            float wide = scene.Measure.Advance(letter[0], size, true, "");
            into.Add(scene.Words(letter, new Vector2(at.X - wide / 2, at.Y + size * .36f), size, Colors.Hex("#101010"), true));
        }
    }
}
