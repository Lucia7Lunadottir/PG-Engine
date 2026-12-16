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
public sealed class EditorShell(string project, IReadOnlyList<string> windows) : Game
{
    private const float Bar = 26;                     // строка заголовка окна
    private static readonly Vector4 Back = new(.16f, .13f, .14f, 1), Head = new(.21f, .18f, .19f, 1), Title = new(.9f, .87f, .88f, 1);

    private UiRenderer? renderer;
    private ExtensionHost? host;
    private readonly ShellAnswers answers = new();
    private readonly Dictionary<string, UiBox> places = [];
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
        var inspector = new ShellInspector(Scene, keys => ShellAnswers.Translate(keys));
        inspector.Teach(answers);
        Put(inspector.Schema(Scene.GeneratedFolder));      // описание компонентов — окнам до того, как они откроются
        foreach (var name in windows) Put(new { type = "open", name, view = name });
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

    /// <summary>Окна полосами сверху вниз; поменялся размер — окну новый размер.</summary>
    private void Layout()
    {
        var screen = new Vector2(GraphicsDevice.Presenter.BackBuffer.Width, GraphicsDevice.Presenter.BackBuffer.Height);
        float each = screen.Y / Math.Max(1, windows.Count);
        for (int i = 0; i < windows.Count; i++)
        {
            var place = new UiBox(0, i * each + Bar, screen.X, each - Bar);
            if (places.TryGetValue(windows[i], out var was) && was == place) continue;
            places[windows[i]] = place;
            Put(new { type = "size", view = windows[i], width = place.Width, height = place.Height });
        }
    }

    private string? Under(Vector2 at) => places.FirstOrDefault(p => p.Value.Has(at)).Key;

    /// <summary>Мышь и клавиши — окну под мышью (нажатие — до отпускания тому, где нажали).</summary>
    private void Feed()
    {
        var size = new Vector2(GraphicsDevice.Presenter.BackBuffer.Width, GraphicsDevice.Presenter.BackBuffer.Height);
        var at = new Vector2(Input.MousePosition.X * size.X, Input.MousePosition.Y * size.Y);
        bool held = Input.IsMouseButtonDown(MouseButton.Left);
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
        GraphicsContext.CommandList.Clear(target, new Stride.Core.Mathematics.Color4(Back.X, Back.Y, Back.Z, 1));
        var draws = new List<UiDraw>();
        foreach (var shown in host!.Frame())
        {
            if (!places.TryGetValue(shown.Name, out var place)) continue;
            var bar = new UiBox(place.X, place.Y - Bar, place.Width, Bar);
            draws.Add(new UiDraw(bar, bar, Head));
            draws.Add(new UiDraw(new UiBox(bar.X + 10, bar.Y + 5, bar.Width - 20, Bar - 8), bar, Title) { Text = shown.Title, FontSize = 13, Bold = true });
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
