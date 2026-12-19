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
    // что игрок выбрал в полях страниц ("файл#id" → значение): выключенная страница забывается целиком, а открытые
    // снова настройки должны показать выбранное, а не то, что написано в HTML
    private readonly Dictionary<string, string> chosen = [];
    private readonly UiFonts fonts = new(() => assets.Folder);
    private readonly UiPad pad = NewPad();

    private static UiPad NewPad()
    {
        var pad = new UiPad();
        pad.Unhandled += Ui.PressBack;
        return pad;
    }
    private readonly PlayCanvases canvases = new(world, view, renderer);
    // всё, что мышь успела между кадрами: быстрый щелчок не должен пропасть
    private readonly Queue<(Vector2? At, bool Held)> mouse = new();
    private (Vector2? At, bool Held) last;
    private Vector2 size;

    public bool MouseOver => Documents.Any(d => d.Busy);

    /// <summary>Страница поверх всего (заставка): пока она есть, остальные не видны и мышь не получают.</summary>
    public UiDocument? Cover { get; set; }

    /// <summary>Под всеми страницами игры, мышь не слышит: раскадровка камеры (Storyboard).</summary>
    public UiDocument? Under { get; set; }

    /// <summary>Страница не от объекта (заставка): её onclick никого не зовут.</summary>
    public UiDocument? OpenPage(string file) => Open("", file, new PageListeners());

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
        {
            if (pages.ContainsKey(id) || !view.Records.IsActive(id)) continue;
            var about = new ComponentReader(record.Components["UiDocument"]);
            if (Open(id, about.Text("Page", ""), PageListeners.Read(about.Json("Events"))) is { } document) pages[id] = new Page(document, record);
        }
    }

    /// <param name="listeners">События, настроенные на компоненте UiDocument в «Свойствах» (поле Events).</param>
    private UiDocument? Open(string id, string file, PageListeners listeners)
    {
        // без файла — пустая страница: её собирают из кода (rootVisualElement), как UIDocument без UXML
        var html = file.Length > 0 ? Read(file) : "";
        if (html is null)
        {
            if (told.Add(file)) missing(file);
            return null;
        }
        var folder = Path.GetDirectoryName(file) ?? "";
        Func<string, string?> near = name => Read(Near(folder, name)) ?? Read(name);
        // UXML Unity — те же элементы UI Toolkit (PG.UIElements), стили — USS
        var lost = new List<string>();
        var page = file.EndsWith(".uxml", StringComparison.OrdinalIgnoreCase) ? PG.UIElements.UxmlReader.Read(html, near, lost) : HtmlReader.Read(html, near);
        if (lost.Count > 0 && told.Add(file + "?"))        // в консоль редактора предупреждением, как Debug.LogWarning
            Console.WriteLine($"[Warning] {file}: не понято — {string.Join(", ", lost.Distinct())}");
        foreach (var e in page.Root.Everyone().Where(e => e.Tag == "img"))
            if (assets.Picture(Near(folder, e.Get("src"))) is not null) e.Set("src", Near(folder, e.Get("src")));
        foreach (var (family, font) in page.Fonts) fonts.Add(family, Near(folder, font));
        renderer.UseFonts(fonts.Read);
        Translate(page);
        Remember(file, page.Root);
        listeners.MarkBack(page.Root);
        var document = new UiDocument(page, renderer);
        document.Clicked += e =>
        {
            Call(id, e.Get("onclick"));
            listeners.Fire(e, PG.Components.PageEventKind.Click);
        };
        document.BackPressed += e =>
        {
            Call(id, e.Get("onback"));
            listeners.Fire(e, PG.Components.PageEventKind.Back);
        };
        document.Changed += (e, value) =>
        {
            if (e.Id.Length > 0) chosen[$"{file}#{e.Id}"] = value;
            if (e.Get("onchange") is { Length: > 0 } call) Call(id, $"{call.Split('(')[0]}({value})");
            listeners.Fire(e, PG.Components.PageEventKind.Change, Argument($"{value}"));
        };
        return document;
    }

    /// <summary>Вернуть полям с id то, что игрок в них выбрал, пока страница была закрыта.</summary>
    private void Remember(string file, UiElement root)
    {
        foreach (var e in root.Everyone().Where(e => e.Id.Length > 0))
        {
            if (!chosen.TryGetValue($"{file}#{e.Id}", out var value)) continue;
            if (e.Get("type") is "checkbox" or "radio")
            {
                if (value == "true") e.Set("checked", "");
                else e.Unset("checked");
            }
            else e.Set("value", value);
        }
    }

    /// <summary>&lt;p data-key="menu.start"&gt;: слова из таблицы переводов.</summary>
    private static void Translate(UiPage page)
    {
        foreach (var e in page.Root.Everyone().Where(e => e.Get(KeyAttribute).Length > 0)) e.Text = Localization.Get(e.Get(KeyAttribute), e.Text);
        page.TranslateLists(Localization.Get);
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
        world.Call(new EventCall(new ObjectLink(id), (open < 0 ? text : text[..open]).Trim().TrimEnd(';'), new EventArgument(Argument(value))));
    }

    /// <summary>Значение со страницы — тем, чем оно выглядит: число, да/нет или текст.</summary>
    private static JsonElement Argument(string value) =>
        float.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, out float number) ? JsonSerializer.SerializeToElement(number)
        : bool.TryParse(value, out bool flag) ? JsonSerializer.SerializeToElement(flag) : JsonSerializer.SerializeToElement(value);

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

    /// <summary>Открытое меню само примет «Назад» (закроет панель): игре эту клавишу не отдавать (BackGuard).</summary>
    public bool TakesBack() => Order().Reverse().FirstOrDefault(d => (Ui.CursorFree || d.IsMenu) && d.CanNavigate) is { Typing: false } menu && menu.CanBack();

    /// <summary>Геймпад и стрелки: работают на верхней странице, если открыто меню (Ui.CursorFree или autofocus).</summary>
    private void Pad(float delta)
    {
        var menu = Order().Reverse().FirstOrDefault(d => (Ui.CursorFree || d.IsMenu) && d.CanNavigate);
        if (menu != opened && menu is not null && world.Input.Now.Device != DeviceKind.Keyboard) menu.FocusFirst();     // меню открылось у геймпада: выбор сразу виден
        opened = menu;
        if (menu is null || menu.Typing)
        {
            pad.Remember(world.Input);
            return;
        }
        pad.Step(menu, world.Input, delta);
    }

    private UiDocument? opened;
    private DeviceKind? promptsFor;
    private int promptPages = -1;

    /// <summary>
    /// Подсказки кнопок под устройство: &lt;span data-prompt="submit"&gt; — «A», «✕», «B» или «Enter»; back, tab-left, tab-right
    /// или путь управления (Pad/North). На корне страницы — класс device-xbox / device-playstation / device-keyboard…:
    /// свои картинки кнопок можно включать стилями.
    /// </summary>
    private void Prompts()
    {
        var device = world.Input.Now.Device;
        var all = Documents.ToList();
        if (device == promptsFor && all.Count == promptPages) return;
        (promptsFor, promptPages) = (device, all.Count);
        foreach (var document in all)
        {
            foreach (var kind in Enum.GetValues<DeviceKind>()) document.Root.SetClass("device-" + kind.ToString().ToLowerInvariant(), kind == device);
            var (previous, next) = document.TabActions();
            foreach (var e in document.Root.Everyone().Where(e => e.Get("data-prompt").Length > 0))
                e.Text = e.Get("data-prompt") switch
                {
                    "tab-left" when world.Input.Has(previous) => world.Input.Label(previous),      // свои действия ряда вкладок (TabBar)
                    "tab-right" when world.Input.Has(next) => world.Input.Label(next),
                    var what => Prompt(what, device),
                };
        }
    }

    internal static string Prompt(string what, DeviceKind device)
    {
        var (pad, key) = what switch
        {
            "submit" => ("Pad/South", "Enter"), "back" => ("Pad/East", "Esc"), "tab-left" => ("Pad/LeftShoulder", "Q"), "tab-right" => ("Pad/RightShoulder", "E"),
            _ => (what, what.Contains('/') ? what[(what.IndexOf('/') + 1)..] : what),
        };
        return device == DeviceKind.Keyboard ? (what.StartsWith("Pad/", StringComparison.Ordinal) ? ControlNames.Of(what, device) : key) : ControlNames.Of(pad, device);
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
        Prompts();
        if (!fontsReady) renderer.UseFonts(fonts.Read);
        fontsReady = true;
        passed += delta;
        Pad(delta);
        if (Cover is not null)
        {
            mouse.Clear();
            return;
        }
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
        List<UiDocument> all = Cover is { } cover ? [cover] : [.. Under is { } under ? [under] : Array.Empty<UiDocument>(), .. Order()];
        if (all.Count == 0) return;
        float scale = target.Height / Height;
        size = new Vector2(target.Width, target.Height) / scale;
        renderer.Begin(target, scale);
        foreach (var document in all) renderer.Add(document.Draw(size, passed));
        passed = 0;
        renderer.End(context, target);
    }

    private const string Subtitles = """
        <style>
          #pg-subtitles { position: absolute; left: 10%; right: 10%; bottom: 48px; display: flex; flex-direction: column; align-items: center; gap: 4px }
          #pg-speaker { color: #ffd88a; font-size: 22px; font-weight: bold }
          #pg-line { color: #ffffff; font-size: 26px; background: rgba(0, 0, 0, 0.5); padding: 8px 18px; border-radius: 10px; text-align: center }
        </style>
        <div id="pg-subtitles"><div id="pg-speaker"></div><div id="pg-line"></div></div>
        """;

    /// <summary>Встроенные субтитры внизу экрана (Timeline): кто говорит и что; alpha 0 — спрятать.</summary>
    public void Subtitle(string speaker, string text, float alpha)
    {
        if (!pages.TryGetValue("", out var page))
        {
            if (alpha <= 0) return;
            pages[""] = page = new Page(new UiDocument(HtmlReader.Read(Subtitles, _ => null), renderer), null);
        }
        var root = page.Document.Root;
        var (who, line) = (root.Find("#pg-speaker"), root.Find("#pg-line"));
        if (who is null || line is null || root.Find("#pg-subtitles") is not { } box) return;
        (who.Text, line.Text) = (speaker, text);
        who.SetStyle("display", speaker.Length > 0 ? "block" : "none");
        box.SetStyle("opacity", Math.Clamp(alpha, 0, 1).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
        box.SetStyle("display", alpha > 0 && text.Length > 0 ? "flex" : "none");
    }

    public void Select(string objectId) => canvases.Select(objectId);

    public UiElement? RootOf(string objectId) =>
        pages.TryGetValue(objectId, out var page) ? page.Document.Root : canvases.RootOf(objectId);

    public UiElement? Find(string selector) => Documents.Select(d => d.Root.Find(selector)).FirstOrDefault(e => e is not null);

    public IEnumerable<UiElement> FindAll(string selector) => Documents.SelectMany(d => d.Root.FindAll(selector));
}
