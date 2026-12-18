using System.Numerics;
using System.Text.Json;

namespace PG.Core.Timeline;

/// <summary>
/// Кусок дорожки: с какой секунды и сколько длится. BlendIn и BlendOut — плавное появление и уход; перекрытие с соседом смешивает их само.
/// BlendInCurve и BlendOutCurve — по какой кривой растёт и падает вес клипа: пусто или Auto — плавно (на перекрытии веса двух
/// клипов в сумме дают единицу), иначе имя кривой из <see cref="Easing"/> (Linear, OutCubic…).
/// </summary>
public abstract record TimelineItem(float Start, float Length)
{
    public float End => Start + Length;
    public float BlendIn { get; init; }
    public float BlendOut { get; init; }
    public string BlendInCurve { get; init; } = "";
    public string BlendOutCurve { get; init; } = "";

    internal static (float Start, float Length, float In, float Out) Times(ComponentReader c) =>
        (Math.Max(0, c.Float("start", 0)), Math.Max(.001f, c.Float("length", 1)), Math.Max(0, c.Float("blendIn", 0)), Math.Max(0, c.Float("blendOut", 0)));
}

/// <summary>Клип анимации. Offset — с какой секунды клипа начать, Speed — скорость, Loop — повторять, если клип короче куска.</summary>
public sealed record AnimationItem(float Start, float Length, string Clip, float Offset, float Speed, bool Loop) : TimelineItem(Start, Length);

/// <summary>Звук: Volume, Offset — с какой секунды файла, Group — группа микшера; Spatial — звучит из объекта дорожки.</summary>
public sealed record AudioItem(float Start, float Length, string Sound, float Offset, float Volume, string Group, bool Spatial) : TimelineItem(Start, Length);

/// <summary>Реплика: Speaker — кто говорит, Text — что (или ключ перевода, если он есть в таблице).</summary>
public sealed record TextItem(float Start, float Length, string Speaker, string Text) : TimelineItem(Start, Length);

/// <summary>Частицы или VFX идут, пока идёт кусок. Burst — сколько выпустить разом в начале; Event — событие VFX в начале.</summary>
public sealed record EffectItem(float Start, float Length, int Burst, string Event, IReadOnlyDictionary<string, Vector4> Values) : TimelineItem(Start, Length);

/// <summary>Точка Tween: что задано, то и меняется. Rotation — в градусах, как в «Свойствах».</summary>
public sealed record TweenPoint(Vector3? Position, Vector3? Rotation, Vector3? Scale)
{
    public static TweenPoint? Read(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Object) return null;
        var c = new ComponentReader(json);
        Vector3? V(string name) => json.TryGetProperty(name, out _) ? c.Vector(name, Vector3.Zero) : null;
        return new TweenPoint(V("position"), V("rotation"), V("scale"));
    }
}

/// <summary>Перемещение: от From (нет — откуда объект был в начале куска) к To или к объекту ToObject. Relative — To прибавляется к началу.</summary>
public sealed record TweenItem(float Start, float Length, string Ease, TweenPoint? From, TweenPoint? To, string ToObject, bool Relative) : TimelineItem(Start, Length);

/// <summary>Кусок, пока который объект включён.</summary>
public sealed record ActiveItem(float Start, float Length) : TimelineItem(Start, Length);

/// <summary>
/// Вложенный Timeline: пока идёт кусок, проигрывается другой Timeline. Timeline — его файл; пусто — тот, что стоит
/// в Director объекта дорожки. Offset — с какой секунды вложенного начать.
/// </summary>
public sealed record SubTimelineItem(float Start, float Length, string Timeline, float Offset) : TimelineItem(Start, Length);

/// <summary>Ключ: значение в эту секунду; Ease — как идти к следующему ключу (Smooth — плавная кривая через соседей).</summary>
public sealed record Key(float Time, Vector3 Value, string Ease);

/// <summary>Сигнал: в эту секунду вызвать метод Method у объекта Target (как событие в «Свойствах»), с Argument.</summary>
public sealed record Signal(float Time, string Target, string Method, string Argument);

/// <summary>Дорожка. Target — id объекта сцены; Director может подставить другой (Bindings), тогда один Timeline служит разным героям.</summary>
public abstract record TimelineTrack(string Id, string Name, string Target, bool Muted);

public sealed record AnimationTrack(string Id, string Name, string Target, bool Muted, IReadOnlyList<AnimationItem> Items) : TimelineTrack(Id, Name, Target, Muted)
{
    /// <summary>Поверх другой анимации (как Override Track в Unity): только кости Mask и их дети, с силой Weight.</summary>
    public bool Override { get; init; }

    public IReadOnlyList<string> Mask { get; init; } = [];

    public float Weight { get; init; } = 1;
}
public sealed record AudioTrack(string Id, string Name, string Target, bool Muted, IReadOnlyList<AudioItem> Items) : TimelineTrack(Id, Name, Target, Muted);

/// <summary>Element — куда писать текст (селектор интерфейса, например «#subtitle»); пусто — встроенные субтитры внизу экрана.</summary>
public sealed record TextTrack(string Id, string Name, string Target, bool Muted, string Element, IReadOnlyList<TextItem> Items) : TimelineTrack(Id, Name, Target, Muted);

/// <summary>Kind — Particles или Vfx.</summary>
public sealed record EffectTrack(string Id, string Name, string Target, bool Muted, string Kind, IReadOnlyList<EffectItem> Items) : TimelineTrack(Id, Name, Target, Muted);
public sealed record TweenTrack(string Id, string Name, string Target, bool Muted, IReadOnlyList<TweenItem> Items) : TimelineTrack(Id, Name, Target, Muted);
public sealed record ActivationTrack(string Id, string Name, string Target, bool Muted, IReadOnlyList<ActiveItem> Items) : TimelineTrack(Id, Name, Target, Muted);

/// <summary>Дорожка камеры: пока идёт клип, снимает её виртуальная камера (или управляющий), какая бы ни была у неё важность.</summary>
public sealed record CameraTrack(string Id, string Name, string Target, bool Muted, IReadOnlyList<ActiveItem> Items) : TimelineTrack(Id, Name, Target, Muted);

/// <summary>
/// Дорожка вложенных Timeline (в файле — вид «Timeline»): её клипы проигрывают другие Timeline внутри этого.
/// Дорожки вложенного без своего объекта играют на объекте этой дорожки.
/// </summary>
public sealed record SubTimelineTrack(string Id, string Name, string Target, bool Muted, IReadOnlyList<SubTimelineItem> Items) : TimelineTrack(Id, Name, Target, Muted);

/// <summary>Любое поле: Field — «Компонент.Поле», например «Light.Intensity», «Material.Color», «Health.Value».</summary>
public sealed record PropertyTrack(string Id, string Name, string Target, bool Muted, string Field, IReadOnlyList<Key> Keys) : TimelineTrack(Id, Name, Target, Muted);
public sealed record SignalTrack(string Id, string Name, string Target, bool Muted, IReadOnlyList<Signal> Signals) : TimelineTrack(Id, Name, Target, Muted);

/// <summary>Файл .pgtimeline: длина и дорожки. Формат — docs/TIMELINE.md.</summary>
public sealed record TimelineFile(float Length, IReadOnlyList<TimelineTrack> Tracks)
{
    public const int Format = 1;

    public static readonly TimelineFile Empty = new(1, []);

    public static TimelineFile Read(string text)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            return Read(doc.RootElement);
        }
        catch (JsonException)
        {
            return Empty;
        }
    }

    public static TimelineFile Read(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return Empty;
        var c = new ComponentReader(root);
        var tracks = Each(c.Json("tracks")).Select(TrackReader.Read).OfType<TimelineTrack>().ToList();
        float length = c.Float("length", 0);
        if (length <= 0) length = Math.Max(1, tracks.Select(TrackReader.EndOf).DefaultIfEmpty(1).Max());
        return new TimelineFile(length, tracks);
    }

    internal static IEnumerable<JsonElement> Each(JsonElement list) => list.ValueKind == JsonValueKind.Array ? list.EnumerateArray().ToArray() : [];
}
