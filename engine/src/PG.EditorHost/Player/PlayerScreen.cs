using Silk.NET.SDL;
using Window = Stride.Graphics.SDL.Window;

namespace PG.EditorHost;

/// <summary>
/// Полный экран и размер окна собранной игры: старт, Alt+Enter и меню настроек (PlayerOptions).
/// Режим окна в Stride держит GraphicsDeviceManager: на каждое изменение размера окна он применяет свой IsFullScreen,
/// поэтому всё переключается только через него (IsFullScreen, размер буфера, ApplyChanges) — прямые вызовы окна и SDL
/// он откатывал, оставляя растянутое окно с заголовком. Полный экран — окно без рамки во весь монитор
/// (FullscreenIsBorderlessWindow, SDL_WINDOW_FULLSCREEN_DESKTOP), как FullScreenWindow в Unity.
/// Новый режим применяется в начале кадра (Apply).
/// </summary>
public sealed unsafe class PlayerScreen(PlayGame game, Window window)
{
    private (int Width, int Height) windowed;
    private bool? wanted;

    public bool Full => game.GraphicsDeviceManager.IsFullScreen;

    /// <summary>При старте: размер окна и режим из сборки.</summary>
    public void Start(int width, int height, bool fullscreen)
    {
        windowed = (width, height);
        game.Window.FullscreenIsBorderlessWindow = true;
        wanted = fullscreen;
        Apply();
    }

    /// <summary>Alt+Enter.</summary>
    public void Toggle() => wanted = !Full;

    /// <summary>Игрок выбрал в меню полный экран, размер окна или VSync.</summary>
    public void UseOptions()
    {
        var device = game.GraphicsDeviceManager;
        if (PG.Settings.PlayerOptions.VSync is { } vsync) device.SynchronizeWithVerticalRetrace = vsync;
        if (PG.Settings.PlayerOptions.Resolution is { } size) windowed = size;
        wanted = PG.Settings.PlayerOptions.Fullscreen ?? Full;          // применит и новое разрешение: окно или размер рисования
    }

    /// <summary>Начало кадра: довести окно до выбранного режима — одним ApplyChanges менеджера.</summary>
    public void Apply()
    {
        if (wanted is not { } on)
        {
            PG.Settings.PlayerOptions.Know(Full);           // меню настроек всегда показывает настоящий режим
            return;
        }
        wanted = null;
        var device = game.GraphicsDeviceManager;
        var (width, height) = on ? Desktop() : windowed;
        game.Window.FullscreenIsBorderlessWindow = true;
        device.IsFullScreen = on;
        device.PreferredBackBufferWidth = width;
        device.PreferredBackBufferHeight = height;
        device.ApplyChanges();
        if (!on) Windowed();
        PG.Settings.PlayerOptions.Know(on);                // меню настроек покажет настоящий режим
        // в полном экране окно всегда размером монитора (так у Stride): выбранное разрешение — размер, в котором рисуется
        // мир, а FSR растягивает его на монитор, как разрешение в полном экране Unity
        var chosen = PG.Settings.PlayerOptions.Resolution;          // не выбирали — монитор во всю его чёткость
        float screenScale = on && chosen is { } size ? Math.Min(1, Math.Min((float)size.Width / width, (float)size.Height / height)) : 1;
        if (!PG.Settings.PlayerOptions.Quality.TryGetValue("ScreenScale", out var was) || was is not float known || Math.Abs(known - screenScale) > .001f)
            PG.Settings.PlayerOptions.SetQuality("ScreenScale", screenScale);
    }

    /// <summary>
    /// Окну — выбранный размер, по центру. Прямо через SDL: развёрнутое окно (после полного экрана оно часто такое)
    /// система размер менять не даёт, а Stride его из развёрнутого не возвращает.
    /// </summary>
    private void Windowed()
    {
        var sdl = Window.SDL;
        var handle = (Silk.NET.SDL.Window*)window.SdlHandle;
        sdl.RestoreWindow(handle);
        sdl.SetWindowSize(handle, windowed.Width, windowed.Height);
        sdl.SetWindowPosition(handle, (int)Sdl.WindowposCentered, (int)Sdl.WindowposCentered);
    }

    /// <summary>Размер монитора, на котором окно.</summary>
    private (int Width, int Height) Desktop()
    {
        var sdl = Window.SDL;
        int display = Math.Max(0, sdl.GetWindowDisplayIndex((Silk.NET.SDL.Window*)window.SdlHandle));
        DisplayMode mode;
        return sdl.GetDesktopDisplayMode(display, &mode) == 0 && mode.W > 0 ? (mode.W, mode.H) : windowed;
    }
}
