using System.Numerics;
using System.Text.Json;
using PG.Editor;
using PG.Rendering.Interface;
using PG.Pages;
using Stride.Engine;
using Stride.Games;
using Stride.Graphics;
using Stride.Input;
using Stride.Rendering;

namespace PG.EditorHost.Shell;

/// <summary>
/// Хозяин окон редактора на C# — вместо Qt и Python (её 16.12: «чтоб я могла работать без Python»). Своё окно (Stride, SDL),
/// в нём — те же C#-окна редактора (ExtensionHost, EditorWindow), что сейчас живут внутри Qt: рисует их UiRenderer, как
/// интерфейс игры, ввод идёт им напрямую. На вопросы окон отвечает <see cref="ShellAnswers"/> из ядра на C#.
/// <para>Версия 1: окна из командной строки полосами по вертикали. Дальше — доки, вкладки, меню, «Сцена» и «Игра»
/// (план: docs/plan/CSHARP_SHELL.md).</para>
/// </summary>
public sealed class EditorShell(string project) : Game
{
    private readonly ShellLayout layout = new();
    private Dictionary<string, string> titles = [];
    private string? dragging;                           // край раскладки, который тянут
    // цвета — тема персонажа, как у редактора на Qt (equestria_kit): фон, полоски вкладок, текст
    private Vector4 Back = new(.16f, .13f, .14f, 1), Head = new(.21f, .18f, .19f, 1), Title = new(.9f, .87f, .88f, 1), Gutter = new(.1f, .08f, .09f, 1);

    private static Vector4 Color(string hex) => new(Convert.ToInt32(hex[1..3], 16) / 255f, Convert.ToInt32(hex[3..5], 16) / 255f, Convert.ToInt32(hex[5..7], 16) / 255f, 1);

    private UiRenderer? renderer;
    private ExtensionHost? host;
    private readonly ShellAnswers answers = new();
    private readonly Dictionary<string, UiBox> places = [];

    /// <summary>Окна-«не C#» в середине: их показ — следующие шаги (кадр движка в «Сцене» и «Игре»).</summary>
    private static readonly HashSet<string> NotWindows = ["scene", "game"];
    private string? pressedIn;                          // кнопку мыши нажали в этом окне — ему и отпускание, где бы ни отпустили

    public ShellAnswers Answers => answers;

    /// <summary>Открытая сцена (документ ядра на C#).</summary>
    public ShellScene? Scene { get; private set; }

    /// <summary>Папка ассетов проекта (как workspace.project у Python): Assets внутри, если есть.</summary>
    private string? Assets => Directory.Exists(Path.Combine(project, "Assets")) ? Path.Combine(project, "Assets") : Directory.Exists(project) ? project : null;

    /// <summary>Проверка без окна: выйти после стольких кадров (0 — работать).</summary>
    public int ExitAfter { get; set; }
    private int frames;

    protected override void BeginRun()
    {
        base.BeginRun();
        IsFixedTimeStep = false;
        Window.Title = "PG Engine";
        Window.AllowUserResizing = true;
        new PG.Rendering.ShaderSources(EffectSystem).AddBuiltIn();
        renderer = new UiRenderer(GraphicsDevice, EffectSystem, Picture);
        renderer.UseFonts(new UiFonts(() => project).Read);
        host = new ExtensionHost(null, new Bridge(answers), project, new Painter(renderer));
        new ShellLayers(() => Assets, () => Put(new { type = "changed" })).Teach(answers);
        Scene = new ShellScene(Assets, Environment.GetEnvironmentVariable("PG_SCENE"), () => Put(new { type = "changed" }));
        new ShellHierarchy(Scene).Teach(answers);
        new ShellProject(() => Assets, () => Put(new { type = "changed" }), _ => { }).Teach(answers);
        var inspector = new ShellInspector(Scene, keys => ShellAnswers.Translate(keys));
        inspector.Teach(answers);
        Put(inspector.Schema(Scene.GeneratedFolder));      // описание компонентов — окнам до того, как они откроются
        var theme = EquestriaThemes.Current("pg-engine");
        (Back, Head, Title, Gutter) = (Color(theme["base"]), Color(theme["mantle"]), Color(theme["text"]), Color(theme["crust"]));
        // окнам — те же переменные CSS, что присылает Python (panels/extensions/view.py THEME)
        var colors = new Dictionary<string, string> { ["text"] = theme["text"], ["dim"] = theme["subtext"], ["field"] = theme["crust"], ["button"] = theme["mantle"], ["accent"] = theme["accent"], ["back"] = theme["base"] };
        foreach (var region in layout.All)
            foreach (var (view, _) in region.Tabs)
                if (!NotWindows.Contains(view))
                {
                    Put(new { type = "open", name = view, view });
                    Put(new { type = "theme", view, colors });
                }
        titles = ShellAnswers.Translate(layout.All.SelectMany(r => r.Tabs.Select(t => t.Title)).Append("shell.middle_later"));
        if (Environment.GetEnvironmentVariable("PG_SHOT") is { Length: > 0 } && Scene?.Doc.Ordered("scene").FirstOrDefault(r => r.Record["components"]?["Light"] is not null) is { Id: { } first })
            Scene.Doc.Select("scene", [first]);         // для проверки без окна: что-то выделено — «Свойствам» есть что показать
    }

    private readonly Dictionary<string, Texture?> pictures = [];

    /// <summary>Картинка по пути файла (значки строк, превью): загружается в видеокарту один раз.</summary>
    private Texture? Picture(string path)
    {
        if (pictures.TryGetValue(path, out var known)) return known;
        Texture? made = null;
        if (File.Exists(path) && PG.Import.Pictures.Read(path) is { } p)
            made = Texture.New2D(GraphicsDevice, p.Width, p.Height, PixelFormat.R8G8B8A8_UNorm_SRgb, p.Rgba);
        return pictures[path] = made;
    }

    /// <summary>Сообщение окнам — как его прислал бы Python.</summary>
    private void Put(object message) => host!.Bridge.Put(JsonSerializer.SerializeToElement(message));

    protected override void Update(GameTime time)
    {
        base.Update(time);
        if (ExitAfter > 0 && ++frames > ExitAfter) Exit();
        Layout();
        Feed();
        host!.Pump();
        while (answers.Posted.TryDequeue(out var message)) Tell(message);
    }

    private Vector2 Screen => new(GraphicsDevice.Presenter.BackBuffer.Width, GraphicsDevice.Presenter.BackBuffer.Height);

    /// <summary>Разложить по областям; окну, у которого поменялось место, — новый размер; невыбранной вкладке — ноль (не рисуется).</summary>
    private void Layout()
    {
        layout.Fit(Screen);
        foreach (var region in layout.All)
            foreach (var (view, _) in region.Tabs)
            {
                if (NotWindows.Contains(view)) continue;
                var place = layout.PlaceOf(view) ?? default;
                if (places.TryGetValue(view, out var was) && was == place) continue;
                places[view] = place;
                Put(new { type = "size", view, width = place.Width, height = place.Height });
            }
    }

    private string? Under(Vector2 at) => places.FirstOrDefault(p => p.Value.Width > 0 && p.Value.Has(at)).Key;

    private string TitleOf(string key) => titles.GetValueOrDefault(key, key);

    private float TextWidth(string key) => TitleOf(key).Sum(c => renderer!.Advance(c, 13, true, ""));

    /// <summary>Заголовки вкладок и края раскладки: щелчок — выбрать вкладку, тянуть промежуток — край.</summary>
    private bool Chrome(Vector2 at, bool pressed, bool held)
    {
        if (dragging is not null)
        {
            if (held) layout.Drag(dragging, at, Screen);
            else
            {
                dragging = null;
                layout.Save();
            }
            return true;
        }
        if (!pressed) return false;
        if (layout.EdgeAt(at, Screen) is { } edge)
        {
            dragging = edge;
            return true;
        }
        foreach (var (region, index, box) in layout.Headers(TextWidth))
            if (box.Has(at))
            {
                region.Active = index;
                layout.Save();
                return true;
            }
        return false;
    }

    /// <summary>Мышь и клавиши — окну под мышью (нажатие — до отпускания тому, где нажали).</summary>
    private void Feed()
    {
        var size = new Vector2(GraphicsDevice.Presenter.BackBuffer.Width, GraphicsDevice.Presenter.BackBuffer.Height);
        var at = new Vector2(Input.MousePosition.X * size.X, Input.MousePosition.Y * size.Y);
        bool held = Input.IsMouseButtonDown(MouseButton.Left);
        if (pressedIn is null && Chrome(at, Input.IsMouseButtonPressed(MouseButton.Left), held)) return;
        var view = held && pressedIn is not null ? pressedIn : Under(at);
        if (Input.IsMouseButtonPressed(MouseButton.Left)) pressedIn = view;
        if (!held) pressedIn = null;
        bool ctrl = Input.IsKeyDown(Keys.LeftCtrl) || Input.IsKeyDown(Keys.RightCtrl), shift = Input.IsKeyDown(Keys.LeftShift) || Input.IsKeyDown(Keys.RightShift);
        if (view is null || !places.TryGetValue(view, out var place)) return;
        var local = at - new Vector2(place.X, place.Y);
        Put(new { type = "mouse", view, x = local.X, y = local.Y, held, ctrl, shift });
        if (Input.IsMouseButtonPressed(MouseButton.Right)) Put(new { type = "context", view, x = local.X, y = local.Y });
        if (Input.MouseWheelDelta != 0) Put(new { type = "wheel", view, x = local.X, y = local.Y, notches = Input.MouseWheelDelta });
        foreach (var e in Input.Events)
            if (e is TextInputEvent text && text.Text.Length > 0) Put(new { type = "text", view, text = text.Text });
            else if (e is KeyEvent { IsDown: true } key && KeyName(key.Key) is { } named) Put(new { type = "key", view, key = named });
    }

    /// <summary>Клавиша, как её называют окна (как у Qt в Python-редакторе).</summary>
    private static string? KeyName(Keys key) => key switch
    {
        Keys.Back => "Backspace", Keys.Delete => "Delete", Keys.Enter => "Return", Keys.Escape => "Escape", Keys.Tab => "Tab",
        Keys.Left => "Left", Keys.Right => "Right", Keys.Up => "Up", Keys.Down => "Down", Keys.Home => "Home", Keys.End => "End",
        _ => null,
    };

    /// <summary>Что окна сказали редактору: пока — в консоль процесса (окно «Консоль» хозяина — следующим шагом).</summary>
    private static void Tell(object message)
    {
        var json = JsonSerializer.SerializeToElement(message);
        if (json.TryGetProperty("type", out var type) && type.GetString() is "error" or "message")
            Console.Error.WriteLine($"shell: {json}");
    }

    protected override void Draw(GameTime time)
    {
        base.Draw(time);
        var target = GraphicsDevice.Presenter.BackBuffer;
        GraphicsContext.CommandList.Clear(target, new Stride.Core.Mathematics.Color4(Gutter.X, Gutter.Y, Gutter.Z, 1));
        var draws = new List<UiDraw>();
        foreach (var region in layout.All)                 // фон областей и полоски вкладок
        {
            draws.Add(new UiDraw(region.Box, region.Box, Back));
            var strip = new UiBox(region.Box.X, region.Box.Y, region.Box.Width, ShellLayout.Tabs);
            draws.Add(new UiDraw(strip, strip, Head));
        }
        foreach (var (region, index, box) in layout.Headers(TextWidth))
        {
            bool on = region.Active == index;
            if (on) draws.Add(new UiDraw(box, box, Back) { Radius = 4 });
            draws.Add(new UiDraw(new UiBox(box.X + 12, box.Y + 6, box.Width - 12, ShellLayout.Tabs - 8), box, on ? Title : Title with { W = .55f })
                { Text = TitleOf(region.Tabs[index].Title), FontSize = 13, Bold = on });
        }
        if (layout.Middle.Shown is { } middle && NotWindows.Contains(middle) && layout.PlaceOf(middle) is { } empty)
            draws.Add(new UiDraw(new UiBox(empty.X + 20, empty.Y + 20, empty.Width - 40, 40), empty, Title with { W = .6f }) { Text = TitleOf("shell.middle_later"), FontSize = 14 });
        foreach (var shown in host!.Frame())
        {
            if (!places.TryGetValue(shown.Name, out var place) || place.Width < 1) continue;
            foreach (var d in shown.Draws)
                draws.Add(d with { Box = Moved(d.Box, place), Clip = Cut(Moved(d.Clip, place), place) });
        }
        renderer!.Begin(target, 1);
        renderer.Add(draws);
        renderer.End(GraphicsContext, target);
        WindowShot.Take(GraphicsContext.CommandList, target);       // PG_SHOT — картинка кадра для проверки без окна
    }

    private static UiBox Moved(UiBox b, UiBox to) => b with { X = b.X + to.X, Y = b.Y + to.Y };

    private static UiBox Cut(UiBox b, UiBox to)
    {
        float x = Math.Max(b.X, to.X), y = Math.Max(b.Y, to.Y);
        return new UiBox(x, y, Math.Max(0, Math.Min(b.Right, to.Right) - x), Math.Max(0, Math.Min(b.Bottom, to.Bottom) - y));
    }

    /// <summary>Окнам нужен только замер текста: рисует хозяин сам, без перевода в JSON.</summary>
    private sealed class Painter(UiRenderer measure) : IExtensionPainter
    {
        public IUiMeasure Measure => measure;

        public object Show(UiDraw draw) => draw;
    }
}
