using System.Text.Json;
using PG.Core;
using Stride.Graphics;

namespace PG.Rendering.Assets;

/// <summary>Модели, картинки и материалы проекта.</summary>
public sealed class AssetLibrary
{
    private readonly ProjectFiles files = new();
    private readonly FileCache<Texture> textures;
    private readonly FileCache<LoadedModel> models;
    private readonly FileCache<JsonDocument> materialFiles;
    private readonly Dictionary<string, JsonElement> edited = [];

    public AssetLibrary(GraphicsDevice device, Materials materials)
    {
        var loader = new ModelLoader(device, materials);
        Materials = materials;
        textures = new(files, (_, path) => TextureLoader.Load(device, File.ReadAllBytes(path)));
        materialFiles = new(files, (_, path) => JsonDocument.Parse(File.ReadAllBytes(path)));
        models = new(files, (name, path) =>
        {
            var model = loader.Load(path);
            ModelLoaded?.Invoke(name, model);
            return model;
        });
    }

    /// <summary>Модель прочитана впервые: редактор узнаёт её размеры.</summary>
    public event Action<string, LoadedModel>? ModelLoaded;

    public Materials Materials { get; }

    public void Open(string project)
    {
        files.Open(project);
        textures.Clear();
        models.Clear();
        materialFiles.Clear();
        edited.Clear();
    }

    /// <summary>Материал правят в редакторе, в файл он ещё не записан.</summary>
    public void Edit(string name, JsonElement values) => edited[name] = values.Clone();

    /// <summary>Проверить, не пересохранили ли файлы в других программах.</summary>
    public bool Refresh() => textures.ForgetChanged() | models.ForgetChanged() | materialFiles.ForgetChanged();

    public LoadedModel? Model(string name) => models.Get(name);

    public MaterialLook? Look(string name)
    {
        if (edited.TryGetValue(name, out var values)) return Read(new ComponentReader(values));
        return materialFiles.Get(name) is { } file ? Read(new ComponentReader(file.RootElement)) : null;
    }

    private MaterialLook Read(ComponentReader c) => new()
    {
        Color = c.Color("Color", System.Numerics.Vector3.One).ToColor(),
        Texture = textures.Get(c.Text("Texture", "")),
        Tiling = c.Float("Tiling", 1f),
        Metallic = c.Float("Metallic", 0f),
        Roughness = c.Float("Roughness", .6f),
        Emission = c.Color("Emission", System.Numerics.Vector3.One).ToColor(),
        EmissionPower = Math.Max(0f, c.Float("EmissionPower", 0f)),
        Opacity = Math.Clamp(c.Float("Opacity", 1f), 0f, 1f),
    };
}
