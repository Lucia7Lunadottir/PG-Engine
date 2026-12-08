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
        using var game = new PlayGame(messages, null, code, preview: false);
        messages.Game = game;
        messages.Going = () =>
        {
            // мышь нужна герою, пока не открыто меню
            controls.Catch(!Ui.CursorFree && World.Current is { } world && Characters.Any(world));
            if (game.IsMouseVisible == controls.Caught) game.IsMouseVisible = !controls.Caught;        // сам Stride курсор прячет всегда
            messages.Asleep = !setup.InBackground && !controls.Focused;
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
        Application.Quitting += game.Exit;
        game.Run(new GameContextSDL(window, setup.Width, setup.Height));
        ShaderCache.Share();
        return 0;
    }

    /// <summary>Без окна, для окна «Сборка»: пройти все сцены, проверить, что игра жива, и собрать шейдеры, которые ей нужны.</summary>
    public static int Check(PlayerSetup setup, GameCode code)
    {
        ProjectFolders.UserFolder = Path.Combine(Path.GetTempPath(), $"pg-build-{Environment.ProcessId}");
        ShaderCache.Fresh = true;
        try
        {
            var messages = new PlayerMessages(setup, null);
            using var game = new PlayGame(messages, null, code, preview: false);
            messages.Game = game;
            int frame = 0, scene = 0;
            messages.Going = () =>
            {
                if (++frame < FramesPerScene) return true;
                (frame, scene) = (0, scene + 1);
                if (scene >= setup.Scenes.Count) return false;
                Console.Error.WriteLine($"scene: {setup.Scenes[scene]}");
                Scenes.Load(setup.Scenes[scene]);
                return true;
            };
            game.Run(new GameContextHeadless(1280, 720));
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
            if (Directory.Exists(ProjectFolders.UserFolder)) Directory.Delete(ProjectFolders.UserFolder, true);
        }
    }

    private static void Prepare(PlayerSetup setup)
    {
        ProjectFolders.UserFolder = setup.User;
        ShaderCache.Stock = setup.Shaders;
    }

    /// <summary>У игры нет консоли: что случилось, останется в Player.log.</summary>
    private static StreamWriter? Journal(PlayerSetup setup)
    {
        try
        {
            Directory.CreateDirectory(setup.User);
            var log = new StreamWriter(Path.Combine(setup.User, "Player.log")) { AutoFlush = true };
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
