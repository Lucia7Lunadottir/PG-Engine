namespace PG;

/// <summary>Ролик на весь экран: заставка уровня, сюжетная сцена. Видео на предмете (телевизор) — просто картинка его материала.</summary>
public interface IVideoControl
{
    void Play(string file, bool skippable);
    void Stop();
    bool Playing { get; }
}

/// <summary>
/// <c>Video.Play("Videos/intro.mp4");</c> — ролик со звуком поверх игры; любая клавиша или кнопка пропускает (skippable).
/// Игра идёт дальше: поставить её на паузу — <c>Time.Scale = 0</c>, пока <c>Video.Playing</c>.
/// </summary>
public static class Video
{
    public static void Play(string file, bool skippable = true) => World.Current?.Video?.Play(file, skippable);

    public static void Stop() => World.Current?.Video?.Stop();

    public static bool Playing => World.Current?.Video?.Playing == true;

    public static void AddTo(GameCode code) =>
        code.AddCall("Object", "PlayVideo", "str", static (_, a) => Play(a.Text));          // из события: «показать ролик»
}
