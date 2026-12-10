using PG.Rendering.Assets;
using Stride.Graphics;

namespace PG.EditorHost;

/// <summary>Заставка идущей игры (SplashScreen) и движущиеся картинки страниц (GIF).</summary>
public sealed partial class PlayGame
{
    private SplashScreen? splash;
    private MovingPictures? films;

    /// <summary>Собранная игра, а не «Играть» в редакторе: ей заставка положена всегда, если включена.</summary>
    public bool Built { get; init; }

    private MovingPictures Films => films ??= new MovingPictures(GraphicsDevice, FindFile);

    private string? FindFile(string name)
    {
        var files = new ProjectFiles();
        if (Assets.Folder is { } home) files.Open(home);
        return files.Find(name);
    }

    /// <summary>Картинка для страниц: кадр GIF («logo.gif#3») или обычная.</summary>
    private Texture? Picture(string name) => Films.Picture(name) ?? Assets.Picture(name);

    /// <summary>Мир начался: показать заставку, если она включена в «Настройках».</summary>
    private void StartSplash()
    {
        splash?.Dispose();
        splash = null;
        var settings = ProjectSettings("Splash");
        if (preview || ui is null || uiRenderer is null || !SplashScreen.Wanted(settings, Built)) return;
        var made = new SplashScreen(settings, ui, uiRenderer, Films, new PG.Sounds.PreviewSounds(FindFile, Environment.GetEnvironmentVariable("PG_SILENT") == "1"));
        if (made.Any) splash = made;
        else made.Dispose();
    }

    private PlayVideo? video;

    /// <summary>Ролики на весь экран (Video.Play) — только в игре.</summary>
    private void StartVideo()
    {
        video?.Dispose();
        video = preview || ui is null || uiRenderer is null || world is null ? null : new PlayVideo(ui, uiRenderer, Assets);
        if (world is not null) world.Video = video;
    }

    private bool splashVideo;

    /// <summary>
    /// Заставка идёт — мир ждёт. wall — настоящее время кадра. После картинок и страницы — ролик заставки (Splash → Video),
    /// со звуком, пропускается той же кнопкой; пока он идёт, мир тоже ждёт.
    /// </summary>
    private bool Splashing(float wall)
    {
        if (splashVideo)
        {
            video?.Step(wall, input.NewPress());
            if (video is { Playing: true }) return true;
            splashVideo = false;
            return false;
        }
        if (splash is null) return false;
        if (splash.Length > 0) splash.Step(wall, input.AnyPressed());
        if (splash.Length > 0 && !splash.Done) return true;
        var (film, skip) = (splash.Video, splash.Skippable);
        splash.Dispose();
        splash = null;
        if (film.Length == 0 || video is null) return false;
        video.Play(film, skip);
        splashVideo = video.Playing;
        return splashVideo;
    }
}
