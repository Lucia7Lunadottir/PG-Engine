using Stride.Engine;
using Stride.Games;
using Window = Stride.Graphics.SDL.Window;

namespace PG.EditorHost;

/// <summary>Запускает собранную игру.</summary>
public static class PlayerRun
{
    private const int FramesPerScene = 40;

    /// <summary>В окне, для игрока.</summary>
    public static int Play(PlayerSetup setup, GameCode code)
    {
        Prepare(setup);
        using var log = Journal(setup);
        var window = new Window(setup.Name);
        var controls = new PlayerWindow(window);
        var messages = new PlayerMessages(setup, controls);
        using var game = new PlayGame(messages, null, code, preview: false) { Built = true };
        messages.Game = game;
        messages.Going = () =>
        {
            // мышь нужна герою, пока не открыто меню
            controls.Catch(!Ui.CursorFree && World.Current is { } world && Characters.Any(world));
            if (game.IsMouseVisible == controls.Caught) game.IsMouseVisible = !controls.Caught;        // сам Stride курсор прячет всегда
            messages.Asleep = !setup.InBackground && !controls.Active;
            return true;
        };
        var screen = game.GraphicsDeviceManager;
        (screen.PreferredBackBufferWidth, screen.PreferredBackBufferHeight, screen.SynchronizeWithVerticalRetrace) = (setup.Width, setup.Height, setup.VSync);
        game.WindowCreated += (_, _) =>
        {
            (game.Window.Title, game.Window.AllowUserResizing, game.Window.FullscreenIsBorderlessWindow) = (setup.Name, true, true);
            game.Window.PreferredWindowedSize = new(setup.Width, setup.Height);
            if (setup.Icon is { } icon) controls.Show(icon);
            if (setup.Fullscreen) game.Window.IsFullscreen = true;
        };
        controls.FullscreenAsked += () => game.Window.IsFullscreen = !game.Window.IsFullscreen;
        PG.Settings.PlayerOptions.Resolutions = Resolutions();
        PG.Settings.PlayerOptions.ScreenChanged += () => UseScreen(game);
        Application.Quitting += game.Exit;
        try
        {
            game.Run(new GameContextSDL(window, setup.Width, setup.Height));
        }
        catch (Exception e) when (!game.Shown && GraphicsChoice.Api is not null)
        {
            Console.Error.WriteLine(e);
            window.Dispose();               // до первого кадра с этим API не дошло: окно закрыть, игру запустить со следующим
            Console.SetOut(TextWriter.Null);
            Console.SetError(TextWriter.Null);
            log?.Dispose();                 // журнал — следующей копии: она пишет в тот же файл
            if (GraphicsChoice.TryNext(e) is { } next) return next;
            throw;
        }
        ShaderCache.Share();
        return 0;
    }

    /// <summary>Размеры окна, которые игрок может выбрать в меню: обычные, не больше экрана.</summary>
    private static unsafe IReadOnlyList<(int Width, int Height)> Resolutions()
    {
        (int Width, int Height)[] usual = [(1280, 720), (1366, 768), (1600, 900), (1920, 1080), (2560, 1440), (3440, 1440), (3840, 2160)];
        Silk.NET.SDL.DisplayMode mode;
        if (Window.SDL.GetDesktopDisplayMode(0, &mode) != 0 || mode.W <= 0) return usual;
        var (wide, tall) = (mode.W, mode.H);
        var fitting = usual.Where(r => r.Width <= wide && r.Height <= tall).ToList();
        if (!fitting.Contains((wide, tall))) fitting.Add((wide, tall));
        return fitting;
    }

    /// <summary>Игрок выбрал в меню полный экран, размер окна или VSync (PlayerOptions).</summary>
    private static void UseScreen(PlayGame game)
    {
        var options = PG.Settings.PlayerOptions.Resolution;
        var screen = game.GraphicsDeviceManager;
        if (options is { } size)
        {
            (screen.PreferredBackBufferWidth, screen.PreferredBackBufferHeight) = (size.Width, size.Height);
            game.Window.PreferredWindowedSize = new(size.Width, size.Height);
        }
        if (PG.Settings.PlayerOptions.VSync is { } vsync) screen.SynchronizeWithVerticalRetrace = vsync;
        if (PG.Settings.PlayerOptions.Fullscreen is { } full && game.Window.IsFullscreen != full) game.Window.IsFullscreen = full;
        screen.ApplyChanges();
    }

    /// <summary>Без окна, для окна «Сборка»: пройти все сцены, проверить, что игра жива, и собрать шейдеры, которые ей нужны.</summary>
    public static int Check(PlayerSetup setup, GameCode code)
    {
        Wine.Adapt();
        ProjectFolders.UserFolder = Path.Combine(Path.GetTempPath(), $"pg-build-{Environment.ProcessId}");
        ShaderCache.Fresh = true;
        try
        {
            var messages = new PlayerMessages(setup, null);
            using var game = new PlayGame(messages, null, code, preview: false);
            using var shaders = new ShaderProgress(Environment.GetEnvironmentVariable("PG_SHADER_EXPECTED") is { Length: > 0 } known ? known : null);
            messages.Game = game;
            int frame = 0, scene = 0;
            messages.Going = () =>
            {
                if (++frame < FramesPerScene) return true;
                (frame, scene) = (0, scene + 1);
                if (scene >= setup.Scenes.Count) return false;
                Console.Error.WriteLine($"scene: {setup.Scenes[scene]}");
                Scenes.Load(new SceneLink(setup.Scenes[scene]));
                return true;
            };
            try
            {
                game.Run(new GameContextHeadless(1280, 720));
            }
            catch (Exception e) when (!game.Shown && GraphicsChoice.TryNext(e) is { } next)
            {
                return next;                // этот API здесь не завёлся: проверила копия со следующим
            }
            if (World.Current is null || Scenes.Loaded.Count == 0)
            {
                Console.Error.WriteLine("error: the scene did not load");
                return 1;
            }
            ShaderCache.Keep(setup.Shaders);
            return 0;
        }
        finally
        {
            if (Directory.Exists(ProjectFolders.UserFolder))
                Directory.Delete(ProjectFolders.UserFolder, true);
        }
    }

    /// <summary>Замер скорости без окна: сколько длится кадр, пока камера крутится. Ответ — в stderr.</summary>
    public static int Bench(PlayerSetup setup, GameCode code)
    {
        const int Warm = 300, Count = 600;
        ProjectFolders.UserFolder = Path.Combine(Path.GetTempPath(), "pg-bench");
        var messages = new PlayerMessages(setup, null);
        using var game = new PlayGame(messages, null, code, preview: false);
        messages.Game = game;
        var times = new List<double>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var busy = TimeSpan.Zero;
        int frame = 0;
        messages.Going = () =>
        {
            if (++frame > Warm) times.Add(clock.Elapsed.TotalMilliseconds);
            else busy = System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime;
            clock.Restart();
            messages.Turn(2);
            if (frame == Warm) messages.Measure();
            return frame < Warm + Count;
        };
        var size = (Environment.GetEnvironmentVariable("PG_BENCH") ?? "1920x1080").Split('x');
        messages.Wanted = (int.Parse(size[0]), int.Parse(size[1]));
        (game.GraphicsDeviceManager.PreferredBackBufferWidth, game.GraphicsDeviceManager.PreferredBackBufferHeight) = (int.Parse(size[0]), int.Parse(size[1]));
        game.Run(new GameContextHeadless(int.Parse(size[0]), int.Parse(size[1])));
        busy = System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime - busy;
        times.Sort();
        Console.Error.WriteLine(FormattableString.Invariant($"bench: {times.Average():0.00} ms, median {times[times.Count / 2]:0.00}, slow {times[times.Count * 99 / 100]:0.00}, fps {1000 / times.Average():0}, cpu {busy.TotalMilliseconds / times.Count:0.00}"));
        if (messages.Profile.ValueKind == System.Text.Json.JsonValueKind.Object)
            Console.Error.WriteLine("parts: " + string.Join(", ", messages.Profile.EnumerateObject().OrderByDescending(p => p.Value[0].GetSingle()).Select(p => FormattableString.Invariant($"{p.Name} {p.Value[0].GetSingle():0.00}"))));
        return 0;
    }

    private static void Prepare(PlayerSetup setup)
    {
        Wine.Adapt();
        ProjectFolders.UserFolder = setup.User;
        ShaderCache.Stock = setup.Shaders;
    }

    /// <summary>У игры нет консоли: что случилось, останется в Player.log.</summary>
    private static StreamWriter? Journal(PlayerSetup setup)
    {
        try
        {
            Directory.CreateDirectory(setup.User);
            var file = Path.Combine(setup.User, "Player.log");
            if (File.Exists(file)) File.Move(file, Path.Combine(setup.User, "Player-prev.log"), true);       // упала — следующий запуск не сотрёт, почему
            var log = new StreamWriter(file) { AutoFlush = true };
            Console.SetError(log);
            Console.SetOut(log);
            AppDomain.CurrentDomain.UnhandledException += (_, e) => log.WriteLine(e.ExceptionObject);
            return log;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
