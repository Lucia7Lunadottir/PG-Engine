using System.Text.Json;
using PG.Core.Timeline;

namespace PG.EditorHost.Timeline;

/// <summary>Сигналы: когда время их проходит, вызывается метод («Door.Open») у объекта, как событие в «Свойствах». Назад — не вызываются.</summary>
public sealed class SignalTrackPlayer(World world) : TrackPlayer<SignalTrack>
{
    protected override void Play(SignalTrack track, in TrackFrame frame)
    {
        if (!frame.Playing) return;
        foreach (var signal in TimelineMath.Crossed(track.Signals, frame.Previous, frame.Time))
        {
            string target = signal.Target.Length > 0 ? signal.Target : frame.Target(track);
            if (signal.Method.Length == 0 || target.Length == 0) continue;
            world.Call(new EventCall(new ObjectLink(target), signal.Method, new EventArgument(Argument(signal.Argument))));
        }
    }

    private static JsonElement Argument(string text) =>
        float.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float n) ? JsonSerializer.SerializeToElement(n)
        : bool.TryParse(text, out bool b) ? JsonSerializer.SerializeToElement(b) : JsonSerializer.SerializeToElement(text);
}
