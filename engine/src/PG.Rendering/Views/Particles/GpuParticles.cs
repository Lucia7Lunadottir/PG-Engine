using PG.Emitters;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.ComputeEffect;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Views;

/// <summary>Поля шейдера PgParticles.</summary>
public static class PgParticlesKeys
{
    public static readonly ValueParameterKey<Vector4> Clock = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Play = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Form = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Motion = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Sizes = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> AxisX = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> AxisY = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> AxisZ = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Wind = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Sheet = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Trail = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Ground = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Hit = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Buffer> Places = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Shades = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Particles = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Orders = ParameterKeys.NewObject<Buffer>();
}

/// <summary>
/// Частицы на видеокарте: снег, дождь, искры сотнями тысяч. Памяти у частицы нет — место считается по возрасту, — поэтому
/// ветер, кадры картинки и следы считаются формулой, а удар — только о поверхность под источником (плоскость, которую
/// каждый кадр находит луч вниз): снег ложится на землю, искры отскакивают от пола. О стены и ступени бьются только CPU-частицы.
/// </summary>
public sealed class GpuParticles : ParticlePart, IParticles
{
    private const int GroupSize = 64, History = 64;

    /// <summary>Сколько всего кусочков следов у источника: при сотнях тысяч частиц кусочков у каждой меньше.</summary>
    private const int MostTrailPieces = ParticleSettings.MostOnGpu * 2;

    private readonly Func<ParticleHit?> hit;
    private readonly TrailPass? trails;
    private readonly int trailPieces;
    private Vector4 ground;
    private bool grounded;

    private readonly ParticleSettings look;
    private readonly int count;
    private readonly Buffer places, shades;
    private readonly System.Numerics.Vector4[] trail = new System.Numerics.Vector4[History];
    private readonly List<(float Time, Vector3 Place)> past = [];
    private ComputeEffectShader? shader;
    private Matrix place;
    private float time;

    /// <summary>hit — во что ударяются; null — пока не во что: игра стоит.</summary>
    public GpuParticles(GraphicsDevice device, Scene scene, ParticleSettings look, ParticleStyle style, Mesh mesh, Material material, Func<ParticleHit?> hit) : base(device, scene, style, mesh, material)
    {
        this.look = look;
        this.hit = hit;
        now = look;
        count = (int)Math.Clamp(look.Rate > 0 ? MathF.Ceiling(look.Rate * look.Life) : look.Burst, 1, ParticleSettings.MostOnGpu);
        places = Buffer.New<System.Numerics.Vector4>(device, History, BufferFlags.ShaderResource | BufferFlags.StructuredBuffer, GraphicsResourceUsage.Dynamic);
        // цвета по жизни, за ними размеры
        var colors = look.Colors.Values.Concat(Enumerable.Range(0, Ramp.Steps).Select(i => new System.Numerics.Vector4(look.Sizes.At(i / (Ramp.Steps - 1f))))).ToArray();
        shades = Buffer.New(device, colors, BufferFlags.ShaderResource | BufferFlags.StructuredBuffer, GraphicsResourceUsage.Immutable);
        if (!look.Trails) return;
        trailPieces = Math.Clamp(MostTrailPieces / count, 1, Emitter.TrailPoints - 1);
        trails = new TrailPass(this, device, scene, look.Additive);
    }

    /// <summary>Дальше этого от источника частица не улетит.</summary>
    private float Reach => look.Radius + MathF.Abs(look.Speed) * look.Life + .5f * MathF.Abs(look.Gravity) * look.Life * look.Life + 2 * MathF.Abs(look.Turbulence) + look.Size * look.Sizes.Top;

    public bool Over { get; private set; }

    public void Restart()
    {
        time = 0;
        past.Clear();
    }

    /// <summary>Идёт ли источник вообще. false — ему не велено начинать самому (Play On Awake снят) и Play ещё не звали.</summary>
    private bool started = true;

    /// <summary>
    /// Настройки, по которым считают сейчас. Видеокарта частиц не помнит — каждая считается заново по времени, — поэтому
    /// «перестать рождать» записано так: источник без повтора, чьё время рождения кончилось в миг Stop. Старые долетают.
    /// </summary>
    private ParticleSettings now;

    /// <summary>Запустить сначала: <c>self.ParticleSystem.Play()</c>, дорожка Particles в Timeline.</summary>
    public void Play()
    {
        started = true;
        now = look;
        Restart();
    }

    /// <summary>Новых больше не будет; те, что летят, долетят. До первого кадра — не начинать вовсе (Play On Awake снят).</summary>
    public void Stop()
    {
        if (time <= 0) started = false;
        else if (now.Loop || time < now.Duration) now = look with { Loop = false, Duration = time };
    }

    public void Hide() => Visible = false;

    /// <summary>Видны ли частицы (и их следы).</summary>
    private bool Visible
    {
        set
        {
            Shown = value;
            if (trails is not null) trails.Shown = value;
        }
    }

    /// <summary>Перед кадром: где источник и сколько прошло времени.</summary>
    public void Step(in Matrix at, float delta)
    {
        if (!started)                       // ждёт Play: ничего не рисует и время не идёт
        {
            Visible = false;
            return;
        }
        (place, time) = (at, time + delta);
        Over = !now.Loop && time > (now.Rate > 0 ? now.Duration : 0) + now.Life;
        Visible = !Over;
        if (Over) return;
        if (delta > 0 || past.Count == 0) past.Add((time, at.TranslationVector));
        while (past.Count > 2 && past[1].Time < time - look.Life) past.RemoveAt(0);
        Vector3 low = at.TranslationVector, high = low;
        int near = past.Count - 1;
        for (int i = 0; i < History; i++)
        {
            float when = time - look.Life * i / (History - 1);
            while (near > 0 && past[near].Time > when) near--;
            var (a, b) = (past[near], past[Math.Min(near + 1, past.Count - 1)]);
            float part = b.Time > a.Time ? Math.Clamp((when - a.Time) / (b.Time - a.Time), 0, 1) : 0;
            var p = Vector3.Lerp(a.Place, b.Place, part);
            trail[i] = new(p.X, p.Y, p.Z, 0);
            (low, high) = (Vector3.Min(low, p), Vector3.Max(high, p));
        }
        float reach = Reach * (1 + Math.Max(at.Row1.Length(), Math.Max(at.Row2.Length(), at.Row3.Length())));
        var (boxLow, boxHigh) = (low - new Vector3(reach), high + new Vector3(reach));
        Around(boxLow, boxHigh);
        trails?.Around(boxLow, boxHigh);
        FindGround(at.TranslationVector, reach);
    }

    /// <summary>Поверхность под источником: луч вниз на всю дальность полёта. Нет игры или ничего под ним — удара нет.</summary>
    private void FindGround(Vector3 source, float reach)
    {
        grounded = false;
        if (!look.Collides || hit() is not { } cast) return;
        var from = source.ToNumerics() + System.Numerics.Vector3.UnitY * .5f;
        if (cast(from, new System.Numerics.Vector3(0, -(reach + 1), 0)) is not { } found) return;
        var normal = System.Numerics.Vector3.Normalize(found.Normal);
        ground = new Vector4(normal.X, normal.Y, normal.Z, System.Numerics.Vector3.Dot(normal, found.Point));
        grounded = true;
    }

    /// <summary>Сами частицы знает только видеокарта, поэтому свет — по настройкам, в среднем за жизнь.</summary>
    /// <summary>
    /// Лампы у частиц, как у CPU: процессор той же формулой (GpuParticleMath) считает несколько частиц, равномерно по
    /// номерам — их не больше LightsMax, и это доля LightRatio от всех. Раньше была одна общая лампа на струю.
    /// </summary>
    public void Lights(in Matrix at, List<(System.Numerics.Vector3 Place, System.Numerics.Vector3 Color, float Range)> into)
    {
        int want = (int)Math.Min(look.LightsMax, MathF.Ceiling(look.LightRatio * count));
        if (Over || !started || want <= 0) return;
        var (x, y, z) = (place.Row1.XYZ().ToNumerics(), place.Row2.XYZ().ToNumerics(), place.Row3.XYZ().ToNumerics());
        // светит каждая step-я по рождению: такая частица светит всю жизнь, лампа не прыгает; и выбор — среди живых.
        // Шаг — от числа живых (в начале их мало), до степени двойки: пока поток разгоняется, шаг меняется редко
        long newest = look.Rate > 0 ? (long)MathF.Floor(time * look.Rate) : count - 1;
        long alive = Math.Min(count, newest + 1);
        int step = (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)Math.Max(1, MathF.Ceiling(alive / (float)want)));
        for (long m = newest - newest % step, made = 0; m >= 0 && m > newest - count && made < want; m -= step)
            if (GpuParticleMath.At((int)(m % count), now, count, time, x, y, z, trail) is { } p && look.Lamp(p.Part, p.Color, p.Size) is { } lamp)
            {
                into.Add((p.Place, lamp.Color, lamp.Range));
                made++;
            }
    }

    protected override void Fill(RenderDrawContext context)
    {
        places.SetData(context.CommandList, (ReadOnlySpan<System.Numerics.Vector4>)trail);
        Compute(context, Table(count), Orders, Corners, trailPass: false);
    }

    /// <summary>Один проход шейдера: частицы или (trailPass) кусочки их следов — в свою таблицу и свой приказ «нарисуй».</summary>
    private void Compute(RenderDrawContext context, Buffer particles, Buffer orders, int corners, bool trailPass)
    {
        var commands = context.CommandList;
        orders.SetData(commands, (ReadOnlySpan<uint>)[(uint)corners, 0, 0, 0, 0]);
        shader ??= new ComputeEffectShader(context.RenderContext) { ShaderSourceName = "PgParticles", ThreadNumbers = new Int3(GroupSize, 1, 1) };
        var to = shader.Parameters;
        float form = look.Shape switch { EmitterShape.Sphere or EmitterShape.Hemisphere => 1, EmitterShape.Box or EmitterShape.Edge => 2, _ => 0 };
        to.Set(PgParticlesKeys.Clock, new Vector4(time, look.Rate, count, look.Life));
        to.Set(PgParticlesKeys.Play, new Vector4(now.Duration, now.Loop ? 1 : 0, History, look.LifeSpread));
        to.Set(PgParticlesKeys.Form, new Vector4(form, look.Radius, look.Angle, look.Spin));
        to.Set(PgParticlesKeys.Motion, new Vector4(look.Speed * (1 - look.SpeedSpread), look.Speed, look.Gravity, look.Drag));
        to.Set(PgParticlesKeys.Sizes, new Vector4(look.Size, look.Look == ParticleShape.Stretched ? look.Stretch : 0, look.Turbulence, look.SizeSpread));
        to.Set(PgParticlesKeys.AxisX, place.Row1);
        to.Set(PgParticlesKeys.AxisY, place.Row2);
        to.Set(PgParticlesKeys.AxisZ, place.Row3);
        to.Set(PgParticlesKeys.Wind, new Vector4(look.Wind.X, look.Wind.Y, look.Wind.Z, 0));
        to.Set(PgParticlesKeys.Sheet, new Vector4(look.TilesX, look.TilesY, look.Cycles, trailPass ? 1 : 0));
        to.Set(PgParticlesKeys.Trail, new Vector4(look.TrailTime, look.TrailWidth, trailPieces, 0));
        to.Set(PgParticlesKeys.Ground, ground);
        to.Set(PgParticlesKeys.Hit, new Vector4(look.Bounce, look.Friction, look.LifeLoss, grounded ? 1 : 0));
        to.Set(PgParticlesKeys.Places, places);
        to.Set(PgParticlesKeys.Shades, shades);
        to.Set(PgParticlesKeys.Particles, particles);
        to.Set(PgParticlesKeys.Orders, orders);
        shader.ThreadGroupCounts = new Int3((count + GroupSize - 1) / GroupSize, 1, 1);
        using (GpuParts.Measure(context, GpuParts.Particles)) shader.Draw(context);
        commands.ResourceBarrierTransition(orders, BarrierLayout.IndirectArgument);
        commands.ResourceBarrierTransition(particles, BarrierLayout.ShaderResource);
    }

    public override void Dispose()
    {
        base.Dispose();
        trails?.Dispose();
        places.Dispose();
        shades.Dispose();
    }

    /// <summary>
    /// Следы: свой рисуемый кусок (вытянутые прямоугольники, как у CPU) — тот же шейдер вторым проходом. Места источника
    /// в прошлом уже записала основная часть: следы рисуются в том же кадре после неё.
    /// </summary>
    private sealed class TrailPass(GpuParticles owner, GraphicsDevice device, Scene scene, bool additive)
        : ParticlePart(device, scene, ParticleStyle.Trail, Square(device), Paint(device, additive, null, ParticleStyle.Trail))
    {
        public new void Around(Vector3 low, Vector3 high) => base.Around(low, high);

        protected override void Fill(RenderDrawContext context) =>
            owner.Compute(context, Table(owner.count * owner.trailPieces), Orders, Corners, trailPass: true);
    }
}
