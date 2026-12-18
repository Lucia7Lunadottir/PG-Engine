using System.Numerics;
using System.Text.Json;
using PG.Core;
using PG.Pages;
using PG.Rendering.Interface;

namespace PG.EditorHost;

/// <summary>
/// Для дизайнера страниц: раскладывает HTML тем же кодом, что и игра, и говорит, где какой элемент и что рисовать. Без графики.
/// Туда: {"n", "html", "file", "project", "width", "height"}. Обратно: {"n", "elements": […], "draws": […]}.
/// </summary>
public static class PageServer
{
    private sealed class Ruler(Func<string, string?> find) : IUiMeasure
    {
        public UiFont Font { get; } = new(null!);
        private readonly Dictionary<string, Vector2> sizes = [];

        public float Advance(char letter, float size, bool bold, string font) => Font.Advance(letter, size, bold, font);

        public Vector2 Picture(string name)
        {
            if (sizes.TryGetValue(name, out var known)) return known;
            var size = Vector2.Zero;
            if (find(name) is { } path)
            {
                using var file = File.OpenRead(path);
                if (StbImageSharp.ImageInfo.FromStream(file) is { } info) size = new(info.Width, info.Height);
            }
            return sizes[name] = size;
        }
    }

    /// <summary>Окна расширений редактора: те же шрифты и тот же список рисования, что у дизайнера страниц.</summary>
    public sealed class ExtensionPainter : PG.Editor.IExtensionPainter
    {
        private readonly Func<string, string?> find;

        public ExtensionPainter(string project)
        {
            find = name => Path.Combine(project, name) is var path && File.Exists(path) ? path : null;
            var ruler = new Ruler(find);
            ruler.Font.Files = new UiFonts(() => project).Read;
            Measure = ruler;
        }

        public IUiMeasure Measure { get; }

        public object Show(UiDraw draw) => PageServer.Show(draw, find);
    }

    public static void Run(TextReader input, TextWriter output)
    {
        while (input.ReadLine() is { } line)
        {
            object answer;
            try
            {
                using var json = JsonDocument.Parse(line);
                answer = Answer(json.RootElement.Clone());
            }
            catch (Exception e) when (e is JsonException or IOException or InvalidOperationException or ArgumentException)
            {
                answer = new { error = e.Message };
            }
            output.WriteLine(JsonSerializer.Serialize(answer));
            output.Flush();
        }
    }

    private static object Answer(JsonElement request)
    {
        var r = new ComponentReader(request);
        if (r.Text("canvas", "").Length == 0) return Lay(r);
        var project = r.Text("project", "");
        string? Find(string name) => Path.Combine(project, name) is var path && File.Exists(path) ? path : null;
        var ruler = new Ruler(Find);
        ruler.Font.Files = new UiFonts(() => project).Read;
        return CanvasServer.Lay(request, ruler, Find);
    }

    private static object Lay(ComponentReader r)
    {
        string project = r.Text("project", ""), folder = Path.GetDirectoryName(r.Text("file", "")) ?? "";
        string? Find(string name) => new[] { Path.Combine(project, folder, name), Path.Combine(project, name) }.FirstOrDefault(File.Exists);
        var page = HtmlReader.Read(r.Text("html", ""), name => Find(name) is { } css ? File.ReadAllText(css) : null);
        var ruler = new Ruler(Find);
        var fonts = new UiFonts(() => project);
        foreach (var (family, file) in page.Fonts) fonts.Add(family, Path.Combine(folder, file));
        ruler.Font.Files = fonts.Read;
        var document = new UiDocument(page, ruler);
        var draws = document.Draw(new Vector2(r.Float("width", 1280), r.Float("height", 800)));
        var all = page.Root.Everyone().ToList();
        return new { n = r.Float("n", 0), elements = all.Select(e => About(e, all)), draws = draws.Select(d => Show(d, Find)) };
    }

    private static object About(UiElement e, List<UiElement> all) => new
    {
        parent = e.Parent is null ? -1 : all.IndexOf(e.Parent), tag = e.Tag, id = e.Id, text = e.Text, hidden = e.Style.Hidden, absolute = e.Style.Absolute, row = e.Style.Row, flex = e.Style.Flex,
        box = new[] { e.Box.X, e.Box.Y, e.Box.Width, e.Box.Height }, source = new[] { e.Source.Start, e.Source.Open, e.Source.Close, e.Source.End },
        classes = e.Classes, attributes = e.Attributes, own = e.Own, css = e.Values.Where(v => !v.Key.StartsWith("--", StringComparison.Ordinal)).ToDictionary(v => v.Key, v => v.Value),
    };

    private static float[] Color(Vector4 c) => [c.X, c.Y, c.Z, c.W];

    internal static float[] Box(UiBox b) => [b.X, b.Y, b.Width, b.Height];

    internal static object Show(UiDraw d, Func<string, string?> find) => new
    {
        box = Box(d.Box), clip = Box(d.Clip), color = Color(d.Color), radius = d.Radius, border = d.Border, edge = Color(d.BorderColor), soft = d.Soft, opacity = d.Opacity,
        image = d.Image.Length > 0 ? find(d.Image) ?? "" : "", text = d.Text, size = d.FontSize, bold = d.Bold, slice = d.Slice, slice_scale = d.SliceScale > 0 ? d.SliceScale : 1, part = Color(d.Part), turn = d.Turn is { } t ? new[] { t.M11, t.M12, t.M21, t.M22, t.M31, t.M32 } : null, italic = d.Italic, font = d.Font, spacing = d.Spacing,
        gradient = d.Gradient is { } g ? new { radial = g.Radial, stops = g.Stops.Select(s => new { at = s.At, color = Color(s.Color) }), angle = g.Angle, center = new[] { g.Center.X, g.Center.Y } } : null,
    };
}
