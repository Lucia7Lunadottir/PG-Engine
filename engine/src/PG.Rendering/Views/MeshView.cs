using PG.Core;
using PG.Rendering.Animation;
using PG.Rendering.Assets;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Rendering;

namespace PG.Rendering.Views;

/// <summary>Готовая форма или модель из файла.</summary>
public sealed class MeshView(Primitives primitives, AssetLibrary assets, LodSwitch lods, ModelBatches batches) : IComponentView
{
    /// <summary>Так анимация просит у объекта личный материал: чей он и какие поля будет менять.</summary>
    public const string Instance = "_instance", AnimatedFields = "_animated";

    /// <summary>Картинка, которую дал код игры (Renderer.SetTexture): материал объекта берёт её вместо своей.</summary>
    public const string CodeTexture = "_texture";

    public string Component => "MeshRenderer";

    public void Show(Entity entity, ComponentReader c)
    {
        string instance = c.Text(Instance, ""), animated = c.Text(AnimatedFields, "");
        var codeTexture = c.Text(CodeTexture, "");
        MaterialLook? Mine(MaterialLook? look)
        {
            if (look is null) return null;
            if (instance.Length > 0) look = MaterialAnimation.Prepare(look, instance, animated);
            if (codeTexture.Length > 0) look = look with { Texture = assets.Picture(codeTexture) };
            return look;
        }
        var own = Mine(assets.Look(c.Text("Material", "")));      // материал объекта главнее материалов модели
        var name = c.Text("Model", "");
        bool shadows = c.Bool("CastShadows", true);
        if (assets.Model(name) is { } file)
            ShowModel(entity, file, assets.Settings(name), own, new ComponentReader(c.Json("Materials")), shadows, Mine, c.Bool("Impostor", false));
        else ShowPrimitive(entity, c.Text("Mesh", "Cube"), own ?? Mine(Plain(c))!, shadows);
    }

    /// <summary>Одинаковые кубы и капсулы рисуются пачкой. По одной — только прозрачные (их надо рисовать от дальних к ближним) и с графом (он двигает вершины по-своему).</summary>
    private void ShowPrimitive(Entity entity, string shape, MaterialLook look, bool shadows)
    {
        var material = assets.Materials.Create(look);
        shadows &= Materials.Glow(look) == System.Numerics.Vector3.Zero;        // светится целиком: иначе закрыл бы тенью собственную лампу
        if (look is { Blend: "Opaque", Graph: null })
        {
            entity.Add(batches.Create(assets.Primitive(shape), [material], shadows));
            return;
        }
        var model = new Model();
        // меш из кода (MeshData) — у библиотеки; готовая форма — у Primitives
        Add(model, PG.Core.Meshes.RuntimeMeshes.Is(shape) ? assets.Primitive(shape).Parts[0].Levels[0] : primitives.Get(shape), material);
        entity.Add(new ModelComponent(model) { IsShadowCaster = shadows });
    }

    /// <summary>impostor — галочка Impostor (12.12): вдали одиночную модель рисует снимок, как в лесу (TERRAIN.md).</summary>
    private void ShowModel(Entity entity, LoadedModel file, ModelSettings settings, MaterialLook? own, ComponentReader slots, bool shadows, Func<MaterialLook?, MaterialLook?> mine,
        bool impostor = false)
    {
        var looks = file.Parts.Select(part => assets.PartLook(part, settings, own, slots) is { } look ? ReferenceEquals(look, own) ? look : mine(look) : null).ToArray();
        shadows &= !file.Parts.Select((part, i) => looks[i] is { } l ? Materials.Glow(l) : assets.Materials.Glow(part.Material)).All(g => g != System.Numerics.Vector3.Zero);
        if (file.Poses is not null)
        {
            var job = impostor ? assets.Impostors.For(file, looks) : null;
            entity.Add(batches.Create(file, file.Parts.Select((part, i) => looks[i] is { } l ? assets.Materials.Create(l) : part.Material).ToArray(), shadows, job));
            return;
        }
        var box = new BoundingBox(file.Min.ToStride(), file.Max.ToStride());
        var levels = Enumerable.Range(0, file.LevelCount).Select(level =>
        {
            var model = new Model { BoundingBox = box };
            for (int i = 0; i < file.Parts.Count; i++)
            {
                var part = file.Parts[i];
                Add(model, part.Levels[Math.Min(level, part.Levels.Length - 1)], looks[i] is { } look ? assets.Materials.Create(look) : part.Material);
            }
            return model;
        }).ToArray();
        var component = new ModelComponent(levels[0]) { IsShadowCaster = shadows };
        entity.Add(component);
        if (levels.Length > 1 || file.Lod.On)
            lods.Add(component, levels, (file.Max - file.Min).Length() / 2, file.Lod, file.Max - file.Min);
    }

    private static MaterialLook Plain(ComponentReader c) => new()
    {
        Color = c.Color("Color", System.Numerics.Vector3.One).ToColor(),
        Metallic = c.Float("Metallic", 0f),
        Roughness = c.Float("Roughness", .6f),
    };

    private void Add(Model model, Mesh mesh, Material material)
    {
        // одна и та же сетка бывает в разных моделях, а номер материала у неё свой в каждой
        model.Meshes.Add(new Mesh(mesh) { MaterialIndex = model.Materials.Count });
        model.Materials.Add(material);
        if (assets.Materials.OutlineOf(material) is not { } outline) return;
        model.Meshes.Add(new Mesh(mesh) { MaterialIndex = model.Materials.Count });
        model.Materials.Add(outline);
    }
}
