using System.Numerics;

namespace PG.Sounds;

/// <summary>
/// Звук окна Timeline в редакторе, как в Unity: слышно, пока Timeline играет. Свои колонки, свои голоса; игра для этого не нужна.
/// find — полный путь файла проекта.
/// </summary>
public sealed class PreviewSounds(Func<string, string?> find, bool silent) : ITimedSounds, IDisposable
{
    private readonly List<TimedSound> asked = [];
    private AudioDevice? device;
    private TimedVoices? voices;

    public void Timed(TimedSound sound) => asked.Add(sound);

    /// <summary>Сколько звуков Timeline звучит: для замеров и проверок.</summary>
    public int Playing => voices?.Playing ?? 0;

    /// <summary>Раз в кадр редактора: delta — настоящее время с прошлого кадра.</summary>
    public void Step(float delta)
    {
        if (asked.Count == 0 && voices is not { Any: true }) return;
        device ??= new AudioDevice(silent);
        voices ??= new TimedVoices((clip, _group) => find(clip) is { } path && File.Exists(path) ? Voice.Open_(path, 0) : null);
        voices.Step(asked, new Ears(Vector3.Zero, Vector3.UnitX, default), delta);
        asked.Clear();
        device.Advance(delta);
    }

    public void Dispose() => device?.Dispose();
}
