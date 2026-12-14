using System.Numerics;

namespace PG.Settings;

/// <summary>
/// Страница «Splash» настроек проекта (ProjectSettings).
/// </summary>
[SettingsPage("project/Splash")]
public struct SplashSettings
{
    public bool Show;

    [Default("#000000")]
    public Color Background;

    public LogosRow[] Logos;

    [Asset("html")]
    public string Page;

    [Default(3f)]
    [Min(0.2f)]
    [Max(60f)]
    public float PageSeconds;

    [Asset("mp4", "webm", "mkv", "mov", "ogv")]
    [Tooltip("ролик после картинок и страницы, со звуком; «Пропускать» действует и на него")]
    public string Video;

    [Kind("sound")]
    [Asset("wav", "mp3", "ogg", "flac")]
    public string Sound;

    [Default(true)]
    public bool Skip;

    public bool InEditor;

    /// <summary>Строка списка Logos.</summary>
    public struct LogosRow
    {
        [Asset("png", "jpg", "jpeg", "gif")]
        public string Image;

        [Default(2.5f)]
        [Min(0.2f)]
        [Max(30f)]
        public float Seconds;

        [Choice("Fade", "Zoom", "Slide", "None")]
        public string Motion;

        [Default(0.5f)]
        [Range(0.05f, 1f)]
        public float Size;
    }
}
