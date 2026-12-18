using System.Numerics;
using System.Runtime.InteropServices;

namespace PG.Emitters;

/// <summary>Во что ударилась частица. way — путь за кадр; null — ни во что.</summary>
public delegate (Vector3 Point, Vector3 Normal)? ParticleHit(Vector3 from, Vector3 way);

/// <summary>Одна частица так, как её рисует видеокарта.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct ParticleRows
{
    public Vector3 Place;
    public float Size;
    public Vector4 Color;

    /// <summary>Кадр картинки: сдвиг и размер.</summary>
    public Vector4 Frame;

    /// <summary>Куда вытянута и насколько; W — поворот.</summary>
    public Vector4 Way;
}

/// <summary>
/// Источник частиц: рождает, двигает, убирает. Без графики. Когда частиц много, их двигают несколько ядер.
/// </summary>
public sealed class Emitter
{
    public const int TrailPoints = 12;
    private const int Portion = 1024, MostHits = 400;
    private const float LongestStep = .1f, Warm = 1f / 30;

    private struct One
    {
        public Vector3 Place, Velocity;
        public float Age, Life, Size, Turn, Spin;
        public float TrailWait;

        /// <summary>Своё число частицы от 0 до 1: светит ли она (доля LightRatio). Не меняется всю её жизнь.</summary>
        public float Pick;

        /// <summary>Поверхность впереди: куда смотрит и где; нулевая — пусто.</summary>
        public Vector3 Wall, WallPoint;
    }

    private readonly ParticleSettings s;
    private readonly Random random;
    private readonly List<(Vector3 Place, Vector3 Velocity)> dead = [];
    private One[] all = new One[64];
    private Vector3[] trail = [];
    private float time, owed;
    private bool started;
    private Matrix4x4 last = Matrix4x4.Identity;
    private int turnOfHits, bursts;
    private uint born;              // сколько родилось: из номера — своё число частицы (Pick), общий random не трогаем

    public Emitter(ParticleSettings settings, int seed = 0)
    {
        s = settings;
        random = seed == 0 ? new Random() : new Random(seed);
        if (s.Trails) trail = new Vector3[all.Length * TrailPoints];
    }

    public int Count { get; private set; }

    /// <summary>Shape = Mesh: откуда брать точки. Нет — частицы рождаются в середине источника.</summary>
    public IEmitSurface? Surface { get; set; }

    /// <summary>Рождает ли новых. Старые всё равно долетят.</summary>
    public bool Playing { get; private set; } = true;

    /// <summary>Отыграл до конца: никого нет и не будет.</summary>
    public bool Over => Count == 0 && (!Playing || !s.Loop && time > s.Delay + (s.Burst > 0 ? 0 : s.Duration));

    public int TrailCount => s.Trails ? Count * (TrailPoints - 1) : 0;

    /// <summary>Кто исчез в этом кадре: там появятся другие.</summary>
    public IReadOnlyList<(Vector3 Place, Vector3 Velocity)> Dead => dead;

    public void Play()
    {
        (Playing, time, owed, bursts) = (true, 0, 0, 0);
    }

    public void Stop() => Playing = false;

    /// <summary>Начать сначала, будто только что появился.</summary>
    public void Restart()
    {
        (Count, started) = (0, false);
        Play();
    }

    // --- рождение --------------------------------------------------------------------------------
    /// <summary>Выпустить сейчас, где стоит источник.</summary>
    public void Emit(int count)
    {
        for (int i = 0; i < count; i++) Born(last, 0);
    }

    /// <summary>Выпустить в этом месте мира: искры там, где исчезла другая частица.</summary>
    public void Emit(int count, Vector3 place)
    {
        var at = last;
        at.Translation = place;
        for (int i = 0; i < count; i++) Born(at, 0);
    }

    private void Born(in Matrix4x4 at, float age)
    {
        if (Count >= s.Max) return;
        if (Count == all.Length) Grow();
        var (place, way) = Start();
        float speed = s.Speed * (1 - s.SpeedSpread * random.NextSingle());
        var velocity = way * speed;
        if (!s.Local)
            (place, velocity) = (Vector3.Transform(place, at), Vector3.TransformNormal(velocity, at));
        if (s.Flat) Flatten(ref place, ref velocity, at);
        int n = Count++;
        all[n] = new One
        {
            Place = place + velocity * age,
            Velocity = velocity,
            Age = age,
            Life = s.Life * (1 - s.LifeSpread * random.NextSingle()),
            Size = s.Size * (1 - s.SizeSpread * random.NextSingle()),
            Turn = s.RandomTurn ? random.NextSingle() * MathF.Tau : 0,
            Spin = random.Next(2) == 0 ? 1 : -1,
            Pick = Mix(born++),
        };
        if (s.Trails) trail.AsSpan(n * TrailPoints, TrailPoints).Fill(all[n].Place);
    }

    /// <summary>
    /// 2D: в плоскость источника. Скорость, смотревшая в глубину (конус вдоль Z), поворачивается в плоскость, а не
    /// пропадает: из конуса «вперёд» получается веер вверх.
    /// </summary>
    private void Flatten(ref Vector3 place, ref Vector3 velocity, in Matrix4x4 at)
    {
        place.Z = (s.Local ? 0 : at.Translation.Z) + s.Depth;
        var flat = new Vector2(velocity.X, velocity.Y);
        float speed = velocity.Length();
        if (flat.LengthSquared() < speed * speed * .25f) flat = new Vector2(velocity.X, MathF.Abs(velocity.Z) + MathF.Abs(velocity.Y));
        velocity = flat.LengthSquared() > 1e-10f ? new Vector3(Vector2.Normalize(flat) * speed, 0) : Vector3.Zero;
    }

    private void Grow()
    {
        Array.Resize(ref all, Math.Min(s.Max, all.Length * 2));
        if (s.Trails) Array.Resize(ref trail, all.Length * TrailPoints);
    }

    private Vector3 Ball()
    {
        float up = random.NextSingle() * 2 - 1, turn = random.NextSingle() * MathF.Tau, side = MathF.Sqrt(Math.Max(0, 1 - up * up));
        return new(MathF.Cos(turn) * side, up, MathF.Sin(turn) * side);
    }

    /// <summary>Где и куда, от источника. Вверх — вдоль его оси Y.</summary>
    private (Vector3 Place, Vector3 Way) Start()
    {
        float turn = random.NextSingle() * MathF.Tau, spread = random.NextSingle();
        var (sin, cos) = MathF.SinCos(turn);
        switch (s.Shape)
        {
            case EmitterShape.Sphere or EmitterShape.Hemisphere:
                var way = Ball();
                if (s.Shape == EmitterShape.Hemisphere) way.Y = MathF.Abs(way.Y);
                return (way * s.Radius * MathF.Cbrt(spread), way);
            case EmitterShape.Box:
                return ((new Vector3(random.NextSingle(), random.NextSingle(), random.NextSingle()) * 2 - Vector3.One) * s.Radius, Vector3.Normalize(Vector3.UnitY + Ball() * MathF.Sin(Math.Min(s.Angle, MathF.PI / 2)) * .99f));
            case EmitterShape.Circle or EmitterShape.Disk:
                var out_ = new Vector3(cos, 0, sin);
                return (out_ * s.Radius * (s.Shape == EmitterShape.Disk ? MathF.Sqrt(spread) : 1), out_);
            case EmitterShape.Edge:
                return (new((spread * 2 - 1) * s.Radius, 0, 0), Vector3.UnitY);
            case EmitterShape.Mesh:
                // с поверхности модели, наружу по её нормали; Angle — разброс от нормали
                if (Surface?.Sample(random) is not { } on) return (Vector3.Zero, Vector3.UnitY);
                var scatter = Ball() * MathF.Sin(Math.Min(s.Angle, MathF.PI / 2)) * .99f;
                return (on.Place + on.Normal * s.Radius * spread, Vector3.Normalize(on.Normal + scatter));
            default:
                float lean = s.Angle * MathF.Sqrt(spread);
                return (new Vector3(cos, 0, sin) * s.Radius * MathF.Sqrt(spread), new(cos * MathF.Sin(lean), MathF.Cos(lean), sin * MathF.Sin(lean)));
        }
    }

    // --- кадр ------------------------------------------------------------------------------------------
    /// <summary>at — где источник. hit — во что ударяются; null — сквозь всё.</summary>
    public void Step(in Matrix4x4 at, float delta, ParticleHit? hit = null)
    {
        dead.Clear();
        if (!started)
        {
            (started, last) = (true, at);
            if (s.Prewarm && s.Loop)
                for (float t = 0; t < Math.Min(s.Life, 10); t += Warm) Advance(at, Warm, null);
        }
        if (delta > 0) Advance(at, Math.Min(delta, LongestStep), hit);
        last = at;
    }

    private void Advance(in Matrix4x4 at, float delta, ParticleHit? hit)
    {
        Remove();
        var local = s.Local && Matrix4x4.Invert(at, out var back) ? back : Matrix4x4.Identity;
        var down = Vector3.TransformNormal(new Vector3(0, -s.Gravity, 0), local);
        var wind = Vector3.TransformNormal(s.Wind, local);
        var center = s.Local ? Vector3.Zero : at.Translation;
        if (s.Flat) (down.Z, wind.Z) = (0, 0);
        float now = time;
        if (Count <= Portion) Move(0, Count, delta, down, wind, center, now);
        else
        {
            int count = Count;
            Parallel.For(0, (count + Portion - 1) / Portion, part => Move(part * Portion, Math.Min(count, (part + 1) * Portion), delta, down, wind, center, now));
        }
        if (s.Collides && hit is not null) Collide(at, delta, hit);
        Breed(at, delta);
        time += delta;
    }

    /// <summary>Убрать отживших: на место каждого встаёт последний.</summary>
    private void Remove()
    {
        for (int i = Count - 1; i >= 0; i--)
        {
            if (all[i].Age < all[i].Life) continue;
            if (s.OnDeath.Length > 0)
                dead.Add((s.Local ? Vector3.Transform(all[i].Place, last) : all[i].Place, all[i].Velocity));
            all[i] = all[--Count];
            if (s.Trails)
                trail.AsSpan(Count * TrailPoints, TrailPoints).CopyTo(trail.AsSpan(i * TrailPoints));
        }
    }

    private void Breed(in Matrix4x4 at, float delta)
    {
        float from = time - s.Delay, to = from + delta;
        if (!Playing || to <= 0) return;
        if (s.Burst > 0)
        {
            // залп в начале и, если по кругу, каждые Duration
            int due = s.Loop ? (int)MathF.Floor(to / s.Duration) + 1 : 1;
            for (; bursts < due; bursts++)
                for (int i = 0; i < s.Burst; i++) Born(at, 0);
            return;
        }
        if (!s.Loop && from >= s.Duration) return;
        owed += s.Rate * delta + s.RateOverDistance * Vector3.Distance(last.Translation, at.Translation);
        int count = (int)owed;
        owed -= count;
        for (int i = 0; i < count; i++)
        {
            // источник мог проехать далеко: рождаются вдоль всего пути, а не кучей в конце
            float part = (i + 1f) / count;
            var place = at;
            place.Translation = Vector3.Lerp(last.Translation, at.Translation, part);
            Born(place, (1 - part) * delta);
        }
    }

    /// <summary>Зовётся из нескольких потоков: каждый трогает только своих.</summary>
    private void Move(int from, int to, float delta, Vector3 down, Vector3 wind, Vector3 center, float now)
    {
        float slow = MathF.Exp(-s.Drag * delta), every = s.TrailTime / (TrailPoints - 1);
        var orbit = s.Orbit != 0 ? Quaternion.CreateFromAxisAngle(s.Flat ? Vector3.UnitZ : Vector3.UnitY, s.Orbit * delta) : Quaternion.Identity;
        for (int i = from; i < to; i++)
        {
            ref var p = ref all[i];
            p.Age += delta;
            p.Velocity = (p.Velocity + down * delta) * slow;
            if (s.SpeedLimit > 0 && p.Velocity.Length() is var speed && speed > s.SpeedLimit)
                p.Velocity *= s.SpeedLimit / speed;
            var way = p.Velocity + wind;
            if (s.Turbulence != 0) way += Whirl(p.Place * s.TurbulenceScale, now) * s.Turbulence;
            if (s.Flat) (p.Velocity.Z, way.Z) = (0, 0);
            p.Place += way * delta;
            if (s.Orbit != 0) p.Place = center + Vector3.Transform(p.Place - center, orbit);
            if (s.Flat) p.Place.Z = center.Z + s.Depth;
            p.Turn += p.Spin * s.Spin * delta;
            if (!s.Trails) continue;
            p.TrailWait -= delta;
            if (p.TrailWait > 0) continue;
            p.TrailWait += Math.Max(every, delta);
            var own = trail.AsSpan(i * TrailPoints, TrailPoints);
            own[..^1].CopyTo(own[1..]);
            own[0] = p.Place;
        }
    }

    /// <summary>Вихрь без истоков: частицы кружат, а не сбиваются в кучи.</summary>
    private static Vector3 Whirl(Vector3 p, float t) => new(
        MathF.Sin(p.Y * 1.7f + t * .9f) + MathF.Cos(p.Z * 2.3f - t * .6f), MathF.Sin(p.Z * 1.9f + t * .7f) + MathF.Cos(p.X * 2.1f - t), MathF.Sin(p.X * 1.6f + t * .8f) + MathF.Cos(p.Y * 2.5f - t * .5f));

    /// <summary>
    /// Удары о мир. Лучи дорогие: если частиц много, за кадр проверяется часть, зато на несколько кадров вперёд.
    /// Найденную поверхность частица помнит до следующей проверки.
    /// </summary>
    private void Collide(in Matrix4x4 at, float delta, ParticleHit hit)
    {
        int every = Math.Max(1, (Count + MostHits - 1) / MostHits);
        turnOfHits++;
        bool local = s.Local && Matrix4x4.Invert(at, out _);
        Matrix4x4.Invert(at, out var back);
        for (int i = 0; i < Count; i++)
        {
            ref var p = ref all[i];
            var velocity = local ? Vector3.TransformNormal(p.Velocity, at) : p.Velocity;
            var place = local ? Vector3.Transform(p.Place, at) : p.Place;
            if ((i + turnOfHits) % every == 0) Look(ref p, place, velocity, delta, delta * (every + 1), hit);
            if (p.Wall == Vector3.Zero || !Bounce(ref p, ref place, ref velocity)) continue;
            (p.Place, p.Velocity) = local ? (Vector3.Transform(place, back), Vector3.TransformNormal(velocity, back)) : (place, velocity);
        }
    }

    private void Look(ref One p, Vector3 place, Vector3 velocity, float delta, float ahead, ParticleHit hit)
    {
        var now = velocity + s.Wind;
        var way = now * ahead + new Vector3(0, -s.Gravity * ahead * ahead / 2, 0);
        p.Wall = Vector3.Zero;
        if (way.Length() is var length && length < 1e-5f) return;
        // начинаем чуть позади: в этом кадре уже могла проскочить
        var from = place - now * delta;
        if (hit(from, way + (place - from) + way / length * p.Size * .5f) is { } found)
            (p.Wall, p.WallPoint) = (found.Normal, found.Point);
    }

    private bool Bounce(ref One p, ref Vector3 place, ref Vector3 velocity)
    {
        float deep = p.Size * .5f - Vector3.Dot(place - p.WallPoint, p.Wall), into = Vector3.Dot(velocity + s.Wind, p.Wall);
        if (deep < 0 || into >= 0) return false;
        place += p.Wall * deep;
        velocity = (velocity - p.Wall * into) * (1 - s.Friction) - p.Wall * into * s.Bounce;
        p.Age += p.Life * s.LifeLoss;
        return true;
    }

    // --- для видеокарты --------------------------------------------------------------------------------
    /// <summary>Записать живых; по дороге узнать, где они все. into — не меньше Count.</summary>
    public (Vector3 Low, Vector3 High) Write(Span<ParticleRows> into, in Matrix4x4 at)
    {
        Vector3 low = new(float.MaxValue), high = new(float.MinValue);
        int frames = s.TilesX * s.TilesY;
        for (int i = 0; i < Count; i++)
        {
            ref readonly var p = ref all[i];
            float part = p.Life > 0 ? Math.Clamp(p.Age / p.Life, 0, 1) : 1;
            var place = s.Local ? Vector3.Transform(p.Place, at) : p.Place;
            var way = s.Local ? Vector3.TransformNormal(p.Velocity, at) : p.Velocity;
            float size = p.Size * s.Sizes.At(part);
            var stretch = s.Look == ParticleShape.Stretched ? way * s.Stretch : Vector3.Zero;
            into[i] = new ParticleRows { Place = place, Size = size, Color = p.Age < p.Life ? s.Colors.At(part) : default, Frame = Frame(part, frames), Way = new(stretch, p.Turn) };
            float around = size + stretch.Length();
            (low, high) = (Vector3.Min(low, place - new Vector3(around)), Vector3.Max(high, place + new Vector3(around)));
        }
        return Count > 0 ? (low, high) : (at.Translation, at.Translation);
    }

    /// <summary>Как частицы светят вокруг: середина, где они ярче всего, и сколько света; всего один свет на всех.</summary>
    /// <summary>
    /// Лампы у частиц, как модуль Lights в Unity (её 12.12: «свет резко пропадает, а не по частицам, и его нельзя настроить»):
    /// светит доля LightRatio частиц, не больше LightsMax. Сила — LightPower × кривая по жизни × прозрачность частицы,
    /// поэтому свет гаснет вместе с частицей. Цвет — частицы или свой; дальность — LightRange, по желанию × размер.
    /// </summary>
    public void Lights(in Matrix4x4 at, List<(Vector3 Place, Vector3 Color, float Range)> into)
    {
        if (s.Light <= 0) return;
        for (int i = 0, made = 0; i < Count && made < s.LightsMax; i++)
        {
            ref readonly var p = ref all[i];
            if (p.Age >= p.Life || p.Pick >= s.LightRatio) continue;
            float part = Math.Clamp(p.Age / p.Life, 0, 1);
            if (s.Lamp(part, s.Colors.At(part), p.Size * s.Sizes.At(part)) is not { } lamp) continue;
            into.Add((s.Local ? Vector3.Transform(p.Place, at) : p.Place, lamp.Color, lamp.Range));
            made++;
        }
    }

    private static float Mix(uint n)
    {
        n ^= n >> 16; n *= 0x7feb352d; n ^= n >> 15; n *= 0x846ca68b; n ^= n >> 16;
        return (n & 0xffffff) / (float)0x1000000;
    }

    private Vector4 Frame(float part, int frames)
    {
        if (frames == 1) return new(0, 0, 1, 1);
        int n = (int)(part * s.Cycles * frames) % frames;
        if (part >= 1 && s.Cycles == MathF.Floor(s.Cycles)) n = frames - 1;
        return new(n % s.TilesX / (float)s.TilesX, n / s.TilesX / (float)s.TilesY, 1f / s.TilesX, 1f / s.TilesY);
    }

    /// <summary>Следы: каждый кусочек — вытянутый прямоугольник. into — не меньше TrailCount.</summary>
    public void WriteTrails(Span<ParticleRows> into, in Matrix4x4 at)
    {
        if (!s.Trails) return;
        int n = 0;
        for (int i = 0; i < Count; i++)
        {
            ref readonly var p = ref all[i];
            float part = p.Life > 0 ? Math.Clamp(p.Age / p.Life, 0, 1) : 1, width = p.Size * s.Sizes.At(part) * s.TrailWidth;
            var color = p.Age < p.Life ? s.Colors.At(part) : default;
            var head = s.Local ? Vector3.Transform(p.Place, at) : p.Place;
            for (int k = 1; k < TrailPoints; k++)
            {
                var tail = trail[i * TrailPoints + k];
                if (s.Local) tail = Vector3.Transform(tail, at);
                float left = 1 - (k - 1f) / (TrailPoints - 1);
                into[n++] = new ParticleRows { Place = (head + tail) / 2, Size = width * left, Color = color with { W = color.W * left }, Frame = new(0, 0, 1, 1), Way = new(head - tail, 0) };
                head = tail;
            }
        }
    }
}
