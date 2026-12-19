using PG.Emitters;
using N = System.Numerics;

namespace PG.Rendering.Views;

/// <summary>
/// Та же формула, что в шейдере PgParticles, для одной частицы — на процессоре. У частиц на видеокарте нет памяти: где
/// частица номер n, видно из времени и настроек. Так у них свои лампы (её 12.12: «общая лампа на видеокарте ужасна»):
/// процессор считает только несколько светящихся частиц, остальные — видеокарта. Меняешь шейдер — меняй и это.
/// </summary>
internal static class GpuParticleMath
{
    public readonly record struct Particle(N.Vector3 Place, N.Vector4 Color, float Size, float Part);

    /// <summary>Частица n сейчас; null — мертва или ещё не родилась. axis — строки 1–3 матрицы источника, trail — его места в прошлом.</summary>
    public static Particle? At(int n, ParticleSettings look, int count, float time, N.Vector3 axisX, N.Vector3 axisY, N.Vector3 axisZ, N.Vector4[] trail)
    {
        float round, born;
        if (look.Rate > 0)
        {
            round = MathF.Floor((time * look.Rate - n) / count);
            born = (round * count + n) / look.Rate;
        }
        else
        {
            round = look.Loop ? MathF.Floor(time / look.Duration) : 0;
            born = round * look.Duration;
        }
        if (round < 0 || (!look.Loop && look.Rate > 0 && born > look.Duration)) return null;
        uint seed = Mix(unchecked((uint)n * 73856093u ^ (uint)(round + 1) * 19349663u));
        float life = look.Life * (1 - look.LifeSpread * Random(ref seed));
        float age = time - born;
        if (age < 0 || age >= life) return null;
        float turn = Random(ref seed) * MathF.Tau, spread = Random(ref seed);
        N.Vector3 start, way;
        float form = look.Shape switch { EmitterShape.Sphere or EmitterShape.Hemisphere => 1, EmitterShape.Box or EmitterShape.Edge => 2, _ => 0 };
        if (form < .5f)
        {
            float lean = look.Angle * MathF.Sqrt(spread);
            start = new N.Vector3(MathF.Cos(turn), 0, MathF.Sin(turn)) * look.Radius * MathF.Sqrt(spread);
            way = new N.Vector3(MathF.Cos(turn) * MathF.Sin(lean), MathF.Cos(lean), MathF.Sin(turn) * MathF.Sin(lean));
        }
        else
        {
            float up = Random(ref seed) * 2 - 1, side = MathF.Sqrt(MathF.Max(1 - up * up, 0));
            way = new N.Vector3(MathF.Cos(turn) * side, up, MathF.Sin(turn) * side);
            start = way * look.Radius * MathF.Pow(spread, .333f);
            if (form > 1.5f)
            {
                float a = Random(ref seed), b = Random(ref seed), c = Random(ref seed);
                start = (new N.Vector3(a, b, c) * 2 - N.Vector3.One) * look.Radius;
                way = N.Vector3.Normalize(N.Vector3.UnitY + way * MathF.Sin(look.Angle));
            }
        }
        float speed = Lerp(look.Speed * (1 - look.SpeedSpread), look.Speed, Random(ref seed));
        float path = look.Drag > .001f ? (1 - MathF.Exp(-look.Drag * age)) / look.Drag : age;
        var local = start + way * speed * path;
        var place = Source(age, look.Life, trail) + axisX * local.X + axisY * local.Y + axisZ * local.Z;
        place.Y -= .5f * look.Gravity * age * age;
        place += look.Wind * age;
        var phase = new N.Vector3(Random(ref seed), Random(ref seed), Random(ref seed)) * MathF.Tau;
        place += (Sin(phase + age * new N.Vector3(2.1f, 1.7f, 2.4f)) - Sin(phase)) * look.Turbulence;
        float part = age / life;
        float size = look.Size * look.Sizes.At(part) * (1 - look.SizeSpread * Random(ref seed));
        return new Particle(place, look.Colors.At(part), size, part);
    }

    private static N.Vector3 Source(float age, float life, N.Vector4[] trail)
    {
        float at = Math.Clamp(age / life, 0, 1) * (trail.Length - 1), low = MathF.Min(MathF.Floor(at), trail.Length - 2);
        var (a, b) = (trail[(int)low], trail[(int)low + 1]);
        return N.Vector3.Lerp(new N.Vector3(a.X, a.Y, a.Z), new N.Vector3(b.X, b.Y, b.Z), at - low);
    }

    private static N.Vector3 Sin(N.Vector3 v) => new(MathF.Sin(v.X), MathF.Sin(v.Y), MathF.Sin(v.Z));

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    private static uint Mix(uint v)
    {
        unchecked
        {
            v = v * 747796405u + 2891336453u;
            v = ((v >> (int)((v >> 28) + 4u)) ^ v) * 277803737u;
            return (v >> 22) ^ v;
        }
    }

    private static float Random(ref uint seed)
    {
        seed = Mix(seed);
        return (seed & 0xffffffu) / 16777215f;
    }
}
