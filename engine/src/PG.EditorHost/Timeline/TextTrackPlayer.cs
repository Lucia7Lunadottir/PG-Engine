using PG.Core.Timeline;

namespace PG.EditorHost.Timeline;

/// <summary>
/// Реплики: в элемент интерфейса (Element, например «#subtitle») или во встроенные субтитры внизу экрана.
/// Текст — ключ перевода, если он есть в таблице; иначе пишется как есть. Появляется и гаснет по BlendIn и BlendOut.
/// </summary>
public sealed class TextTrackPlayer(PlayUi ui) : TrackPlayer<TextTrack>
{
    private const float Fade = .15f;           // даже без BlendIn реплика не вспыхивает
    private readonly List<(TextItem Item, float Weight)> now = [];

    protected override void Play(TextTrack track, in TrackFrame frame)
    {
        TimelineMath.Active(track.Items, frame.Time, now);
        if (now.Count == 0)
        {
            Show(track, "", "", 0);
            return;
        }
        var (item, weight) = now.MaxBy(n => n.Weight);
        float soft = Math.Min(Math.Clamp((frame.Time - item.Start) / Fade, 0, 1), Math.Clamp((item.End - frame.Time) / Fade, 0, 1));
        Show(track, Localization.Get(item.Speaker, item.Speaker), Localization.Get(item.Text, item.Text), Math.Min(weight, soft));
    }

    private void Show(TextTrack track, string speaker, string text, float alpha)
    {
        if (track.Element.Length == 0)
        {
            ui.Subtitle(speaker, text, alpha);
            return;
        }
        if (ui.Find(track.Element) is not { } element) return;
        element.Text = speaker.Length > 0 && text.Length > 0 ? $"{speaker}: {text}" : text;
        element.SetStyle("opacity", alpha.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
    }

    protected override void Stop(TextTrack track, string director, string target) => Show(track, "", "", 0);
}
