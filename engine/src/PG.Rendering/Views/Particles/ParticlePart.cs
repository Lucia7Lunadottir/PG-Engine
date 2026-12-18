using System.Runtime.CompilerServices;
using PG.Rendering.Animation;
using PG.Rendering.Assets;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Materials;
using Stride.Rendering.Materials.ComputeColors;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Views;

/// <summary>Поля шейдера PgParticleColor.</summary>
public static class PgParticleColorKeys
{
    public static readonly ValueParameterKey<Vector4> PgParticleLook = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Texture> PgParticlePicture = ParameterKeys.NewObject<Texture>();
}

/// <summary>Как их рисовать. Числа знает шейдер TransformationSkinning.</summary>
public enum ParticleStyle { Billboard, Horizontal, Mesh, Trail }

/// <summary>Рисует частицы из таблицы на видеокарте, по четыре строки на каждую (см. ParticleRows). Чем таблицу заполнить, решает наследник.</summary>
public abstract class ParticlePart : IndirectPart, IDisposable
{
    public const int RowsEach = 4;
    private const float Kind = 3;           // «частицы» для TransformationSkinning

    private readonly GraphicsDevice device;
    private readonly Entity entity;
    private readonly ModelComponent component;
    private readonly Mesh mesh;
    private readonly ParticleStyle style;
    private Buffer? table;
    private long frame = -1;

    protected ParticlePart(GraphicsDevice device, Scene scene, ParticleStyle style, Mesh mesh, Material material)
    {
        (this.device, this.style, this.mesh) = (device, style, mesh);
        Corners = mesh.Draw.IndexBuffer?.Count ?? 0;
        Orders = Buffer.New(device, ResidentView.OrderSize * 4, 4, BufferFlags.ArgumentBuffer | BufferFlags.UnorderedAccess | BufferFlags.ShaderResource | BufferFlags.StructuredBuffer, GraphicsResourceUsage.Default);
        var model = new Model { mesh };
        model.Materials.Add(material);
        component = new ModelComponent(model) { IsShadowCaster = false, Enabled = false };
        GpuAnimationFeature.Attach(component, this);
        entity = new Entity("Particles") { component };
        scene.Entities.Add(entity);
    }

    protected int Corners { get; }
    protected Buffer Orders { get; }

    /// <summary>Таблица частиц; растёт по мере надобности.</summary>
    protected Buffer Table(int count)
    {
        int rows = Math.Max(16, count) * RowsEach;
        if (table is null || table.ElementCount < rows)
        {
            table?.Dispose();
            table = Buffer.New<System.Numerics.Vector4>(device, Math.Max(rows, (table?.ElementCount ?? 0) * 2), BufferFlags.UnorderedAccess | BufferFlags.ShaderResource | BufferFlags.StructuredBuffer, GraphicsResourceUsage.Default);
        }
        return table;
    }

    public bool Shown
    {
        set
        {
            if (component.Enabled != value) component.Enabled = value;
        }
    }

    protected void Around(Vector3 low, Vector3 high)
    {
        var box = new BoundingBox(low, high);
        (mesh.BoundingBox, mesh.BoundingSphere) = (box, BoundingSphere.FromBox(box));
    }

    public override (Buffer, int) Order(RenderView view, Mesh _) => (Orders, 0);

    public override IndirectBinding Prepare(RenderDrawContext context, RenderView view, ResidentCulling culling)
    {
        if (frame != culling.Frame)
        {
            frame = culling.Frame;
            Fill(context);
        }
        return new(table!, table!, table!, default, new Vector4(Kind, (float)style, 0, 0));
    }

    /// <summary>Раз в кадр: заполнить таблицу и приказ «нарисуй».</summary>
    protected abstract void Fill(RenderDrawContext context);

    public virtual void Dispose()
    {
        entity.Scene = null;
        table?.Dispose();
        Orders.Dispose();
        GC.SuppressFinalize(this);
    }

    // --- из чего сделаны ----------------------------------------------------------------------------
    // сетки у всех источников одинаковые: хранятся один раз, иначе каждая правка компонента занимала бы ещё немного видеопамяти
    private static readonly ConditionalWeakTable<GraphicsDevice, Tuple<VertexBufferBinding, IndexBufferBinding>> squares = [];
    private static readonly ConditionalWeakTable<Buffer, Buffer> skins = [];

    /// <summary>Квадратик, который шейдер повернёт к камере.</summary>
    public static Mesh Square(GraphicsDevice device)
    {
        static VertexPositionNormalTexture Corner(float x, float y) => new(new Vector3(x, y, 0), Vector3.UnitZ, new Vector2(x + .5f, .5f - y));
        var (points, indices) = squares.GetValue(device, static d => new(
            new VertexBufferBinding(Buffer.Vertex.New(d, new[] { Corner(-.5f, -.5f), Corner(.5f, -.5f), Corner(.5f, .5f), Corner(-.5f, .5f) }), VertexPositionNormalTexture.Layout, 4),
            new IndexBufferBinding(Buffer.Index.New(d, new[] { 0, 1, 2, 0, 2, 3 }), true, 6)));
        return WithSkin(device, points, indices);
    }

    /// <summary>Частица — модель.</summary>
    public static Mesh Copy(GraphicsDevice device, Mesh from) => WithSkin(device, from.Draw.VertexBuffers[0], from.Draw.IndexBuffer);

    /// <summary>Наш шейдер работает только на моделях с костями: даём пустые.</summary>
    private static Mesh WithSkin(GraphicsDevice device, VertexBufferBinding points, IndexBufferBinding indices)
    {
        var skin = skins.GetValue(points.Buffer, _ => Buffer.Vertex.New(device, new SkinVertex[points.Count]));
        var mesh = new Mesh
        {
            Draw = new MeshDraw
            {
                PrimitiveType = PrimitiveType.TriangleList,
                VertexBuffers = [points, new(skin, SkinVertex.Layout, points.Count)],
                IndexBuffer = indices,
                DrawCount = 0,      // сколько рисовать, скажет видеокарта
            },
        };
        ModelLoader.UseSkin(mesh);
        return mesh;
    }

    /// <summary>Чем окрасить: solid — без мягкого края (у моделей), line — полоса (у следов).</summary>
    /// <summary>solid — края не тают: сплошная лента LineRenderer.</summary>
    public static Material Paint(GraphicsDevice device, bool additive, Texture? picture, ParticleStyle style, bool solid = false)
    {
        var alpha = new ComputeShaderClassScalar { MixinReference = "PgParticleAlpha" };
        var parts = new MaterialAttributes
        {
            CullMode = CullMode.None,
            Emissive = new MaterialEmissiveMapFeature(new ComputeShaderClassColor { MixinReference = "PgParticleColor" }) { Intensity = new ComputeFloat(1), UseAlpha = true },
        };
        parts.Transparency = additive ? new MaterialTransparencyAdditiveFeature { Alpha = alpha } : new MaterialTransparencyBlendFeature { Alpha = alpha };
        var material = Material.New(device, new MaterialDescriptor { Attributes = parts });
        foreach (var pass in material.Passes)
        {
            pass.Parameters.Set(PgParticleColorKeys.PgParticleLook, new Vector4(picture is null ? 0 : 1, (float)style, solid ? 1 : 0, 0));
            pass.Parameters.Set(PgParticleColorKeys.PgParticlePicture, picture ?? device.GetSharedWhiteTexture());
        }
        return material;
    }
}
