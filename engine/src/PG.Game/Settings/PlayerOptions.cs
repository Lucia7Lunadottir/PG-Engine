using System.Text.Json;
using PG.Core;

namespace PG.Settings;

/// <summary>
/// Настройки, которые игрок меняет в меню игры: громкость, графика, экран. Это поверх «Настроек» проекта
/// (страница Quality): игра меняет только то, что выбрал игрок. Применяет движок — окно игры и картинка.
/// Из кода: <c>PlayerOptions.SetShadows("Low")</c>; из событий кнопок и ползунков — вызовы «Settings.…».
/// Выбор игрока хранится между запусками (её 18.12: «не хранится») — в <see cref="Prefs"/>, ключ <see cref="Key"/>.
/// </summary>
public static class PlayerOptions
{
    /// <summary>Ключ в Prefs, под которым лежит выбор игрока.</summary>
    public const string Key = "PG.PlayerOptions";

    private static readonly Dictionary<string, object> quality = [];
    private static readonly Dictionary<string, float> volumes = [];
    private static bool restoring;

    /// <summary>Что игрок поменял на странице Quality: имя поля → значение.</summary>
    public static IReadOnlyDictionary<string, object> Quality => quality;

    /// <summary>Полный экран; null — как в настройках проекта.</summary>
    public static bool? Fullscreen { get; private set; }

    /// <summary>Размер окна в точках; null — как в настройках проекта.</summary>
    public static (int Width, int Height)? Resolution { get; private set; }

    /// <summary>Ждать обновления экрана (VSync); null — как в настройках проекта.</summary>
    public static bool? VSync { get; private set; }

    /// <summary>Качество картинок: 0 — полное, 1 — вдвое меньше, 2 — вчетверо, 3 — в восемь раз. Пока только запоминается.</summary>
    public static int TextureQuality { get; private set; }

    /// <summary>Обычные разрешения: из них движок берёт те, что влезают в экран.</summary>
    public static readonly IReadOnlyList<(int Width, int Height)> Usual =
    [
        (640, 360), (640, 480), (800, 600), (854, 480), (960, 540), (1024, 576), (1024, 768), (1152, 648), (1280, 720), (1280, 800),
        (1280, 1024), (1366, 768), (1440, 900), (1600, 900), (1680, 1050), (1920, 1080), (1920, 1200), (2560, 1080), (2560, 1440),
        (2560, 1600), (3440, 1440), (3840, 2160),
    ];

    /// <summary>Разрешения экрана, которые можно выбрать. Заполняет движок.</summary>
    public static IReadOnlyList<(int Width, int Height)> Resolutions { get; set; } = Usual;

    /// <summary>Поменялась картинка (Quality).</summary>
    public static event Action? QualityChanged;

    /// <summary>Поменялось окно: полный экран, размер, VSync.</summary>
    public static event Action? ScreenChanged;

    public static void SetQuality(string field, object value)
    {
        quality[field] = value;
        Changed(QualityChanged);
    }

    public static void SetShadows(string level) => SetQuality("Shadows", level);

    public static void SetShadowDistance(float metres) => SetQuality("ShadowDistance", Math.Clamp(metres, 10, 2000));

    /// <summary>Подробность моделей и дальность LOD: 0.1 — грубо, 1 — как задумано, 4 — очень подробно.</summary>
    public static void SetDetail(float detail) => SetQuality("Detail", Math.Clamp(detail, .1f, 4));

    /// <summary>Какой частью экрана рисовать: 1 — целиком; меньше — достраивает FSR.</summary>
    public static void SetRenderScale(float scale)
    {
        string mode = scale >= .99f ? "Off" : scale >= .66f ? "Quality" : scale >= .58f ? "Balanced" : "Performance";
        SetQuality("Upscaling", mode);
    }

    /// <summary>Тяжёлая обработка картинки — общий выключатель: выключена — нет отражений и лучей в тумане, их уровни помнятся.</summary>
    public static void SetPostProcessing(bool on) => SetQuality("PostProcessing", on);

    /// <summary>Отражения: 0 — нет, 1 — низкие, 2 — средние (вдвое меньше точек), 3 — высокие. Выше, чем просит сцена, не будет.</summary>
    public static void SetReflections(int level)
    {
        quality["Reflections"] = level > 0;
        quality["ReflectionLevel"] = level switch { <= 1 => "Low", 2 => "Half", _ => "Full" };
        Changed(QualityChanged);
    }

    /// <summary>Густота травы: 0 — нет, 1 — редкая, 2 — средняя, 3 — как задумано в сцене.</summary>
    public static void SetGrass(int level) => SetQuality("Grass", level switch { <= 0 => 0f, 1 => .35f, 2 => .65f, _ => 1f });

    /// <summary>Вода: 0 — гладкая, 1 — рябь от тех, кто в воде, 2 — ещё брызги и пузыри.</summary>
    public static void SetWater(int level) => SetQuality("Water", level switch { <= 0 => "Low", 1 => "Medium", _ => "High" });

    /// <summary>Туман: 0 — без лучей света в тумане, 1 — лучи грубее, 2 — лучи полностью. Сам туман сцены остаётся.</summary>
    public static void SetFog(int level) => SetQuality("FogRays", level switch { <= 0 => "Off", 1 => "Low", _ => "High" });

    /// <summary>Освещение Plasma: 0 — крупные ячейки света (быстро), 1 — средние, 2 — как задумано в сцене.</summary>
    public static void SetLighting(int level) => SetQuality("PlasmaDetail", level switch { <= 0 => "Low", 1 => "Medium", _ => "High" });

    public static void SetFullscreen(bool on)
    {
        Fullscreen = on;
        Changed(ScreenChanged);
    }

    public static void SetResolution(int width, int height)
    {
        Resolution = (width, height);
        Changed(ScreenChanged);
    }

    public static void SetVSync(bool on)
    {
        VSync = on;
        Changed(ScreenChanged);
    }

    public static void SetTextureQuality(int level)
    {
        TextureQuality = Math.Clamp(level, 0, 3);
        Remember();
    }

    /// <summary>Громкость группы микшера от 0 до 1 ("Master" — всё сразу); запоминается между запусками.</summary>
    public static void SetVolume(string group, float volume)
    {
        volumes[group] = Math.Clamp(volume, 0, 1);
        Audio.SetVolume(group, volumes[group]);
        Remember();
    }

    /// <summary>Что игрок выбрал для громкости группы; null — не трогал.</summary>
    public static float? Volume(string group) => volumes.TryGetValue(group, out var volume) ? volume : null;

    /// <summary>Громкость группы микшера в децибелах, как у слайдеров громкости в Unity: 0 — полная, −60 и ниже — тишина.</summary>
    public static void SetVolumeDecibels(string group, float decibels)
    {
        float volume = decibels <= -59.9f ? 0 : MathF.Pow(10, decibels / 20);
        SetVolume(group, volume);
    }

    /// <summary>
    /// Каким экран уже есть, без «поменялось»: окно Game редактора не развёрнуто и рисует картинку такого размера.
    /// Меню настроек покажет правду, а не «Полный экран» и самое большое разрешение.
    /// </summary>
    /// <summary>Окно само сменило режим (Alt+Enter): меню показывает правду, «поменялось» не звучит.</summary>
    public static void Know(bool fullscreen) => Fullscreen = fullscreen;

    public static void Assume(bool? fullscreen, (int Width, int Height)? resolution)
    {
        Fullscreen ??= fullscreen;
        Resolution ??= resolution;
    }

    /// <summary>Забыть выбор игрока: новый запуск игры в редакторе начинается с настроек проекта.</summary>
    public static void Reset()
    {
        quality.Clear();
        volumes.Clear();
        (Fullscreen, Resolution, VSync, TextureQuality) = (null, null, null, 0);
    }

    /// <summary>Вернуть выбор игрока из прошлого запуска (Prefs уже открыты). Испорченная запись — как будто её нет.</summary>
    public static void Restore()
    {
        string text = Prefs.GetString(Key);
        if (text.Length == 0) return;
        Saved? saved;
        try
        {
            saved = JsonSerializer.Deserialize<Saved>(text);
        }
        catch (JsonException)
        {
            return;
        }
        if (saved is null) return;
        restoring = true;
        try
        {
            foreach (var (field, value) in saved.Quality ?? [])
                if (Plain(value) is { } plain) quality[field] = plain;
            (Fullscreen, VSync, TextureQuality) = (saved.Fullscreen, saved.VSync, Math.Clamp(saved.TextureQuality, 0, 3));
            Resolution = saved.Resolution is [var width, var height] ? (width, height) : null;
            foreach (var (group, volume) in saved.Volumes ?? [])
                SetVolume(group, volume);
        }
        finally
        {
            restoring = false;
        }
        QualityChanged?.Invoke();
        ScreenChanged?.Invoke();
    }

    /// <summary>Сообщить о перемене и записать выбор игрока на диск.</summary>
    private static void Changed(Action? changed)
    {
        changed?.Invoke();
        Remember();
    }

    private static void Remember()
    {
        if (restoring) return;
        var saved = new Saved(quality.ToDictionary(pair => pair.Key, pair => JsonSerializer.SerializeToElement(pair.Value)), Fullscreen,
            Resolution is { } size ? [size.Width, size.Height] : null, VSync, TextureQuality, new Dictionary<string, float>(volumes));
        Prefs.SetString(Key, JsonSerializer.Serialize(saved));
    }

    /// <summary>Значение из записи — таким, каким его кладут setters: текст, да/нет, число float.</summary>
    private static object? Plain(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number => value.GetSingle(),
        _ => null,
    };

    /// <summary>Выбор игрока на диске.</summary>
    private sealed record Saved(Dictionary<string, JsonElement>? Quality, bool? Fullscreen, int[]? Resolution, bool? VSync, int TextureQuality,
        Dictionary<string, float>? Volumes);

    internal static void AddTo(GameCode code)
    {
        const string Name = "Settings";
        foreach (var group in new[] { "Master", "Music", "Effects", "Voice", "Environment", "UI" })
        {
            code.AddCall(Name, $"{group}Volume", "float", (_, a) => SetVolume(group, a.Float));
            code.AddCall(Name, $"{group}VolumeDecibels", "float", (_, a) => SetVolumeDecibels(group, a.Float));
        }
        code.AddCall(Name, "Shadows", "str", static (_, a) => SetShadows(a.Text));
        code.AddCall(Name, "ShadowLevel", "int", static (_, a) => SetShadows(a.Int switch { <= 0 => "Off", 1 => "Low", _ => "High" }));
        code.AddCall(Name, "ShadowDistance", "float", static (_, a) => SetShadowDistance(a.Float));
        code.AddCall(Name, "ShadowDistanceLevel", "int", static (_, a) => SetShadowDistance(a.Int switch { <= 0 => 25, 1 => 50, 2 => 100, _ => 150 }));
        code.AddCall(Name, "Detail", "float", static (_, a) => SetDetail(a.Float));
        code.AddCall(Name, "RenderScale", "float", static (_, a) => SetRenderScale(a.Float));
        code.AddCall(Name, "PostProcessing", "bool", static (_, a) => SetPostProcessing(a.Bool || a.Float > .5f));
        code.AddCall(Name, "ReflectionLevel", "int", static (_, a) => SetReflections(a.Int));
        code.AddCall(Name, "GrassLevel", "int", static (_, a) => SetGrass(a.Int));
        code.AddCall(Name, "WaterLevel", "int", static (_, a) => SetWater(a.Int));
        code.AddCall(Name, "FogLevel", "int", static (_, a) => SetFog(a.Int));
        code.AddCall(Name, "LightingLevel", "int", static (_, a) => SetLighting(a.Int));
        code.AddCall(Name, "VSync", "bool", static (_, a) => SetVSync(a.Bool || a.Float > .5f));
        code.AddCall(Name, "Fullscreen", "bool", static (_, a) => SetFullscreen(a.Bool || a.Float > .5f));
        code.AddCall(Name, "TextureQuality", "int", static (_, a) => SetTextureQuality(a.Int));
        code.AddCall(Name, "ScreenMode", "int", static (_, a) => SetFullscreen(a.Int == 0));
        code.AddCall(Name, "Resolution", "int", static (_, a) =>
        {
            if (a.Int >= 0 && a.Int < Resolutions.Count) SetResolution(Resolutions[a.Int].Width, Resolutions[a.Int].Height);
        });
    }
}
