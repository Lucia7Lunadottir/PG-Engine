using System.Numerics;
using Friflo.Engine.ECS;

namespace PG;

/// <summary>Звук, который попросил код. At — где; null — одинаково слышно везде.</summary>
public readonly record struct SoundOrder(string Clip, Vector3? At, float Volume, float Pitch, string Group, float MinDistance, float MaxDistance);

/// <summary>
/// Звук, который должен звучать прямо сейчас (Timeline): с этой секунды файла и с этой громкостью. Его надо называть каждый кадр:
/// о ком в кадре не сказали, тот замолкает. Key — чей он; Playing — false на паузе.
/// </summary>
public readonly record struct TimedSound(string Key, string Clip, float At, float Volume, string Group, Vector3? Position, bool Playing);

/// <summary>Куда Timeline называет свои звуки: в игре — звук мира, в редакторе — его собственный.</summary>
public interface ITimedSounds
{
    /// <summary>Звук Timeline на этот кадр.</summary>
    void Timed(TimedSound sound);
}

/// <summary>Звук мира. Мир о его устройстве ничего не знает.</summary>
public interface IAudio : ITimedSounds
{
    void Play(SoundOrder order);

    /// <summary>Сменить музыку; пустое имя — выключить.</summary>
    void Music(string clip, float volume, float fade);

    void SetVolume(string group, float volume);

    float GetVolume(string group);

    /// <summary>Замерло всё, кроме группы UI.</summary>
    bool Paused { get; set; }
}

/// <summary>
/// Звук из кода. Звуки — ассеты: поле <c>public AudioClipLink Hit;</c> в скрипте, файл выбирается в «Свойствах».
/// <c>Audio.Play(Hit, transform.Position)</c>, <c>Audio.PlayMusic(Battle)</c>, <c>Audio.SetVolume("Music", 0.5f)</c>.
/// </summary>
public static class Audio
{
    private static IAudio? Now => World.Current?.Sound;

    /// <summary>Сыграть один раз в этом месте. Звать можно из любой системы.</summary>
    public static void Play(AudioClipLink clip, Vector3 at, float volume = 1, float pitch = 1, string group = "Effects", float minDistance = 1, float maxDistance = 30) =>
        Now?.Play(new SoundOrder(clip.Path, at, volume, pitch, group, minDistance, maxDistance));

    /// <summary>Сыграть один раз, одинаково слышно везде: кнопка, награда.</summary>
    public static void Play(AudioClipLink clip, float volume = 1, float pitch = 1, string group = "UI") => Now?.Play(new SoundOrder(clip.Path, null, volume, pitch, group, 1, 30));

    /// <summary>Музыка: играет по кругу, прежняя плавно уходит. Та же самая заново не начинается.</summary>
    public static void PlayMusic(AudioClipLink clip, float volume = 1, float fade = 2) => Now?.Music(clip.Path, volume, fade);

    public static void StopMusic(float fade = 2) => Now?.Music("", 0, fade);

    /// <summary>Громкость группы, от 0 до 1: для ползунков в настройках. "Master" — всё сразу.</summary>
    public static void SetVolume(string group, float volume) => Now?.SetVolume(group, volume);

    public static float GetVolume(string group) => Now?.GetVolume(group) ?? 1;

    /// <summary>Пауза: всё замирает, кроме звуков меню (группа UI).</summary>
    public static bool Paused
    {
        get => Now?.Paused ?? false;
        set
        {
            if (Now is { } now) now.Paused = value;
        }
    }
}

/// <summary>Компоненты звука.</summary>
public static class AudioComponents
{
    public static void AddTo(GameCode code)
    {
        code.Add(new GameComponent(nameof(AudioSource), typeof(AudioSource), (entity, values) =>
        {
            var source = entity.HasComponent<AudioSource>() ? entity.GetComponent<AudioSource>() : default;      // поправили громкость — звук не начинается заново
            source.Read(values);
            entity.AddComponent(source);
        }, entity => entity.RemoveComponent<AudioSource>()));
        code.AddComponent(nameof(MusicZone), MusicZone.Read);
        code.AddComponent(nameof(ReverbZone), ReverbZone.Read);
        Call(code, "Play", (ref AudioSource s, EventArgument _) => s.Play());
        Call(code, "Stop", (ref AudioSource s, EventArgument _) => s.Stop());
        Call(code, "Pause", (ref AudioSource s, EventArgument _) => s.Pause());
        Call(code, "UnPause", (ref AudioSource s, EventArgument _) => s.UnPause());
        Call(code, "PlayClip", (ref AudioSource s, EventArgument a) => s.Play(new AudioClipLink(a.Text)), "asset:AudioClip");
    }

    private delegate void Change(ref AudioSource source, EventArgument argument);

    private static void Call(GameCode code, string method, Change change, string kind = "") => code.AddCall(nameof(AudioSource), method, kind, (entity, argument) =>
    {
        if (entity.HasComponent<AudioSource>()) change(ref entity.GetComponent<AudioSource>(), argument);
    });
}
