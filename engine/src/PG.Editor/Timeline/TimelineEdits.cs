using System.Text.Json.Nodes;

namespace PG.Editor.Timeline;

/// <summary>
/// Правки окна Timeline: добавить, удалить, сдвинуть, дублировать, разрезать по бегунку, Override-дорожка, порядок дорожек.
/// Каждая — один шаг отмены. Какие поля у нового клипа — <see cref="ClipDefaults"/>.
/// </summary>
public static class TimelineEdits
{
    /// <summary>Ближе к краю клип не режем: вышел бы кусок короче самого короткого клипа.</summary>
    public const double SplitGap = .05;

    /// <summary>Самый короткий клип, секунд.</summary>
    public const double Shortest = .05;

    /// <summary>Новая дорожка вида kind для объекта target (пусто — на объекте самого Director). Возвращает её номер.</summary>
    public static int AddTrack(TimelineDocument doc, string kind, string target = "")
    {
        doc.Remember();
        var track = new JsonObject { ["id"] = TimelineDocument.NewId(), ["type"] = kind, ["name"] = kind };
        if (target.Length > 0 && kind != "Signal") track["target"] = target;
        if (kind == "Property") track["field"] = "Light.Intensity";
        doc.Tracks.Add(track);
        return doc.Tracks.Count - 1;
    }

    /// <summary>Клип, ключ или сигнал на дорожке в эту секунду. Возвращает его номер.</summary>
    public static int AddItem(TimelineDocument doc, int track, double time)
    {
        doc.Remember();
        var spots = TimelineDocument.Spots(doc.Track(track));
        spots.Add(ClipDefaults.New(TimelineDocument.KindOf(doc.Track(track)), TimelineDocument.Rounded(time)));
        return spots.Count - 1;
    }

    /// <summary>Удалить точку дорожки или, если item меньше нуля, всю дорожку.</summary>
    public static void Remove(TimelineDocument doc, int track, int item = -1)
    {
        doc.Remember();
        if (item < 0) doc.Tracks.RemoveAt(track);
        else TimelineDocument.Spots(doc.Track(track)).RemoveAt(item);
    }

    /// <summary>Поле дорожки. Пустой объект — убрать поле target совсем: дорожка играет на объекте Director.</summary>
    public static void SetTrack(TimelineDocument doc, int track, string name, JsonNode? value)
    {
        doc.Remember();
        bool noTarget = name == "target" && (value is null || value.ToString().Length == 0);
        if (noTarget) doc.Track(track).Remove("target");
        else doc.Track(track)[name] = value;
    }

    /// <summary>Поле клипа, ключа или сигнала.</summary>
    public static void SetItem(TimelineDocument doc, int track, int item, string name, JsonNode? value)
    {
        doc.Remember();
        TimelineDocument.Spots(doc.Track(track))[item]![name] = value;
    }

    /// <summary>Сдвинуть или растянуть (null — не менять). Шаг отмены запоминают раньше: пока клип тянут мышью — один на всё движение.</summary>
    public static void Place(TimelineDocument doc, int track, int item, double? start = null, double? length = null)
    {
        var spot = TimelineDocument.Spots(doc.Track(track))[item]!;
        string key = spot["time"] is not null ? "time" : "start";
        if (start is { } from) spot[key] = TimelineDocument.Rounded(Math.Max(0, from));
        if (length is { } lasts && key == "start") spot["length"] = TimelineDocument.Rounded(Math.Max(Shortest, lasts));
    }

    /// <summary>Копия клипа сразу за ним (ключа или сигнала — на полсекунды позже). Возвращает номер копии.</summary>
    public static int DuplicateItem(TimelineDocument doc, int track, int item)
    {
        doc.Remember();
        var spots = TimelineDocument.Spots(doc.Track(track));
        var copy = spots[item]!.DeepClone();
        var (start, end) = TimelineDocument.Span(copy);
        if (copy["start"] is not null) copy["start"] = TimelineDocument.Rounded(end);
        else copy["time"] = TimelineDocument.Rounded(start + .5);
        spots.Add(copy);
        return spots.Count - 1;
    }

    /// <summary>Бегунок стоит внутри клипа, не у самого края: резать можно.</summary>
    public static bool CanSplit(TimelineDocument doc, int track, int item, double time)
    {
        if (track < 0 || track >= doc.Tracks.Count || !TimelineDocument.HasClips(doc.Track(track))) return false;
        var spots = TimelineDocument.Spots(doc.Track(track));
        if (item < 0 || item >= spots.Count) return false;
        var (start, end) = TimelineDocument.Span(spots[item]!);
        return start + SplitGap < time && time < end - SplitGap;
    }

    /// <summary>
    /// Разрезать клип по бегунку: левая часть кончается здесь, правая начинается. У анимации и звука правая продолжает
    /// с того же места файла (offset). Возвращает номер правой части или −1, если резать негде.
    /// </summary>
    public static int SplitItem(TimelineDocument doc, int track, int item, double time)
    {
        if (!CanSplit(doc, track, item, time)) return -1;
        doc.Remember();
        var spots = TimelineDocument.Spots(doc.Track(track));
        var left = spots[item]!;
        var right = left.DeepClone();
        double cut = TimelineDocument.Rounded(time - TimelineDocument.Number(left, "start"));
        right["start"] = TimelineDocument.Rounded(time);
        right["length"] = TimelineDocument.Rounded(TimelineDocument.Number(left, "length") - cut);
        left["length"] = cut;
        if (right["offset"] is not null)
        {
            double speed = Math.Abs(TimelineDocument.Number(right, "speed", 1));
            right["offset"] = TimelineDocument.Rounded(TimelineDocument.Number(right, "offset") + cut * (speed > 0 ? speed : 1));
        }
        left.AsObject().Remove("blendOut");             // плавность была на краях целого клипа: на месте разреза её нет
        right.AsObject().Remove("blendIn");
        spots.Add(right);
        return spots.Count - 1;
    }

    /// <summary>Копия дорожки со всеми клипами — сразу под ней. Возвращает её номер.</summary>
    public static int DuplicateTrack(TimelineDocument doc, int track)
    {
        doc.Remember();
        var copy = doc.Track(track).DeepClone();
        copy["id"] = TimelineDocument.NewId();
        doc.Tracks.Insert(track + 1, copy);
        return track + 1;
    }

    /// <summary>Дорожку выше (step = −1) или ниже (+1). Возвращает её новый номер.</summary>
    public static int MoveTrack(TimelineDocument doc, int track, int step)
    {
        int target = track + step;
        if (target < 0 || target >= doc.Tracks.Count) return track;
        doc.Remember();
        var moved = doc.Tracks[track];
        doc.Tracks.RemoveAt(track);
        doc.Tracks.Insert(target, moved);
        return target;
    }

    /// <summary>Override-дорожка под дорожкой Animation: тот же объект, анимация поверх основной. Возвращает её номер.</summary>
    public static int AddOverride(TimelineDocument doc, int track)
    {
        doc.Remember();
        var over = new JsonObject { ["id"] = TimelineDocument.NewId(), ["type"] = "Animation", ["name"] = "Override", ["override"] = true };
        if (doc.Track(track)["target"] is { } target) over["target"] = target.DeepClone();
        doc.Tracks.Insert(track + 1, over);
        return track + 1;
    }
}
