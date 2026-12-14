using System.Numerics;
using PG.Core;

namespace PG.Sounds;

/// <summary>Уши: где они, где право и как быстро движутся.</summary>
internal readonly record struct Ears(Vector3 Position, Vector3 Right, Vector3 Velocity);

/// <summary>Один звук, который играет или готов играть.</summary>
internal sealed unsafe class Voice : IDisposable
{
    private const long Long = 200_000, LongWave = 1_500_000;     // байт: такие читаются с диска по ходу, а не целиком

    private readonly int number;

    private Voice(int number) => this.number = number;

    public float Volume = 1, Pitch = 1, Near = 1, Far = 30, Doppler;
    public bool Loop, Spatial;
    public AudioRolloff Rolloff;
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
        long size = GameFiles.Size(path);
        bool wave = path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase);
        int made = GameFiles.IsPacked(path) ? FromPack(path, bus) : Native.pg_voice_add(path, bus, size > (wave ? LongWave : Long) ? 1 : 0);
        if (made < 0) return null;
        var (start, end) = SoundMeta.Loop(path);
        if (start > 0 || end > 0) Native.pg_voice_loop(made, start, end);
        return new Voice(made);
    }

    private static readonly HashSet<string> given = [];

    /// <summary>Игра открыла колонки заново: всё, что было в их памяти, пропало.</summary>
    public static void Forget() => given.Clear();

    private static int FromPack(string path, int bus)
    {
        if (!given.Contains(path))
        {
            var data = GameFiles.ReadAllBytes(path);
            fixed (byte* at = data)
                if (Native.pg_sound_memory(path, at, data.Length) == 0) return -1;
            given.Add(path);
        }
        return Native.pg_voice_add(path, bus, 2);
    }

    /// <summary>Своя петля вместо той, что в паспорте файла.</summary>
    public void LoopAt(float start, float end) => Native.pg_voice_loop(number, start, end);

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

    private const float SoundSpeed = 343, Sides = .75f, WallLoss = .35f;

    /// <summary>Как слабеет вдали: до Near — полная громкость, за Far — тишина.</summary>
    internal static float Distance(float distance, float near, float far, AudioRolloff rolloff)
    {
        near = Math.Max(0, near);
        far = Math.Max(near + .01f, far);
        if (distance <= near) return 1;
        if (distance >= far) return 0;
        float left = (far - distance) / (far - near);
        return rolloff switch
        {
            AudioRolloff.Linear => left,
            // как в жизни: вдвое дальше — вдвое тише; последняя четверть пути плавно уходит в тишину
            AudioRolloff.Realistic => Math.Max(near, .1f) / distance * Math.Min(1, left * 4),
            _ => left * left,
        };
    }

    /// <summary>Насколько он уже «где-то там»: вплотную звук вокруг нас, дальше Near — с одной стороны.</summary>
    internal static float Aside(float distance, float near)
    {
        float t = Math.Clamp(distance / Math.Max(1, near), 0, 1);
        return t * t * (3 - 2 * t);
    }

    public void Update(in Ears ears, float delta)
    {
        if (Fade != FadeTo)
            Fade = FadeTime <= 0 ? FadeTo : Fade < FadeTo ? Math.Min(FadeTo, Fade + delta / FadeTime) : Math.Max(FadeTo, Fade - delta / FadeTime);
        var way = Position - ears.Position;
        float distance = way.Length(), aside = Spatial ? Aside(distance, Near) : 0, open = 1 - (1 - Open) * aside;
        Loudness = Volume * Fade * (Spatial ? Distance(distance, Near, Far, Rolloff) : 1) * (1 - WallLoss * (1 - open));
        // громкость в ушах: сумма всегда одна и та же, куда ни повернись
        float pan = distance > .01f ? Vector3.Dot(way / distance, ears.Right) * aside * Sides : 0;
        var (right, left) = MathF.SinCos((pan + 1) * MathF.PI / 4);
        var d = new Native.VoiceDesc { Left = Loudness * left * MathF.Sqrt(2), Right = Loudness * right * MathF.Sqrt(2), Mono = aside, Pitch = Pitch * Shift(way, distance, ears), Open = open, Loop = Loop ? 1 : 0 };
        Native.pg_voice_set(number, &d);
    }

    /// <summary>Доплер: летит к нам — тон выше, от нас — ниже.</summary>
    private float Shift(Vector3 way, float distance, in Ears ears)
    {
        if (Doppler <= 0 || distance < .01f) return 1;
        float closing = Vector3.Dot(ears.Velocity - Velocity, way / distance) * Doppler;
        return Math.Clamp(SoundSpeed / Math.Max(50, SoundSpeed - closing), .5f, 2);
    }

    public void Dispose() => Native.pg_voice_remove(number);
}
