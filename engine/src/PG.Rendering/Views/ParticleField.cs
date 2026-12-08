using PG.Core;
using PG.Rendering.Animation;
using PG.Rendering.Assets;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.ComputeEffect;
using Stride.Rendering.Materials;
using Stride.Rendering.Materials.ComputeColors;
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
    public static readonly ValueParameterKey<Vector4> First = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Last = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> AxisX = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> AxisY = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> AxisZ = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Buffer> Places = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Particles = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Orders = ParameterKeys.NewObject<Buffer>();
}

/// <summary>Поля шейдера PgParticleColor.</summary>
public static class PgParticleColorKeys
{
    public static readonly ValueParameterKey<Vector4> PgParticleLook = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Texture> PgParticlePicture = ParameterKeys.NewObject<Texture>();
}

/// <summary>Какие частицы. Значения по умолчанию — те же, что в editor/pg_editor/data/components.json.</summary>
public sealed record ParticleLook
{
    public const int Most = 200_000;
    public const float Longest = 60;

    public float Rate { get; init; }
    public int Count { get; init; }
    public float Life { get; init; }
    public float Duration { get; init; }
    public bool Loop { get; init; }
    public Vector4 Form { get; init; }
    public Vector4 Motion { get; init; }
    public Vector4 Sizes { get; init; }
    public Vector4 First { get; init; }
    public Vector4 Last { get; init; }
    public float LifeSpread { get; init; }
    public bool Additive { get; init; }
    public string Texture { get; init; } = "";

    public static ParticleLook Read(ComponentReader c)
    {
        float rate = Math.Clamp(c.Float("Rate", 50) * Quality.Now.Particles, 0, Most), life = Math.Clamp(c.Float("Lifetime", 2), .01f, Longest), glow = Math.Max(0, c.Float("Glow", 1));
        if (c.Text("Emission", "Stream") == "Burst") rate = 0;
        Vector4 Paint(string name, System.Numerics.Vector3 usual, string alpha, float opacity)
        {
            var color = c.Color(name, usual).ToColor().ToLinear() * glow;
            return new Vector4(color.R, color.G, color.B, Math.Clamp(c.Float(alpha, opacity), 0, 1));
        }
        float speed = c.Float("Speed", 2), size = Math.Max(0, c.Float("StartSize", .2f));
        return new ParticleLook
        {
            Rate = rate, Life = life, Count = (int)Math.Clamp(rate > 0 ? MathF.Ceiling(rate * life) : c.Float("Count", 50) * Quality.Now.Particles, 1, Most),
            Duration = Math.Max(.01f, c.Float("Duration", 2)), Loop = c.Bool("Loop", true), LifeSpread = Math.Clamp(c.Float("LifetimeSpread", .3f), 0, .95f),
            Form = new(c.Text("Shape", "Cone") switch { "Sphere" => 1, "Box" => 2, _ => 0 }, Math.Max(0, c.Float("Radius", .2f)), MathUtil.DegreesToRadians(Math.Clamp(c.Float("Angle", 25), 0, 180)), MathUtil.DegreesToRadians(c.Float("Spin", 0))),
            Motion = new(speed * (1 - Math.Clamp(c.Float("SpeedSpread", .3f), 0, 1)), speed, c.Float("Gravity", 0), Math.Max(0, c.Float("Drag", 0))),
            Sizes = new(size, Math.Max(0, c.Float("EndSize", .05f)), c.Float("Turbulence", 0), Math.Clamp(c.Float("SizeSpread", .3f), 0, .95f)),
            First = Paint("StartColor", new(1, .8f, .4f), "StartOpacity", 1), Last = Paint("EndColor", new(1, .2f, .05f), "EndOpacity", .5f),
            Additive = c.Text("Blend", "Additive") == "Additive", Texture = c.Text("Texture", ""),
        };
    }

    /// <summary>Дальше этого от источника частица не улетит.</summary>
    public float Reach => Form.Y + MathF.Abs(Motion.Y) * Life + .5f * MathF.Abs(Motion.Z) * Life * Life + 2 * MathF.Abs(Sizes.Z) + Sizes.X + Sizes.Y;
}

/// <summary>Один источник частиц: искры, дым, снег. Всё считает видеокарта, в памяти только список живых.</summary>
public sealed class ParticleField : IndirectPart, IDisposable
{
    private const int GroupSize = 64, History = 64, RowsEach = 3, Corners = 6;

    private readonly GraphicsDevice device;
    private readonly ParticleLook look;
    private readonly Entity entity;
    private readonly ModelComponent component;
    private readonly Mesh mesh;
    private readonly Buffer particles, orders, places;
    private readonly System.Numerics.Vector4[] trail = new System.Numerics.Vector4[History];
    private readonly List<(float Time, Vector3 Place)> past = [];
    private ComputeEffectShader? shader;
    private Matrix place;
    private float time;
    private long frame = -1;

    public ParticleField(GraphicsDevice device, Scene scene, ParticleLook look, Texture? picture)
    {
        (this.device, this.look) = (device, look);
        particles = Buffer.New<System.Numerics.Vector4>(device, look.Count * RowsEach, BufferFlags.UnorderedAccess | BufferFlags.ShaderResource | BufferFlags.StructuredBuffer, GraphicsResourceUsage.Default);
        orders = Buffer.New(device, ResidentView.OrderSize * 4, 4, BufferFlags.ArgumentBuffer | BufferFlags.UnorderedAccess | BufferFlags.ShaderResource | BufferFlags.StructuredBuffer, GraphicsResourceUsage.Default);
        places = Buffer.New<System.Numerics.Vector4>(device, History, BufferFlags.ShaderResource | BufferFlags.StructuredBuffer, GraphicsResourceUsage.Dynamic);
        mesh = Square(device);
        var model = new Model { mesh };
        model.Materials.Add(Paintwork(device, look, picture));
        component = new ModelComponent(model) { IsShadowCaster = false, Enabled = false };
        GpuAnimationFeature.Attach(component, this);
        entity = new Entity("Particles") { component };
        scene.Entities.Add(entity);
    }

    /// <summary>Начать сначала.</summary>
    public void Restart()
    {
        time = 0;
        past.Clear();
    }

    public void Hide() => component.Enabled = false;

    /// <summary>Перед кадром: где источник и сколько прошло времени.</summary>
    public void Step(in Matrix at, float delta)
    {
        (place, time) = (at, time + delta);
        bool over = !look.Loop && time > (look.Rate > 0 ? look.Duration : 0) + look.Life;
        if (component.Enabled == over) component.Enabled = !over;
        if (over) return;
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
        float reach = look.Reach * Math.Max(at.Row1.Length(), Math.Max(at.Row2.Length(), at.Row3.Length())) + look.Reach;
        var box = new BoundingBox(low - new Vector3(reach), high + new Vector3(reach));
        (mesh.BoundingBox, mesh.BoundingSphere) = (box, BoundingSphere.FromBox(box));
    }

    public override (Buffer, int) Order(RenderView view, Mesh _) => (orders, 0);

    public override IndirectBinding Prepare(RenderDrawContext context, RenderView view, ResidentCulling culling)
    {
        if (frame != culling.Frame) Run(context, culling.Frame);
        return new(particles, particles, particles, default, new Vector4(3, 0, 0, 0));
    }

    private void Run(RenderDrawContext context, long now)
    {
        frame = now;
        var commands = context.CommandList;
        orders.SetData(commands, (ReadOnlySpan<uint>)[Corners, 0, 0, 0, 0]);
        places.SetData(commands, (ReadOnlySpan<System.Numerics.Vector4>)trail);
        shader ??= new ComputeEffectShader(context.RenderContext) { ShaderSourceName = "PgParticles", ThreadNumbers = new Int3(GroupSize, 1, 1) };
        var to = shader.Parameters;
        to.Set(PgParticlesKeys.Clock, new Vector4(time, look.Rate, look.Count, look.Life));
        to.Set(PgParticlesKeys.Play, new Vector4(look.Duration, look.Loop ? 1 : 0, History, look.LifeSpread));
        to.Set(PgParticlesKeys.Form, look.Form);
        to.Set(PgParticlesKeys.Motion, look.Motion);
        to.Set(PgParticlesKeys.Sizes, look.Sizes);
        to.Set(PgParticlesKeys.First, look.First);
        to.Set(PgParticlesKeys.Last, look.Last);
        to.Set(PgParticlesKeys.AxisX, place.Row1);
        to.Set(PgParticlesKeys.AxisY, place.Row2);
        to.Set(PgParticlesKeys.AxisZ, place.Row3);
        to.Set(PgParticlesKeys.Places, places);
        to.Set(PgParticlesKeys.Particles, particles);
        to.Set(PgParticlesKeys.Orders, orders);
        shader.ThreadGroupCounts = new Int3((look.Count + GroupSize - 1) / GroupSize, 1, 1);
        shader.Draw(context);
        commands.ResourceBarrierTransition(orders, BarrierLayout.IndirectArgument);
        commands.ResourceBarrierTransition(particles, BarrierLayout.ShaderResource);
    }

    /// <summary>Квадратик, который шейдер повернёт к камере.</summary>
    private static Mesh Square(GraphicsDevice device)
    {
        VertexPositionNormalTexture Corner(float x, float y) => new(new Vector3(x, y, 0), Vector3.UnitZ, new Vector2(x + .5f, .5f - y));
        VertexPositionNormalTexture[] corners = [Corner(-.5f, -.5f), Corner(.5f, -.5f), Corner(.5f, .5f), Corner(-.5f, .5f)];
        var mesh = new Mesh
        {
            Draw = new MeshDraw
            {
                PrimitiveType = PrimitiveType.TriangleList,
                VertexBuffers = [new(Buffer.Vertex.New(device, corners), VertexPositionNormalTexture.Layout, 4), new(Buffer.Vertex.New(device, new SkinVertex[4]), SkinVertex.Layout, 4)],
                IndexBuffer = new IndexBufferBinding(Buffer.Index.New(device, new[] { 0, 1, 2, 0, 2, 3 }), true, Corners),
                DrawCount = 0,      // сколько рисовать, скажет видеокарта
            },
        };
        ModelLoader.UseSkin(mesh);
        return mesh;
    }

    private static Material Paintwork(GraphicsDevice device, ParticleLook look, Texture? picture)
    {
        var alpha = new ComputeShaderClassScalar { MixinReference = "PgParticleAlpha" };
        var parts = new MaterialAttributes
        {
            CullMode = CullMode.None,
            Emissive = new MaterialEmissiveMapFeature(new ComputeShaderClassColor { MixinReference = "PgParticleColor" }) { Intensity = new ComputeFloat(1), UseAlpha = true },
        };
        parts.Transparency = look.Additive ? new MaterialTransparencyAdditiveFeature { Alpha = alpha } : new MaterialTransparencyBlendFeature { Alpha = alpha };
        var material = Material.New(device, new MaterialDescriptor { Attributes = parts });
        foreach (var pass in material.Passes)
        {
            pass.Parameters.Set(PgParticleColorKeys.PgParticleLook, new Vector4(picture is null ? 0 : 1, 0, 0, 0));
            pass.Parameters.Set(PgParticleColorKeys.PgParticlePicture, picture ?? device.GetSharedWhiteTexture());
        }
        return material;
    }

    public void Dispose()
    {
        entity.Scene = null;
        particles.Dispose();
        orders.Dispose();
        places.Dispose();
    }
}
