namespace PG;

/// <summary>Ролик на весь экран: заставка уровня, сюжетная сцена. Видео на предмете (телевизор) — просто картинка его материала.</summary>
public interface IVideoControl
{
    void Play(string file, bool skippable);
    void Stop();
    bool Playing { get; }
}

/// <summary>
/// <c>Video.Play(Intro);</c>, где <c>public VideoLink Intro;</c> — поле скрипта с выбранным роликом: ролик со звуком поверх игры; любая клавиша или кнопка пропускает (skippable).
/// Игра идёт дальше: поставить её на паузу — <c>Time.Scale = 0</c>, пока <c>Video.Playing</c>.
/// </summary>
public static class Video
{
    public static void Play(VideoLink video, bool skippable = true) => World.Current?.Video?.Play(video.Path, skippable);

    public static void Stop() => World.Current?.Video?.Stop();

    public static bool Playing => World.Current?.Video?.Playing == true;

    public static void AddTo(GameCode code) =>
        code.AddCall("Object", "PlayVideo", "asset:Video", static (_, a) => Play(new VideoLink(a.Text)));          // из события: «показать ролик»
}
