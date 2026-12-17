using System.Runtime.InteropServices;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Materials;
using Stride.Rendering.Materials.ComputeColors;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Fluid;

/// <summary>Поля шейдера PgFluidSurface (и его наследников PgFluidHeight, PgFluidPaint, PgFluidSlope).</summary>
public static class PgFluidSurfaceKeys
{
    public static readonly ValueParameterKey<Vector4> PgFluidWater = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> PgFluidFoam = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> PgFluidMode = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Texture> PgFluidMap = ParameterKeys.NewObject<Texture>();
}

/// <summary>
/// Гладкая поверхность воды Fluid (её 17.12: «вода пока не выглядит»): капли не рисуются точками — видеокарта каждый кадр
/// строит по ним карту «верх воды в столбике + пена» (шейдер PgFluid, шаги 7–9), а плоская сетка поднимается по этой
/// карте (Displacement), наклон — по разнице соседей. Точками остаются только брызги.
/// </summary>
public sealed class FluidSurface : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Corner(Vector3 place, Vector2 uv)
    {
        public Vector3 Place = place;
        public Vector3 Normal = Vector3.UnitY;
        public Vector4 Tangent = new(1, 0, 0, 1);
        public Vector2 Uv = uv;

        public static readonly VertexDeclaration Layout = new(VertexElement.Position<Vector3>(), VertexElement.Normal<Vector3>(),
            VertexElement.Tangent<Vector4>(), VertexElement.TextureCoordinate<Vector2>());
    }

    private readonly Entity entity;
    private readonly Mesh mesh;

    public FluidSurface(GraphicsDevice device, Scene scene, Vector3 size, float column, Color3 water, Color3 foam)
    {
        Columns = new Int2(Math.Max(2, (int)MathF.Ceiling(size.X / column)), Math.Max(2, (int)MathF.Ceiling(size.Z / column)));
        Column = column;
        Map = Texture.New2D(device, Columns.X, Columns.Y, PixelFormat.R32G32B32A32_Float, new byte[Columns.X * Columns.Y * 16],
            TextureFlags.ShaderResource | TextureFlags.UnorderedAccess);
        Tops = Buffer.New(device, new uint[Columns.X * Columns.Y * 2], BufferFlags.UnorderedAccess | BufferFlags.ShaderResource | BufferFlags.StructuredBuffer, GraphicsResourceUsage.Default);
        mesh = Grid(device, size, Columns);
        var model = new Model { mesh };
        model.Materials.Add(Paint(device, water, foam));
        entity = new Entity("Fluid surface") { new ModelComponent(model) { IsShadowCaster = false } };
        scene.Entities.Add(entity);
    }

    /// <summary>Столбиков по X и по Z; столбик — квадрат стороной <see cref="Column"/> метров.</summary>
    public Int2 Columns { get; }
    public float Column { get; }

    /// <summary>x — высота воды над дном коробки (−1 — пусто), y — пена. Пишет PgFluid, читает материал.</summary>
    public Texture Map { get; }

    /// <summary>Верх и пена по столбикам — копятся каплями (InterlockedMax), потом сглаживаются в Map.</summary>
    public Buffer Tops { get; }

    /// <summary>Перед кадром: сетка — в углу коробки, по её осям.</summary>
    public void Place(in Matrix boxToWorld, bool shown)
    {
        entity.Transform.UseTRS = false;
        entity.Transform.LocalMatrix = boxToWorld;
        if (entity.Get<ModelComponent>() is { } c && c.Enabled != shown) c.Enabled = shown;
    }

    /// <summary>Плоская сетка по вершине на столбик; UV — середины столбиков, чтобы карта читалась без сдвига.</summary>
    private static Mesh Grid(GraphicsDevice device, Vector3 size, Int2 n)
    {
        var corners = new Corner[n.X * n.Y];
        for (int z = 0; z < n.Y; z++)
        for (int x = 0; x < n.X; x++)
        {
            var uv = new Vector2((x + .5f) / n.X, (z + .5f) / n.Y);
            corners[z * n.X + x] = new Corner(new Vector3(uv.X * size.X, 0, uv.Y * size.Z), uv);
        }
        var indices = new List<int>();
        for (int z = 0; z + 1 < n.Y; z++)
        for (int x = 0; x + 1 < n.X; x++)
        {
            int a = z * n.X + x, b = a + 1, c = a + n.X, d = c + 1;
            indices.AddRange([a, c, b, b, c, d]);
        }
        var box = new BoundingBox(new Vector3(0, -1, 0), new Vector3(size.X, size.Y + 1, size.Z));
        return new Mesh
        {
            Draw = new MeshDraw
            {
                PrimitiveType = PrimitiveType.TriangleList,
                VertexBuffers = [new VertexBufferBinding(Buffer.Vertex.New(device, corners), Corner.Layout, corners.Length)],
                IndexBuffer = new IndexBufferBinding(Buffer.Index.New(device, indices.ToArray()), true, indices.Count),
                DrawCount = indices.Count,
            },
            BoundingBox = box,
            BoundingSphere = BoundingSphere.FromBox(box),
        };
    }

    private Material Paint(GraphicsDevice device, Color3 water, Color3 foam)
    {
        var parts = new MaterialAttributes
        {
            Diffuse = new MaterialDiffuseMapFeature(new ComputeShaderClassColor { MixinReference = "PgFluidPaint" }),
            DiffuseModel = new MaterialDiffuseLambertModelFeature(),
            MicroSurface = new MaterialGlossinessMapFeature(new ComputeFloat(.9f)),
            Specular = new MaterialMetalnessMapFeature(new ComputeFloat(0)),
            SpecularModel = new MaterialSpecularMicrofacetModelFeature { Environment = new MaterialSpecularMicrofacetEnvironmentGGXPolynomial() },
            Surface = new MaterialNormalMapFeature(new ComputeShaderClassColor { MixinReference = "PgFluidSlope" }) { ScaleAndBias = true },
            Displacement = new MaterialDisplacementMapFeature(new ComputeShaderClassScalar { MixinReference = "PgFluidHeight" })
            {
                Stage = DisplacementMapStage.Vertex,
                ScaleAndBias = false,
                Intensity = new ComputeFloat(1),
            },
            Transparency = new MaterialTransparencyBlendFeature { Alpha = new ComputeFloat(.82f) },
            CullMode = CullMode.None,
        };
        var material = Material.New(device, new MaterialDescriptor { Attributes = parts });
        float step = 1f / Columns.X;
        foreach (var pass in material.Passes)
        {
            pass.Parameters.Set(PgFluidSurfaceKeys.PgFluidWater, new Vector4(water.R, water.G, water.B, .82f));
            pass.Parameters.Set(PgFluidSurfaceKeys.PgFluidFoam, new Vector4(foam.R, foam.G, foam.B, step));
            pass.Parameters.Set(PgFluidSurfaceKeys.PgFluidMode, new Vector4(Column / step, 0, 0, 0));
            pass.Parameters.Set(PgFluidSurfaceKeys.PgFluidMap, Map);
        }
        return material;
    }

    public void Dispose()
    {
        entity.Scene = null;
        Map.Dispose();
        Tops.Dispose();
    }
}
