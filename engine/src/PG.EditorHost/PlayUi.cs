using System.Numerics;
using System.Text.Json;
using PG.Core;
using PG.Pages;
using PG.Rendering;
using PG.Rendering.Assets;
using PG.Rendering.Interface;

namespace PG.EditorHost;

/// <summary>Страницы идущей игры: файлы HTML из компонента UiDocument и то, что нарисовано на вкладке «Интерфейс».</summary>
public sealed class PlayUi(World world, SceneView view, AssetLibrary assets, UiRenderer renderer, Action<string> missing) : IUiPages
{
    /// <summary>Страницы сделаны под экран такой высоты (Steam Deck); на других всё растёт или уменьшается.</summary>
    public const float Height = 800;
    private const int MostMoves = 64;

    private sealed record Page(UiDocument Document, EntityRecord? Record);

    private readonly Dictionary<string, Page> pages = [];
    private readonly HashSet<string> told = [];
    private JsonElement canvas;
    // всё, что мышь успела между кадрами: быстрый щелчок не должен пропасть
    private readonly Queue<(Vector2? At, bool Held)> mouse = new();
    private (Vector2? At, bool Held) last;
    private Vector2 size;

    public bool MouseOver => pages.Values.Any(p => p.Document.Busy);

    /// <summary>Вкладка «Интерфейс» этой сцены.</summary>
    public void UseCanvas(JsonElement items)
    {
        canvas = items.ValueKind == JsonValueKind.Object ? items.Clone() : default;
        pages.Remove("");
        if (canvas.ValueKind != JsonValueKind.Object || !canvas.EnumerateObject().Any()) return;
        var document = new UiDocument(CanvasReader.Read(canvas), renderer);
        document.Clicked += e =>
        {
            foreach (var item in canvas.EnumerateObject())
                if (new ComponentReader(item.Value).Text("name", "") == e.Id && e.Id.Length > 0) GameEvent.Read(new ComponentReader(item.Value).Json("on_click")).Invoke();
        };
        pages[""] = new Page(document, null);
    }

    /// <summary>Страницы с диска поменялись.</summary>
    public void Reload()
    {
        foreach (var id in pages.Keys.Where(id => id.Length > 0).ToList()) pages.Remove(id);
        told.Clear();
    }

    /// <summary>Открыть новые страницы, закрыть лишние.</summary>
    private void Follow()
    {
        var wanted = view.Records.With("UiDocument");
        foreach (var id in pages.Keys.Where(id => id.Length > 0).ToList())
            if (!view.Records.IsActive(id) || !wanted.Any(w => w.Key == id && ReferenceEquals(w.Value, pages[id].Record))) pages.Remove(id);
        foreach (var (id, record) in wanted)
            if (!pages.ContainsKey(id) && view.Records.IsActive(id) && Open(id, new ComponentReader(record.Components["UiDocument"]).Text("Page", "")) is { } document)
                pages[id] = new Page(document, record);
    }

    private UiDocument? Open(string id, string file)
    {
        if (file.Length == 0) return null;
        if (Read(file) is not { } html)
        {
            if (told.Add(file)) missing(file);
            return null;
        }
        var folder = Path.GetDirectoryName(file) ?? "";
        var page = HtmlReader.Read(html, name => Read(Near(folder, name)) ?? Read(name));
        foreach (var e in page.Root.Everyone().Where(e => e.Tag == "img"))
            if (assets.Picture(Near(folder, e.Get("src"))) is not null) e.Set("src", Near(folder, e.Get("src")));
        var document = new UiDocument(page, renderer);
        document.Clicked += e => Call(id, e.Get("onclick"));
        return document;
    }

    private static string Near(string folder, string name) => Path.Combine(folder, name).Replace('\\', '/');

    private string? Read(string name)
    {
        var files = new ProjectFiles();
        if (assets.Folder is { } home) files.Open(home);
        try
        {
            return files.Find(name) is { } path ? File.ReadAllText(path) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>onclick="Menu.Play" или onclick="Menu.Buy(5)": метод компонента на том же объекте.</summary>
    private void Call(string id, string text)
    {
        if (text.Length == 0) return;
        int open = text.IndexOf('(');
        var value = open < 0 ? "" : text[(open + 1)..].TrimEnd(')', ';', ' ').Trim('\'', '"');
        JsonElement argument = float.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, out float number) ? JsonSerializer.SerializeToElement(number)
            : bool.TryParse(value, out bool flag) ? JsonSerializer.SerializeToElement(flag) : JsonSerializer.SerializeToElement(value);
        world.Call(new EventCall(new ObjectLink(id), (open < 0 ? text : text[..open]).Trim().TrimEnd(';'), new EventArgument(argument)));
    }

    // --- мышь и картинка -----------------------------------------------------------------------------
    /// <summary>at — доли картинки; null — мыши нет.</summary>
    public void Mouse(Vector2? at, bool pressed)
    {
        // движения склеиваются, нажатия — нет
        if (mouse.Count == 0 || pressed != last.Held || mouse.Count < MostMoves) mouse.Enqueue((at, pressed));
        last = (at, pressed);
    }

    public void Step()
    {
        Follow();
        while (mouse.TryDequeue(out var one)) Hear(one.At, one.Held);
        Hear(last.At, last.Held);
    }

    private void Hear(Vector2? place, bool held)
    {
        var at = place is { } m ? m * size : (Vector2?)null;
        // страница, которая выше, забирает мышь себе
        foreach (var page in Order().Reverse())
        {
            page.Document.Mouse(at, held);
            if (page.Document.Busy) at = null;
        }
    }

    private IEnumerable<Page> Order() => pages.Values.OrderBy(p => p.Record is { } r ? new ComponentReader(r.Components["UiDocument"]).Float("Order", 0) : -1);

    public void Draw(Stride.Graphics.GraphicsContext context, Stride.Graphics.Texture target)
    {
        if (pages.Count == 0) return;
        float scale = target.Height / Height;
        size = new Vector2(target.Width, target.Height) / scale;
        renderer.Begin(target, scale);
        foreach (var page in Order()) renderer.Add(page.Document.Draw(size));
        renderer.End(context, target);
    }

    public UiElement? Find(string selector) => pages.Values.Select(p => p.Document.Root.Find(selector)).FirstOrDefault(e => e is not null);

    public IEnumerable<UiElement> FindAll(string selector) => pages.Values.SelectMany(p => p.Document.Root.FindAll(selector));
}
