using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PG.Import.Unity;

/// <summary>
/// Компоненты Unity → наши, по одному классу на вид. Чего тут нет, перевод называет потерянным.
/// Python-предшественник: core/unity/unity_parts.py. Интерфейс (холсты, кнопки…) — <see cref="UiParts"/>.
/// </summary>
public static class UnityParts
{
    public static readonly IUnityPart[] All =
    [
        new CameraPart(), new LightPart(), new AudioPart(), new ModelPart(), new MeshPart(), new ParticlesPart(), new VolumePart(), new FogPart(),
        new VirtualCameraPart(), new ColliderPart(), new LodGroupPart(),
    ];

    /// <summary>Не нужны у нас вовсе: служебное Unity и URP.</summary>
    public static readonly HashSet<string> QuietKinds = ["4", "224", "222", "33", "199", "81"];

    public static readonly HashSet<string> QuietScripts =
    [
        "UniversalAdditionalLightData", "UniversalAdditionalCameraData", "HierarchyFolderTransform", "SeparatorNameChanger", "ProbeVolumePerSceneData",
        "ProbeVolume", "EventSystem", "InputSystemUIInputModule", "StandaloneInputModule", "CinemachineBrain", "GraphicRaycaster",
        "CanvasScaler",             // его читает перевод Canvas
    ];

    internal static double N(JsonNode? value, double fallback = 0) => UnityYaml.Number(value, fallback);
}

/// <summary>Camera (вид 20): угол обзора, ближняя и дальняя граница.</summary>
public sealed class CameraPart : IUnityPart
{
    public IReadOnlyCollection<string> Kinds => ["20"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data) => parts["Camera"] = new JsonObject
    {
        ["FieldOfView"] = UnityParts.N(data["field of view"], 60), ["Near"] = UnityParts.N(data["near clip plane"], .3), ["Far"] = UnityParts.N(data["far clip plane"], 1000),
    };
}

/// <summary>Light (вид 108): вид света, цвет, сила, дальность, угол прожектора, размер прямоугольной лампы, тени.</summary>
public sealed class LightPart : IUnityPart
{
    private static readonly Dictionary<string, string> Types = new() { ["0"] = "Spot", ["1"] = "Directional", ["2"] = "Point", ["3"] = "Rect" };

    public IReadOnlyCollection<string> Kinds => ["108"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data)
    {
        var shadows = data["m_Shadows"] is JsonObject s ? UnityYaml.Text(s["m_Type"], "0") : "0";
        parts["Light"] = new JsonObject
        {
            ["Type"] = Types.GetValueOrDefault(UnityYaml.Text(data["m_Type"]), "Point"), ["Color"] = UnityColors.Color(data["m_Color"]),
            ["Intensity"] = UnityParts.N(data["m_Intensity"], 1), ["Range"] = UnityParts.N(data["m_Range"], 10), ["Angle"] = UnityParts.N(data["m_SpotAngle"], 30),
            ["CastShadows"] = shadows != "0",
            // «Filter and Temperature» в Unity: цвет — фильтр поверх температуры
            ["Appearance"] = UnityParts.N(data["m_UseColorTemperature"]) > .5 ? "Temperature" : "Color",
            ["Temperature"] = UnityParts.N(data["m_ColorTemperature"], 6570),
        };
        if (data["m_AreaSize"] is JsonObject size)                   // прямоугольная лампа: ширина и высота
        {
            parts["Light"]!["Width"] = UnityParts.N(size["x"], 1);
            parts["Light"]!["Height"] = UnityParts.N(size["y"], 1);
        }
    }
}

/// <summary>AudioSource (вид 82): звук (файл переносится в проект), громкость, петля, 3D и кривая затухания.</summary>
public sealed class AudioPart : IUnityPart
{
    public IReadOnlyCollection<string> Kinds => ["82"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data)
    {
        var clip = ctx.Bring(UnityYaml.Link(data["m_audioClip"]).Guid);
        var curve = (data["panLevelCustomCurve"] as JsonObject)?["m_Curve"] as JsonArray;
        double blend = curve is { Count: > 0 } && curve[0] is JsonObject first ? UnityParts.N(first["value"]) : 0;
        bool loop = UnityParts.N(data["Loop"]) > .5;
        parts["AudioSource"] = new JsonObject
        {
            ["Clip"] = clip, ["Volume"] = UnityParts.N(data["m_Volume"], 1), ["Pitch"] = UnityParts.N(data["m_Pitch"], 1), ["Loop"] = loop,
            ["PlayOnStart"] = UnityParts.N(data["m_PlayOnAwake"], 1) > .5, ["Spatial"] = blend > .5, ["Group"] = loop && blend <= .5 ? "Music" : "Effects",
            ["MinDistance"] = UnityParts.N(data["MinDistance"], 1), ["MaxDistance"] = UnityParts.N(data["MaxDistance"], 500),
        };
    }
}

/// <summary>Вставленная модель (FBX): у нас — MeshRenderer с моделью .glb и материалами её частей.</summary>
public sealed partial class ModelPart : IUnityPart
{
    [GeneratedRegex(@"[_ ]?LOD\d+$", RegexOptions.IgnoreCase)]
    private static partial Regex Level();

    public IReadOnlyCollection<string> Kinds => [UnityGraph.Model];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data)
    {
        var guid = UnityYaml.Text(data["guid"]);
        var model = ctx.Bring(guid);
        if (model.Length == 0)
        {
            ctx.Lose("FBX → .glb (нет Blender?)");
            return;
        }
        var materials = new JsonObject();
        foreach (var (k, v) in ctx.Materials.OfModel(guid)) materials[k] = v;
        foreach (var (k, v) in Parts(ctx, model, data["part_materials"] as JsonObject ?? [])) materials[k] = v;
        parts["MeshRenderer"] = new JsonObject { ["Model"] = model, ["Color"] = "#ffffff", ["Materials"] = materials };
    }

    /// <summary>
    /// Материалы частей по узлам модели: номер рисовальщика Unity → узел (<see cref="FileIds"/>). У своих уровней (_LOD0, _LOD1…)
    /// ключ — имя без уровня: движок так называет часть со всеми её уровнями. Пока — первый слот части.
    /// </summary>
    private static Dictionary<string, string> Parts(SceneContext ctx, string model, JsonObject chosen)
    {
        Dictionary<long, string> nodes;
        try
        {
            nodes = FileIds.RenderersOf(Path.Combine(ctx.Project, model));
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException or ArgumentException or IndexOutOfRangeException or KeyNotFoundException)
        {
            return [];
        }
        var result = new Dictionary<string, string>();
        foreach (var (number, slots) in chosen)
            if (long.TryParse(number, out var id) && nodes.TryGetValue(id, out var node) && slots is JsonObject s && s["0"] is { } first
                && ctx.Materials.Make(UnityYaml.Link(first).Guid) is { Length: > 0 } made)
                result[Level().Replace(node, "")] = made;
        return result;
    }
}

/// <summary>MeshRenderer + MeshFilter: готовая форма Unity или модель целиком.</summary>
public sealed class MeshPart : IUnityPart
{
    private static readonly Dictionary<string, string> BuiltIn = new()
    {
        ["10202"] = "Cube", ["10207"] = "Sphere", ["10208"] = "Capsule", ["10206"] = "Cylinder", ["10209"] = "Plane", ["10210"] = "Plane",
    };

    public IReadOnlyCollection<string> Kinds => ["23"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data)
    {
        var (fileId, guid) = UnityYaml.Link(ctx.Sibling("33")?["m_Mesh"]);
        if (UnityParts.N(data["m_Enabled"], 1) < .5 || ctx.HasScript("VolumetricFog")) return;    // выключенный; у объёма тумана куб — только границы
        var material = data["m_Materials"] is JsonArray { Count: > 0 } list ? ctx.Materials.Make(UnityYaml.Link(list[0]).Guid) : "";
        bool shadows = UnityParts.N(data["m_CastShadows"], 1) > .5;
        if (guid == "0000000000000000e000000000000000" && BuiltIn.TryGetValue(fileId, out var form))
            parts["MeshRenderer"] = new JsonObject { ["Mesh"] = form, ["Material"] = material, ["Color"] = "#ffffff", ["CastShadows"] = shadows };
        else if (guid.Length > 0 && ctx.Bring(guid) is { Length: > 0 } model)
            parts["MeshRenderer"] = new JsonObject { ["Model"] = model, ["Material"] = material, ["Color"] = "#ffffff", ["CastShadows"] = shadows };
        else ctx.Lose("MeshRenderer без своей формы");
    }
}

/// <summary>ParticleSystem (вид 198) вместе с его ParticleSystemRenderer (199).</summary>
public sealed class ParticlesPart : IUnityPart
{
    public IReadOnlyCollection<string> Kinds => ["198"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data)
    {
        var renderer = ctx.Sibling("199") ?? [];
        var schema = ctx.Schema.Of("ParticleSystem");
        parts["ParticleSystem"] = schema.Fill(UnityParticles.Convert(data, renderer, ctx.Looks.Of(renderer), ctx.LostNames, schema).Values);
    }
}

/// <summary>URP Volume: постобработка. Сами настройки лежат в профиле: переводятся позже, пока — что Volume есть.</summary>
public sealed class VolumePart : IUnityPart
{
    public IReadOnlyCollection<string> Scripts => ["Volume"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data) => parts["PostProcessing"] = new JsonObject();
}

/// <summary>Volumetric Fog 2 — наш VolumetricFog, лучи в нём включены.</summary>
public sealed class FogPart : IUnityPart
{
    public IReadOnlyCollection<string> Scripts => ["VolumetricFog"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data) => parts["VolumetricFog"] = new JsonObject { ["Density"] = .02, ["LightRays"] = true };
}

/// <summary>CinemachineCamera (скрипт) → VirtualCamera: приоритет и объектив.</summary>
public sealed class VirtualCameraPart : IUnityPart
{
    public IReadOnlyCollection<string> Scripts => ["CinemachineCamera"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data)
    {
        var lens = data["Lens"] as JsonObject ?? [];
        var priority = data["Priority"] is JsonObject p ? p["m_Value"] : data["Priority"];
        parts["VirtualCamera"] = new JsonObject { ["Priority"] = UnityParts.N(priority, 10), ["FieldOfView"] = UnityParts.N(lens["FieldOfView"], 60) };
    }
}

/// <summary>
/// BoxCollider, SphereCollider, CapsuleCollider (её деревья WWT 10.12: капсула ствола) — наш Collider с Fit = Custom:
/// центр и размер в метрах, как у Unity. Ось Z — наоборот. Капсула у нас стоит вдоль Y: лежащая — коробкой той же длины.
/// </summary>
public sealed class ColliderPart : IUnityPart
{
    public IReadOnlyCollection<string> Kinds => ["65", "135", "136"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data)
    {
        if (UnityParts.N(data["m_Enabled"], 1) < .5 || parts["Collider"] is not null) return;
        var c = UnityYaml.Vector(data["m_Center"]);
        double radius = UnityParts.N(data["m_Radius"], .5), height = UnityParts.N(data["m_Height"], 1);
        int axis = (int)UnityParts.N(data["m_Direction"], 1);
        string shape;
        double[] size;
        if (data.ContainsKey("m_Size")) (shape, size) = ("Box", UnityYaml.Vector(data["m_Size"], fallback: 1));
        else if (data.ContainsKey("m_Height"))
        {
            size = [2 * radius, 2 * radius, 2 * radius];
            size[axis] = Math.Max(height, 2 * radius);
            shape = axis == 1 ? "Capsule" : "Box";
        }
        else (shape, size) = ("Sphere", [2 * radius, 2 * radius, 2 * radius]);
        var collider = ctx.Schema.Of("Collider").Defaults();
        collider["Shape"] = shape;
        collider["Fit"] = "Custom";
        collider["Center"] = new JsonArray(c[0], c[1], -c[2]);
        collider["Size"] = new JsonArray([.. size.Select(v => (JsonNode)v)]);
        collider["IsTrigger"] = UnityParts.N(data["m_IsTrigger"]) > .5;
        parts["Collider"] = collider;
    }
}

/// <summary>LODGroup: пороги уровней. Чья модель — станет ясно, когда будет всё дерево объектов (перевод сцены, Lods).</summary>
public sealed class LodGroupPart : IUnityPart
{
    public IReadOnlyCollection<string> Kinds => ["205"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data) => ctx.LodGroups.Add((parts, UnityLods.FromLodGroup(data)));
}
