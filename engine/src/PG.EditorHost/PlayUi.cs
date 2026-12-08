using System.Numerics;
using System.Text.Json;
using PG.Core;
using PG.Pages;
using PG.Rendering;
using PG.Rendering.Assets;
using PG.Rendering.Interface;

namespace PG.EditorHost;

/// <summary>Страницы идущей игры: файлы HTML из компонента UiDocument и холсты (Canvas).</summary>
public sealed class PlayUi(World world, SceneView view, AssetLibrary assets, UiRenderer renderer, Action<string> missing) : IUiPages
{
    /// <summary>Страницы сделаны под экран такой высоты (Steam Deck); на других всё растёт или уменьшается.</summary>
    public const float Height = 800;
    private const int MostMoves = 64;
    private const string KeyAttribute = "data-key";

    private sealed record Page(UiDocument Document, EntityRecord? Record);

    private readonly Dictionary<string, Page> pages = [];
    private readonly HashSet<string> told = [];
    private readonly UiFonts fonts = new(() => assets.Folder);
    private readonly UiPad pad = new();
    private readonly PlayCanvases canvases = new(world, view, renderer);
    // всё, что мышь успела между кадрами: быстрый щелчок не должен пропасть
    private readonly Queue<(Vector2? At, bool Held)> mouse = new();
    private (Vector2? At, bool Held) last;
    private Vector2 size;

    public bool MouseOver => Documents.Any(d => d.Busy);

    /// <summary>В поле ввода печатают: клавиши игре не нужны.</summary>
    public bool Typing => Documents.Any(d => d.Typing);

    /// <summary>Страницы с диска поменялись.</summary>
    public void Reload()
    {
        foreach (var id in pages.Keys.Where(id => id.Length > 0).ToList()) pages.Remove(id);
        told.Clear();
        fonts.Forget();
        renderer.UseFonts(fonts.Read);
    }

    private bool fontsReady;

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
        foreach (var (family, font) in page.Fonts) fonts.Add(family, Near(folder, font));
        renderer.UseFonts(fonts.Read);
        Translate(page);
        var document = new UiDocument(page, renderer);
        document.Clicked += e => Call(id, e.Get("onclick"));
        document.Changed += (e, value) =>
        {
            if (e.Get("onchange") is { Length: > 0 } call) Call(id, $"{call.Split('(')[0]}({value})");
        };
        return document;
    }

    /// <summary>&lt;p data-key="menu.start"&gt;: слова из таблицы переводов.</summary>
    private static void Translate(UiPage page)
    {
        foreach (var e in page.Root.Everyone().Where(e => e.Get(KeyAttribute).Length > 0)) e.Text = Localization.Get(e.Get(KeyAttribute), e.Text);
    }

    private static string Near(string folder, string name) => Path.Combine(folder, name).Replace('\\', '/');

    private string? Read(string name)
    {
        var files = new ProjectFiles();
        if (assets.Folder is { } home) files.Open(home);
        try
        {
            return files.Find(name) is { } path ? GameFiles.ReadAllText(path) : null;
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

    /// <summary>Колесо и клавиатура для страниц: text — напечатанные буквы, keys — клавиши без букв.</summary>
    public void Keyboard(float wheel, string text, IEnumerable<string> keys)
    {
        if (wheel != 0 && last.At is { } at)
            foreach (var document in Documents) document.Wheel(at * size, wheel);
        foreach (var document in Documents.Where(d => d.Typing).ToList())
        {
            document.Type(text);
            foreach (var key in keys) document.Key(key);
        }
    }

    /// <summary>Геймпад и стрелки: работают на верхней странице, если открыто меню (Ui.CursorFree или autofocus).</summary>
    private void Pad(float delta)
    {
        var menu = Order().Reverse().FirstOrDefault(d => (Ui.CursorFree || d.IsMenu) && d.CanNavigate);
        if (menu is null || menu.Typing) return;
        pad.Step(menu, world.Input.Now, delta);
    }

    private float passed;
    private int words;

    public void Step(float delta)
    {
        Follow();
        if (words != Localization.Version)
        {
            words = Localization.Version;
            foreach (var (document, _) in pages.Values) Translate(document.Page);
        }
        canvases.Step();
        if (!fontsReady) renderer.UseFonts(fonts.Read);
        fontsReady = true;
        passed += delta;
        Pad(delta);
        while (mouse.TryDequeue(out var one)) Hear(one.At, one.Held);
        Hear(last.At, last.Held);
    }

    private void Hear(Vector2? place, bool held)
    {
        var at = place is { } m ? m * size : (Vector2?)null;
        // страница, которая выше, забирает мышь себе
        foreach (var document in Order().Reverse())
        {
            document.Mouse(at, held);
            if (document.Busy) at = null;
        }
    }

    private IEnumerable<UiDocument> Documents => pages.Values.Select(p => p.Document).Concat(canvases.All.Select(c => c.Document));

    private IEnumerable<UiDocument> Order() => pages.Values.Select(p => (p.Document, Order: p.Record is { } r ? (int)new ComponentReader(r.Components["UiDocument"]).Float("Order", 0) : 0))
        .Concat(canvases.All).OrderBy(p => p.Order).Select(p => p.Document);

    public void Draw(Stride.Graphics.GraphicsContext context, Stride.Graphics.Texture target)
    {
        var all = Order().ToList();
        if (all.Count == 0) return;
        float scale = target.Height / Height;
        size = new Vector2(target.Width, target.Height) / scale;
        renderer.Begin(target, scale);
        foreach (var document in all) renderer.Add(document.Draw(size, passed));
        passed = 0;
        renderer.End(context, target);
    }

    public UiElement? Find(string selector) => Documents.Select(d => d.Root.Find(selector)).FirstOrDefault(e => e is not null);

    public IEnumerable<UiElement> FindAll(string selector) => Documents.SelectMany(d => d.Root.FindAll(selector));
}
