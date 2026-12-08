namespace PG.Sounds;

/// <summary>Просто послушать один файл: для редактора.</summary>
public sealed class ListenOnce(bool silent) : IDisposable
{
    private AudioDevice? device;
    private Voice? voice;

    public bool Playing => voice is not null;

    /// <summary>loop — петля в секундах: играть по кругу; null — один раз.</summary>
    public void Play(string path, float from, (float Start, float End)? loop = null)
    {
        Stop();
        device ??= new AudioDevice(silent);
        if (!File.Exists(path) || Voice.Open_(path, 0) is not { } made) return;
        voice = made;
        voice.Loop = loop is not null;
        if (loop is { } l) voice.LoopAt(l.Start, l.End);
        voice.Update(new Ears(default, System.Numerics.Vector3.UnitX, default), 0);
        voice.Seek(from);
        voice.Play();
    }

    public void Stop()
    {
        voice?.Dispose();
        voice = null;
    }

    /// <summary>На какой секунде; null — ничего не играет. Доиграл — минус один.</summary>
    public float? Step(float delta)
    {
        if (voice is null) return null;
        device!.Advance(delta);
        if (!voice.Ended) return voice.Time;
        Stop();
        return -1;
    }

    public void Dispose() => device?.Dispose();
}
