using PG.Core;
using PG.Core.Impostors;
using PG.Rendering.Assets;
using Stride.Graphics;
using Stride.Rendering;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Impostors;

/// <summary>Готовый impostor: квадрат, который шейдер повернёт к камере, и материал с атласом. Radius — половина стороны квадрата.</summary>
public sealed record Impostor(Mesh Quad, Material Material, float Radius);

/// <summary>
/// Impostor по умолчанию (её 08.12): у каждой модели в лесу и рассыпке последний, самый дальний уровень — снимки самой
/// модели в атласе. Запекает процессор в фоне (ImpostorBaker), пока дерево рисуется своими уровнями; готово — видеокарта
/// начинает брать квадрат вместо дерева, когда оно меньше <see cref="Part"/>. Одна модель с одними материалами — одно запекание.
/// </summary>
public sealed class Impostors(GraphicsDevice device, Materials materials)
{
    /// <summary>Меньше этого (радиус / (расстояние · tg половины угла)) — квадрат: ~8 % высоты кадра, ~90 точек на 1080p.</summary>
    public const float Part = .1f;

    /// <summary>
    /// Полоса плавного перехода модель ↔ квадрат — доля порога Part: от Part до Part × (1 + Blend) высоты кадра рисуются
    /// оба, каждый своими точками экрана (как LOD Cross Fade в Unity). 0 — резко, как было до 12.12.
    /// </summary>
    public const float Blend = .4f;

    private readonly Dictionary<(LoadedModel, string), ImpostorJob> jobs = [];

    /// <summary>Запекание этой модели с этими материалами; looks[i] null — материал детали из файла.</summary>
    public ImpostorJob For(LoadedModel file, MaterialLook?[] looks)
    {
        var key = (file, string.Join("|", looks.Select(l => l?.GetHashCode() ?? 0)));
        if (!jobs.TryGetValue(key, out var job))
            jobs[key] = job = new ImpostorJob(device, materials, file, looks);
        return job;
    }
}

/// <summary>Одно запекание: идёт в фоне, а квадрат есть сразу — по нему заранее считаются места в списках видеокарты.</summary>
public sealed class ImpostorJob
{
    private readonly GraphicsDevice device;
    private readonly Materials materials;
    private readonly Task<ImpostorAtlas?> baking;
    private Impostor? made;

    internal ImpostorJob(GraphicsDevice device, Materials materials, LoadedModel file, MaterialLook?[] looks)
    {
        (this.device, this.materials) = (device, materials);
        Radius = (file.Max - file.Min).Length() / 2;
        Quad = MakeQuad(device, (file.Min + file.Max) / 2);
        var surfaces = Surfaces(file, looks);             // картинки читаются здесь, в потоке рисования
        baking = Task.Run(() => Bake(file, surfaces));
    }

    /// <summary>Квадрат: все четыре вершины в середине модели, угол — в нормали; разворачивает их шейдер.</summary>
    public Mesh Quad { get; }

    public float Radius { get; }

    /// <summary>Готов ли; null — ещё печётся или не вышло (тогда дерево вдали так и остаётся деревом).</summary>
    public Impostor? Ready
    {
        get
        {
            if (made is not null || !baking.IsCompletedSuccessfully || baking.Result is not { } atlas)
                return made;
            var colors = TextureLoader.FromPixels(device, atlas.Color, atlas.Size, atlas.Size);
            var normals = TextureLoader.FromPixels(device, atlas.Normal, atlas.Size, atlas.Size, linear: true);
            return made = new Impostor(Quad, materials.Create(Look(atlas, colors, normals)), atlas.Radius);
        }
    }

    private static MaterialLook Look(ImpostorAtlas atlas, Texture colors, Texture normals)
    {
        var problems = new List<string>();
        var graph = ShaderCode.Read(ImpostorShader.Code, problems)!;
        var values = graph.Values.Select(v => v.Name == "Frames" ? new Stride.Core.Mathematics.Vector4(atlas.Frames) : new Stride.Core.Mathematics.Vector4(v.Value.X)).ToArray();
        return new MaterialLook { Graph = new GraphLook(graph, values, [colors, normals]), Style = "Lit", Blend = "Cutout", Cutoff = .5f, TwoSided = true, Roughness = 1 };
    }

    internal static List<(int Part, BakePicture? Picture, System.Numerics.Vector3 Color, bool Cutout, float Cutoff)> Surfaces(LoadedModel file, MaterialLook?[] looks) =>
        [.. file.Parts.Select((part, i) =>
        {
            var look = (i < looks.Length ? looks[i] : null) ?? part.Look;
            var picture = look.Texture is { } texture ? TextureLoader.Small(texture) : null;
            var linear = look.Color.ToLinear();             // цвет материала записан как на экране; запекатель умножает в линейном свете
            return (i, picture, new System.Numerics.Vector3(linear.R, linear.G, linear.B), look.Blend is "Cutout" or "Transparent", look.Cutoff);
        })];

    private static ImpostorAtlas? Bake(LoadedModel file, List<(int Part, BakePicture? Picture, System.Numerics.Vector3 Color, bool Cutout, float Cutoff)> looks)
    {
        var shapes = file.Surfaces.Value;
        if (shapes.Count != file.Parts.Count) return null;
        var surfaces = looks.Select(l => new BakeSurface(shapes[l.Part].Points, Normals(shapes[l.Part].Points, shapes[l.Part].Indices), shapes[l.Part].Uvs,
                                                         shapes[l.Part].Indices, l.Picture, l.Color, l.Cutout, l.Cutoff)).ToList();
        return ImpostorBaker.Bake(surfaces, file.Min, file.Max);
    }

    /// <summary>Нормали из самих треугольников: вдали ствол и листва не отличат их от настоящих.</summary>
    internal static System.Numerics.Vector3[] Normals(System.Numerics.Vector3[] points, int[] indices)
    {
        var normals = new System.Numerics.Vector3[points.Length];
        for (int t = 0; t + 2 < indices.Length; t += 3)
        {
            var (a, b, c) = (indices[t], indices[t + 1], indices[t + 2]);
            var face = System.Numerics.Vector3.Cross(points[b] - points[a], points[c] - points[a]);
            (normals[a], normals[b], normals[c]) = (normals[a] + face, normals[b] + face, normals[c] + face);
        }
        return normals;
    }

    private static Mesh MakeQuad(GraphicsDevice device, System.Numerics.Vector3 center)
    {
        var at = center.ToStride();
        VertexPositionNormalTexture[] vertices =
        [
            new(at, new(-1, 1, 0), new(0, 0)), new(at, new(1, 1, 0), new(1, 0)),
            new(at, new(1, -1, 0), new(1, 1)), new(at, new(-1, -1, 0), new(0, 1)),
        ];
        int[] indices = [0, 1, 2, 0, 2, 3];
        var bones = new SkinVertex[vertices.Length];          // как у всех деталей: шейдер копий ждёт и кости, хоть квадрату они не нужны
        Array.Fill(bones, new SkinVertex { Weights = new System.Numerics.Vector4(1, 0, 0, 0) });
        var draw = new MeshDraw
        {
            PrimitiveType = PrimitiveType.TriangleList, DrawCount = indices.Length,
            VertexBuffers = [new VertexBufferBinding(Buffer.Vertex.New(device, vertices), VertexPositionNormalTexture.Layout, vertices.Length),
                             new VertexBufferBinding(Buffer.Vertex.New(device, bones), SkinVertex.Layout, bones.Length)],
            IndexBuffer = new IndexBufferBinding(Buffer.Index.New(device, indices), true, indices.Length),
        };
        var mesh = new Mesh(draw, new ParameterCollection());
        ModelLoader.UseSkin(mesh);
        return mesh;
    }
}
