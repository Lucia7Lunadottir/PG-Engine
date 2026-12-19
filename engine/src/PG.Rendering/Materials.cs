using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Materials;
using Stride.Rendering.Materials.ComputeColors;

namespace PG.Rendering;

/// <summary>Как выглядит поверхность.</summary>
public sealed record MaterialLook
{
    public Color3 Color { get; init; } = new(1f, 1f, 1f);
    public Texture? Texture { get; init; }
    public float Tiling { get; init; } = 1f;
    public float Metallic { get; init; }
    public float Roughness { get; init; } = .6f;
    public Color3 Emission { get; init; }
    public float EmissionPower { get; init; }

    /// <summary>Картинка свечения (как Emission Map в Unity): светится то, что на ней светлое, цвета Emission.</summary>
    public Texture? EmissionMap { get; init; }
    public float Opacity { get; init; } = 1f;
    public Texture? Normal { get; init; }
    public float NormalStrength { get; init; } = 1f;

    /// <summary>Lit — обычный свет, Toon — мультяшный, Skin — кожа и листья, Cloth — ткань, Hair — волосы, Eye — глаз, Unlit — без света.</summary>
    public string Style { get; init; } = "Lit";

    /// <summary>У волос и глаз: Realistic — как в жизни, Painted — как в Kingdom Hearts: тени не падают, рисунок решает текстура.</summary>
    public string Look { get; init; } = "Realistic";

    public HairLook Hair { get; init; } = new();
    public EyeLook Eye { get; init; } = new();

    /// <summary>Opaque, Cutout (дырки), Transparent, Additive (светится поверх).</summary>
    public string Blend { get; init; } = "Opaque";

    public float Cutoff { get; init; } = .5f;
    public bool TwoSided { get; init; }

    /// <summary>Кожа: цвет под ней и сила. Ткань: цвет ворса и сила.</summary>
    public Color3 Scatter { get; init; } = new(1f, .3f, .2f);
    public float ScatterPower { get; init; } = .5f;

    /// <summary>Мех: оболочки вокруг модели (Fur/FurLook.cs); Length 0 — без меха.</summary>
    public Fur.FurLook Fur { get; init; } = new();

    /// <summary>Это сама оболочка меха такой высоты (0…1): вершины сдвигает TransformationSkinning. 0 — обычный материал.</summary>
    public float FurShell { get; init; }

    /// <summary>Толщина обводки в точках экрана; 0 — без неё.</summary>
    public float Outline { get; init; }
    public Color3 OutlineColor { get; init; }

    /// <summary>Дробить треугольники, пока они крупнее стольких точек экрана; 0 — не дробить.</summary>
    public float Tessellation { get; init; }

    /// <summary>Трафарет (Stencil): None, Write — оставить след, Inside — рисовать только на следе, Outside — только мимо него. Номер — 0…7.</summary>
    public string Stencil { get; init; } = "None";
    public int StencilBit { get; init; }

    /// <summary>Чей это личный материал: его меняет анимация. Пусто — общий.</summary>
    public string Instance { get; init; } = "";

    /// <summary>Сколько света даёт вход Emission графа.</summary>
    public Color3 GraphGlow { get; init; }

    /// <summary>Shader Graph; null — обычный материал.</summary>
    public GraphLook? Graph { get; init; }

    internal IEnumerable<Texture?> Pictures => [Texture, Normal, Fur.Mask, .. Graph?.Pictures ?? []];
}

/// <summary>Поле шейдера PgMaterialKind.</summary>
public static class PgMaterialKindKeys
{
    public static readonly ValueParameterKey<float> PgSolid = ParameterKeys.NewValue<float>();
}

/// <summary>Материалы. Одинаковый вид — один и тот же материал: видеокарта рисует их пачкой.</summary>
public sealed class Materials(GraphicsDevice device, ShaderSources? shaders = null)
{
    private readonly Dictionary<MaterialLook, Material> cache = [];

    /// <summary>Эти картинки сейчас исчезнут: материалы с ними больше не нужны.</summary>
    public void Forget(IReadOnlySet<Texture> textures)
    {
        foreach (var look in cache.Keys.Where(l => l.Pictures.Any(t => t is not null && textures.Contains(t))).ToList())
            if (cache.Remove(look, out var gone) && living.Remove(gone)) screens.Remove(gone);
    }

    /// <summary>Материалы с графом: им каждый кадр нужно время.</summary>
    private readonly HashSet<Material> living = [], screens = [];

    public ShaderSources? Shaders => shaders;

    /// <summary>Снимок отражения плоскости для материала воды (Mirrors); нет — отражения нет.</summary>
    public Dictionary<Material, Texture> Reflections { get; } = [];

    /// <summary>Пустая картинка: ключ текстуры должен быть в материале с самого начала, иначе Stride его не заметит.</summary>
    public Texture White => device.GetSharedWhiteTexture();

    /// <summary>Что видно сквозь прозрачное.</summary>
    public ScreenCopy Screen { get; } = new(device);

    public void Tick(double seconds)
    {
        Screen.Needed = screens.Count > 0;
        if (Screen.Needed)
        {
            Screen.Wanted = true;
            foreach (var material in screens)
                foreach (var pass in material.Passes)
                    Screened(pass.Parameters, Reflections.GetValueOrDefault(material));
        }
        Globals();
        var clock = new Vector4((float)(seconds % 3600), 0, 0, 0);
        foreach (var material in living)
            foreach (var pass in material.Passes) pass.Parameters.Set(PgGraphBaseKeys.PgClock, clock);
    }

    private int globalsSent;

    /// <summary>Общие числа шейдеров поменялись — разослать всем материалам с графом. Новый массив — только при перемене.</summary>
    private void Globals()
    {
        int version = PG.Core.Graphs.ShaderGlobals.Version;
        if (version == globalsSent) return;
        globalsSent = version;
        var globals = PG.Core.Graphs.ShaderGlobals.All;
        foreach (var material in living)
        {
            if (!looks.TryGetValue(material, out var look) || look.Graph is not { } graph || look.Instance.Length > 0) continue;
            var own = graph.Copy();
            if (!graph.Global(own, globals)) continue;
            foreach (var pass in material.Passes) pass.Parameters.Set(PgGraphBaseKeys.PgValues, own);
        }
        Animated.Global(globals);
    }

    private void Screened(ParameterCollection to, Texture? mirrored)
    {
        to.Set(PgScreenKeys.PgBehindPicture, Screen.Picture);
        to.Set(PgScreenKeys.PgBehindDepth, Screen.Depth);
        to.Set(PgScreenKeys.PgPast, Screen.Past);
        to.Set(PgScreenKeys.PgReflection, mirrored ?? White);
        to.Set(PgScreenKeys.PgReflectionOn, new Vector4(mirrored is null ? 0 : 1, 0, 0, 0));
    }

    public Material Create(MaterialLook look)
    {
        if (cache.TryGetValue(look, out var found)) return found;
        if (look.Graph is { } graph && shaders is not null)
        {
            graph.Register(shaders);
            if (graph.Problems(shaders) is { Count: > 0 } problems)      // ошибка в шейдере кодом: обычный материал и строка в консоли
            {
                foreach (var problem in problems) Console.WriteLine($"[Error] {problem}");
                return cache[look] = Create(look with { Graph = null, Color = new Stride.Core.Mathematics.Color3(1, 0, 1) });
            }
        }
        var material = cache[look] = Material.New(device, new MaterialDescriptor { Attributes = Describe(look) });
        foreach (var pass in material.Passes)
        {
            var scatter = look.Scatter.ToLinear();
            if (look.Style == "Cloth")
                pass.Parameters.Set(PgClothLightKeys.PgFuzz, new Vector4(scatter.R, scatter.G, scatter.B, Math.Clamp(look.ScatterPower, 0, 1)));
            if (look.Style == "Skin")
                pass.Parameters.Set(PgSkinLightKeys.PgScatter, new Vector4(scatter.R, scatter.G, scatter.B, Math.Clamp(look.ScatterPower, 0, 1)));
            CharacterLooks.Fill(pass.Parameters, look);
            if (look.Blend == "Cutout" || (look.Blend == "Opaque" && look.Opacity >= 1))
                pass.Parameters.Set(PgMaterialKindKeys.PgSolid, look.Blend == "Cutout" ? 2f : 1f);
            StencilProcessor.Mark(pass, look.Stencil, look.StencilBit);
        }
        looks.Add(material, look);
        if (look.Instance.Length > 0) Animated.Add(look, material);
        if (look.Outline > 0) outlines.Add(material, Contour(look));
        if (look.Graph is not null)
        {
            living.Add(material);
            if (look.Graph.NeedsScreen)
            {
                screens.Add(material);
                // все ключи «что позади» и отражения — сразу: Stride запоминает список параметров материала при первом рисовании,
                // и ключ, добавленный позже, молча пропускает (её вода 11.12: снимок отражения так и не доходил)
                foreach (var pass in material.Passes) Screened(pass.Parameters, null);
            }
            foreach (var pass in material.Passes)
                look.Graph.Fill(pass.Parameters, device.GetSharedWhiteTexture());
        }
        return material;
    }

    /// <summary>Личные материалы, которые меняет анимация.</summary>
    public MaterialAnimation Animated { get; } = new();

    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Material, MaterialLook> looks = [];

    /// <summary>Какого цвета поверхность в среднем: для отражённого света.</summary>
    public System.Numerics.Vector3 Average(MaterialLook look)
    {
        var color = look.Color.ToLinear();
        var picture = look.Texture is { } t ? Assets.TextureLoader.Average(t).ToLinear() : new Color3(1f, 1f, 1f);
        return new(color.R * picture.R, color.G * picture.G, color.B * picture.B);
    }

    /// <summary>Сколько света поверхность даёт сама. У Unlit свечение — просто её цвет, освещать им нечего.</summary>
    public static System.Numerics.Vector3 Glow(MaterialLook look)
    {
        if (look.Style == "Unlit") return default;
        if (look.Graph?.Has("Emission") == true)
            return new System.Numerics.Vector3(look.GraphGlow.R, look.GraphGlow.G, look.GraphGlow.B) * look.EmissionPower;
        var color = look.Emission.ToLinear();
        return new System.Numerics.Vector3(color.R, color.G, color.B) * Math.Max(0, look.EmissionPower);
    }

    public System.Numerics.Vector3 Glow(Material material) => looks.TryGetValue(material, out var look) ? Glow(look) : default;

    public System.Numerics.Vector3 Average(Material material) => looks.TryGetValue(material, out var look) ? Average(look) : new(.5f);

    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Material, Material> outlines = [];

    /// <summary>Чем нарисовать обводку; null — её нет.</summary>
    public Material? OutlineOf(Material material) => outlines.TryGetValue(material, out var found) ? found : null;

    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Material, Material[]> extras = [];

    /// <summary>Что рисовать той же сеткой ещё раз, той же позой: обводка и оболочки меха. Теней не бросают.</summary>
    public IReadOnlyList<Material> ExtrasOf(Material material) => extras.GetValue(material, m =>
        [.. OutlineOf(m) is { } outline ? [outline] : Array.Empty<Material>(),
         .. looks.TryGetValue(m, out var look) ? global::PG.Rendering.Fur.FurShells.Of(look, this) : []]);

    private Material Contour(MaterialLook look)
    {
        var material = Material.New(device, new MaterialDescriptor
        {
            Attributes = new MaterialAttributes
            {
                CullMode = CullMode.Front, Displacement = new GraphOffset { Shader = "PgOutline" },
                Emissive = new MaterialEmissiveMapFeature(new ComputeColor(new Color4(look.OutlineColor, 1f))) { Intensity = new ComputeFloat(1) },
            },
        });
        foreach (var pass in material.Passes)
            pass.Parameters.Set(PgOutlineKeys.PgOutlineWidth, new Vector4(look.Outline, 0, 0, 0));
        return material;
    }

    private static IComputeColor ColorOf(MaterialLook look)
    {
        if (look.Graph is { } graph)
            return graph.Color("Color") ?? new ComputeColor(new Color4(look.Color, 1f));
        IComputeColor color = new ComputeColor(new Color4(look.Color, 1f));
        if (look.Texture is null) return color;
        return new ComputeBinaryColor(Sampled(look.Texture, look.Tiling), color, BinaryOperator.Multiply);
    }

    /// <summary>Свечение: цвет Emission, а с картинкой — картинка × цвет (её 12.12: «для Emission не хватает текстуры»).</summary>
    private static IComputeColor GlowOf(MaterialLook look)
    {
        IComputeColor color = new ComputeColor(new Color4(look.Emission, 1f));
        return look.EmissionMap is null ? color
            : new ComputeBinaryColor(Sampled(look.EmissionMap, look.Tiling), color, BinaryOperator.Multiply);
    }

    private static MaterialAttributes Describe(MaterialLook look)
    {
        var parts = new MaterialAttributes { CullMode = look.TwoSided ? CullMode.None : CullMode.Back };
        if (look.Style == "Unlit")
            parts.Emissive = new MaterialEmissiveMapFeature(ColorOf(look)) { Intensity = new ComputeFloat(1), UseAlpha = true };
        else Light(parts, look);
        parts.Displacement = look.Graph?.Offset;
        if (look.Tessellation > 0)
            parts.Tessellation = new MaterialTessellationFlatFeature { TriangleSize = Math.Clamp(look.Tessellation, 2, 200) };
        Transparency(parts, look);
        return parts;
    }

    private static void Light(MaterialAttributes parts, MaterialLook look)
    {
        var graph = look.Graph;
        parts.Diffuse = new MaterialDiffuseMapFeature(ColorOf(look));
        parts.MicroSurface = new MaterialGlossinessMapFeature(graph?.Number("Roughness") ?? new ComputeFloat(1f - Math.Clamp(look.Roughness, .05f, 1f)));
        parts.Specular = new MaterialMetalnessMapFeature(graph?.Number("Metallic") ?? new ComputeFloat(Math.Clamp(look.Metallic, 0f, 1f)));
        if (CharacterLooks.Describe(parts, look)) { }
        else if (look.Style == "Cloth") parts.DiffuseModel = new OwnLight { Shader = "PgClothLight" };
        else if (look.Style == "Toon") parts.DiffuseModel = new MaterialDiffuseCelShadingModelFeature();
        else
        {
            parts.DiffuseModel = look.Style == "Skin" ? new OwnLight { Shader = "PgSkinLight" } : new MaterialDiffuseLambertModelFeature();
            parts.SpecularModel = new MaterialSpecularMicrofacetModelFeature { Environment = new MaterialSpecularMicrofacetEnvironmentGGXPolynomial() };      // таблицы Stride у нас нет, без неё отражения чёрные
        }
        if (graph?.Color("Normal") is { } bump)
            parts.Surface = new MaterialNormalMapFeature(bump) { ScaleAndBias = true };
        else if (look.Normal is { } normal)
            parts.Surface = new MaterialNormalMapFeature(Bump(normal, look)) { ScaleAndBias = true };
        if (graph?.Color("Emission") is { } glow)
            parts.Emissive = new MaterialEmissiveMapFeature(glow) { Intensity = new ComputeFloat(look.EmissionPower) };
        else if (look.EmissionPower > 0f)
            parts.Emissive = new MaterialEmissiveMapFeature(GlowOf(look)) { Intensity = new ComputeFloat(look.EmissionPower) };
    }

    /// <summary>Слабее — ближе к ровной поверхности (0.5, 0.5, 1).</summary>
    /// <summary>Картинка в материале — с фильтром и повтором из её настроек (пиксель-арт, небо без шва).</summary>
    private static ComputeTextureColor Sampled(Texture texture, float tiling)
    {
        var settings = Assets.TextureLoader.SettingsOf(texture);
        return new ComputeTextureColor(texture)
        {
            Scale = new Vector2(tiling),
            Filtering = settings.Filtering,
            AddressModeU = settings.Address,
            AddressModeV = settings.Address,
        };
    }

    private static IComputeColor Bump(Texture normal, MaterialLook look)
    {
        float k = Math.Clamp(look.NormalStrength, 0, 1);
        var picture = Sampled(normal, look.Tiling);
        if (k >= 1) return picture;
        var flat = new ComputeFloat4(new Vector4(.5f, .5f, 1, 1) * (1 - k));
        return new ComputeBinaryColor(new ComputeBinaryColor(picture, new ComputeFloat4(new Vector4(k)), BinaryOperator.Multiply), flat, BinaryOperator.Add);
    }

    private static void Transparency(MaterialAttributes parts, MaterialLook look)
    {
        var alpha = look.Graph?.Number("Alpha") ?? new ComputeFloat(Math.Clamp(look.Opacity, 0f, 1f));
        if (look.Blend == "Cutout")
            parts.Transparency = new MaterialTransparencyCutoffFeature { Alpha = new ComputeFloat(Math.Clamp(look.Cutoff, 0f, 1f)) };
        else if (look.Blend == "Additive")
            parts.Transparency = new MaterialTransparencyAdditiveFeature { Alpha = alpha };
        else if (look.Blend is "Transparent" or "Alpha" || look.Opacity < 1f)        // «Alpha» — так просят спрайты и плитки
            parts.Transparency = new MaterialTransparencyBlendFeature { Alpha = alpha };
    }
}
