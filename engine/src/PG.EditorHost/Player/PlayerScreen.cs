using Stride.Core.Mathematics;
using Window = Stride.Graphics.SDL.Window;

namespace PG.EditorHost;

/// <summary>
/// Полный экран и размер окна собранной игры: Alt+Enter, старт и меню настроек (PlayerOptions). Прямо окну SDL:
/// свойство окна Stride (game.Window.IsFullscreen) окно не переключало, а GraphicsDeviceManager.ApplyChanges откатывал режим.
/// Полный экран — окно без рамок во весь монитор, как FullScreenWindow в Unity.
/// </summary>
public sealed class PlayerScreen(PlayGame game, Window window)
{
    private Size2 windowed;

    public bool Full { get; private set; }

    /// <summary>При старте: размер окна и режим из сборки.</summary>
    public void Start(int width, int height, bool fullscreen)
    {
        windowed = new Size2(width, height);
        window.FullscreenIsBorderlessWindow = true;
        SetFull(fullscreen);
    }

    /// <summary>Alt+Enter.</summary>
    public void Toggle() => SetFull(!Full);

    /// <summary>Игрок выбрал в меню полный экран, размер окна или VSync.</summary>
    public void UseOptions()
    {
        var options = PG.Settings.PlayerOptions.Resolution;
        if (PG.Settings.PlayerOptions.VSync is { } vsync && game.GraphicsDeviceManager.SynchronizeWithVerticalRetrace != vsync)
        {
            game.GraphicsDeviceManager.IsFullScreen = false;            // режим окна держит само окно: менеджер его не трогает
            game.GraphicsDeviceManager.SynchronizeWithVerticalRetrace = vsync;
            game.GraphicsDeviceManager.ApplyChanges();
        }
        if (options is { } size) windowed = new Size2(size.Width, size.Height);
        if (PG.Settings.PlayerOptions.Fullscreen is { } full && full != Full) SetFull(full);
        else if (!Full && options is not null) window.ClientSize = windowed;      // в окне: новый размер сразу
    }

    private void SetFull(bool on)
    {
        Full = on;
        PG.Settings.PlayerOptions.Know(on);              // меню настроек покажет настоящий режим
        window.IsFullScreen = on;
        if (!on) window.ClientSize = windowed;                           // из полного экрана — в выбранный размер
    }
}
