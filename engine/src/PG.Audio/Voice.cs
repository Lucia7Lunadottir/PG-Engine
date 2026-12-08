using System.Numerics;

namespace PG.Sounds;

/// <summary>Один звук, который играет или готов играть.</summary>
internal sealed unsafe class Voice : IDisposable
{
    private const long Long = 200_000, LongWave = 1_500_000;     // байт: такие читаются с диска по ходу, а не целиком

    private readonly int number;

    private Voice(int number) => this.number = number;

    public float Volume = 1, Pitch = 1, Near = 1, Far = 30, Doppler;
    public bool Loop, Spatial, Linear;
    public Vector3 Position, Velocity;

    /// <summary>1 — слышно чисто, 0 — за глухой стеной.</summary>
    public float Open = 1;

    /// <summary>Плавное появление и уход: громкость сейчас, к какой идёт, за сколько секунд.</summary>
    public float Fade = 1, FadeTo = 1, FadeTime;

    /// <summary>Как громко его слышно на самом деле.</summary>
    public float Loudness { get; private set; }

    public bool Wanted { get; private set; }

    public static Voice? Open_(string path, int bus)
    {
        long size = new FileInfo(path).Length;
        bool wave = path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase);
        int made = Native.pg_voice_add(path, bus, size > (wave ? LongWave : Long) ? 1 : 0);
        return made < 0 ? null : new Voice(made);
    }

    public void Play()
    {
        if (Ended) Native.pg_voice_seek(number, 0);
        Wanted = true;
        Native.pg_voice_play(number, 1);
    }

    public void Pause()
    {
        Wanted = false;
        Native.pg_voice_play(number, 0);
    }

    public void Stop()
    {
        Pause();
        Native.pg_voice_seek(number, 0);
    }

    /// <summary>Замереть вместе с игрой, не забыв, что играл.</summary>
    public void Hold(bool on)
    {
        if (Wanted) Native.pg_voice_play(number, on ? 0 : 1);
    }

    public void Seek(float seconds) => Native.pg_voice_seek(number, Math.Max(0, seconds));

    public bool Ended => Native.pg_voice_state(number) == 2;

    public bool Playing => Wanted && Native.pg_voice_state(number) == 1;

    public float Time
    {
        get
        {
            float length;
            return Native.pg_voice_time(number, &length);
        }
    }

    /// <summary>Как слабеет вдали: до Near — полная громкость, за Far — тишина.</summary>
    internal static float Distance(float distance, float near, float far, bool linear)
    {
        near = Math.Max(.01f, near);
        far = Math.Max(near + .01f, far);
        if (distance <= near) return 1;
        if (distance >= far) return 0;
        float left = (far - distance) / (far - near);
        // обратная зависимость, как в жизни; последняя четверть пути плавно уходит в тишину
        return linear ? left : near / distance * Math.Min(1, left * 4);
    }

    public void Update(Vector3 listener, float delta)
    {
        if (Fade != FadeTo) Fade = FadeTime <= 0 ? FadeTo : Fade < FadeTo ? Math.Min(FadeTo, Fade + delta / FadeTime) : Math.Max(FadeTo, Fade - delta / FadeTime);
        Loudness = Volume * Fade * (Spatial ? Distance(Vector3.Distance(Position, listener), Near, Far, Linear) : 1) * (1 - .5f * (1 - Open));
        var d = new Native.VoiceDesc { Volume = Loudness, Pitch = Pitch, Open = Open, Doppler = Doppler, Loop = Loop ? 1 : 0, Spatial = Spatial ? 1 : 0, Position = Position, Velocity = Velocity };
        Native.pg_voice_set(number, &d);
    }

    public void Dispose() => Native.pg_voice_remove(number);
}
