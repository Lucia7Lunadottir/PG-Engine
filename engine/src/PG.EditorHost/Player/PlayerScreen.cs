using Silk.NET.SDL;
using Window = Stride.Graphics.SDL.Window;

namespace PG.EditorHost;

/// <summary>
/// Полный экран и размер окна собранной игры: старт, Alt+Enter и меню настроек (PlayerOptions). Прямо через SDL:
/// свойства окна Stride оставляли рамку и переключали через раз, а GraphicsDeviceManager.ApplyChanges откатывал режим.
/// Полный экран — окно во весь монитор без рамки (SDL_WINDOW_FULLSCREEN_DESKTOP), как FullScreenWindow в Unity.
/// Новый режим применяется в начале кадра (Apply): так его не перебьёт то, что окно делает с той же клавишей само.
/// </summary>
public sealed unsafe class PlayerScreen(PlayGame game, Window window)
{
    private const uint Desktop = (uint)WindowFlags.FullscreenDesktop;

    private (int Width, int Height) windowed;
    private bool? wanted;

    private static Sdl Sdl => Window.SDL;

    private Silk.NET.SDL.Window* Handle => (Silk.NET.SDL.Window*)window.SdlHandle;

    /// <summary>Окно сейчас на весь экран — по самому SDL.</summary>
    public bool Full => (Sdl.GetWindowFlags(Handle) & Desktop) != 0;

    /// <summary>При старте: размер окна и режим из сборки.</summary>
    public void Start(int width, int height, bool fullscreen)
    {
        windowed = (width, height);
        wanted = fullscreen;
        Apply();
    }

    /// <summary>Alt+Enter: наоборот тому, что сейчас на экране.</summary>
    public void Toggle() => wanted = !Full;

    /// <summary>Игрок выбрал в меню полный экран, размер окна или VSync.</summary>
    public void UseOptions()
    {
        if (PG.Settings.PlayerOptions.VSync is { } vsync && game.GraphicsDeviceManager.SynchronizeWithVerticalRetrace != vsync)
        {
            game.GraphicsDeviceManager.IsFullScreen = false;            // режим окна держит SDL: менеджер его не трогает
            game.GraphicsDeviceManager.SynchronizeWithVerticalRetrace = vsync;
            game.GraphicsDeviceManager.ApplyChanges();
        }
        if (PG.Settings.PlayerOptions.Resolution is { } size)
        {
            windowed = size;
            if (!Full && PG.Settings.PlayerOptions.Fullscreen != true) Resize();
        }
        if (PG.Settings.PlayerOptions.Fullscreen is { } full) wanted = full;
    }

    /// <summary>Начало кадра: довести окно до выбранного режима.</summary>
    public void Apply()
    {
        if (wanted is not { } on) return;
        wanted = null;
        if (on != Full)
        {
            Sdl.SetWindowFullscreen(Handle, on ? Desktop : 0);
            if (!on)
            {
                Sdl.SetWindowBordered(Handle, SdlBool.True);
                Resize();
            }
        }
        PG.Settings.PlayerOptions.Know(on);                // меню настроек покажет настоящий режим
    }

    private void Resize()
    {
        Sdl.SetWindowSize(Handle, windowed.Width, windowed.Height);
        Sdl.SetWindowPosition(Handle, (int)Sdl.WindowposCentered, (int)Sdl.WindowposCentered);
    }
}
