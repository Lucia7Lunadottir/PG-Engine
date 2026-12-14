using System.Text.Json.Nodes;
using PG.Core.Timeline;

namespace PG.Editor.Timeline;

/// <summary>
/// Плавные переходы (Blend) клипов для рисования на ленте — те же, что считает игра (PG.Core/Timeline/TimelineMath.cs):
/// свои blendIn и blendOut клипа или перекрытие с соседом, если оно больше.
/// </summary>
public static class TimelineBlends
{
    /// <summary>Переходы каждого клипа дорожки: (появление, уход) в секундах, в порядке клипов файла.</summary>
    public static (double In, double Out)[] Of(JsonObject track)
    {
        if (!TimelineDocument.HasClips(track)) return [];
        var clips = TimelineDocument.Spots(track);
        var found = new (double In, double Out)[clips.Count];
        int[] order = [.. Enumerable.Range(0, clips.Count).OrderBy(i => TimelineDocument.Number(clips[i], "start"))];
        for (int place = 0; place < order.Length; place++)
        {
            var clip = clips[order[place]]!;
            var (start, end) = TimelineDocument.Span(clip);
            double fadeIn = TimelineDocument.Number(clip, "blendIn");
            double fadeOut = TimelineDocument.Number(clip, "blendOut");
            if (place > 0)
            {
                double beforeEnd = TimelineDocument.Span(clips[order[place - 1]]!).End;
                if (beforeEnd > start) fadeIn = Math.Max(fadeIn, Math.Min(beforeEnd, end) - start);
            }
            if (place + 1 < order.Length)
            {
                double afterStart = TimelineDocument.Span(clips[order[place + 1]]!).Start;
                if (afterStart < end) fadeOut = Math.Max(fadeOut, end - Math.Max(afterStart, start));
            }
            found[order[place]] = (fadeIn, fadeOut);
        }
        return found;
    }

    /// <summary>Вес клипа на доле part его перехода (0…1) по его кривой: side — blendInCurve или blendOutCurve.</summary>
    public static float Weight(JsonNode clip, string side, float part) =>
        TimelineMath.Blend(clip[side]?.GetValue<string>() ?? "", part);
}
