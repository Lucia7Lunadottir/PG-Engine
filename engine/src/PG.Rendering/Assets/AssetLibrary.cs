using System.Text.Json;
using PG.Core;
using PG.Core.Animation;
using Stride.Graphics;

namespace PG.Rendering.Assets;

/// <summary>Модели, картинки и материалы проекта.</summary>
public sealed class AssetLibrary
{
    private readonly ModelLoader loader;
    private readonly ProjectFiles files = new();
    private readonly FileCache<Texture> textures;
    private readonly FileCache<Texture> maps;           // карты нормалей: в них не цвет
    private readonly GraphFiles graphs;
    private readonly FileCache<LoadedModel> models;
    private readonly FileCache<IReadOnlyList<Clip>> clips;
    private readonly FileCache<JsonDocument> materialFiles;
    private readonly FileCache<JsonDocument> modelFiles;
    private readonly Dictionary<string, JsonElement> edited = [];
    private readonly Dictionary<string, ModelSettings> editedModels = [];
    private readonly Dictionary<string, Clip> editedClips = [];
    private readonly FileCache<JsonDocument> controllerFiles;
    private readonly FileCache<JsonDocument> prefabFiles;
    private readonly Dictionary<string, Controller> editedControllers = [];

    /// <summary>Папка проекта.</summary>
    public string? Folder => files.Folder;

    private readonly GraphicsDevice device;
    private readonly ClipSkeletons skeletons;

    public AssetLibrary(GraphicsDevice device, Materials materials)
    {
        this.device = device;
        loader = new ModelLoader(device, materials);
        Materials = materials;
        textures = new(files, (name, path) => TextureLoader.Load(device, GameFiles.ReadAllBytes(path), settings: TextureSettingsOf(name)));
        maps = new(files, (name, path) => TextureLoader.Load(device, GameFiles.ReadAllBytes(path), linear: true, settings: TextureSettingsOf(name)));
        graphs = new GraphFiles(files);
        Vfx = new VfxFiles(files, materials.Shaders);
        skeletons = new ClipSkeletons(files, Settings);
        clips = new(files, (name, path) => [.. ClipFiles.Read(path, Settings(name).Chains).Select(skeletons.Own)]);       // .anim — со скелетом своей модели
        materialFiles = new(files, (_, path) => JsonDocument.Parse(GameFiles.ReadAllBytes(path)));
        controllerFiles = new(files, (_, path) => JsonDocument.Parse(GameFiles.ReadAllBytes(path)));
        prefabFiles = new(files, (_, path) => JsonDocument.Parse(GameFiles.ReadAllBytes(path)));
        modelFiles = new(files, (_, path) => OurJson(GameFiles.ReadAllBytes(path)));
        models = new(files, (name, path) =>
        {
            var model = loader.Load(path, Settings(name));
            ModelLoaded?.Invoke(name, model);
            return model;
        });
    }

    /// <summary>Модель прочитана впервые: редактор узнаёт её размеры.</summary>
    public event Action<string, LoadedModel>? ModelLoaded;

    public Materials Materials { get; }

    /// <summary>Эффекты VFX Graph.</summary>
    public VfxFiles Vfx { get; }

    /// <summary>Файл префаба (.pgprefab) как JSON; null — нет или испорчен. Нужен лесу: дерево-префаб.</summary>
    public JsonElement? Prefab(string name) => name.Length > 0 && prefabFiles.Get(name) is { } doc ? doc.RootElement : null;

    public void Open(string project)
    {
        files.Open(project);
        videos?.Dispose();
        videos = null;
        textures.Clear();
        maps.Clear();
        graphs.Clear();
        Vfx.Clear();
        models.Clear();
        clips.Clear();
        skeletons.Forget();
        materialFiles.Clear();
        modelFiles.Clear();
        edited.Clear();
        editedModels.Clear();
        editedClips.Clear();
        controllerFiles.Clear();
        editedControllers.Clear();
    }

    private readonly Dictionary<string, TextureSettings> editedTextures = [];

    /// <summary>Настройки картинки правят в редакторе: она перечитывается с ними, материалы с ней пересобираются.</summary>
    public void EditTexture(string name, JsonElement values)
    {
        editedTextures[name] = TextureSettings.Read(values);
        var old = new[] { textures.Peek(name), maps.Peek(name) }.OfType<Texture>().ToHashSet();
        textures.Forget(name);
        maps.Forget(name);
        Materials.Forget(old);
    }

    /// <summary>Настройки картинки: правка в редакторе, иначе паспорт .meta («import»), иначе обычные.</summary>
    public TextureSettings TextureSettingsOf(string name)
    {
        if (editedTextures.TryGetValue(name, out var now)) return now;
        if (modelFiles.Get(name + ".meta") is { } meta && meta.RootElement.ValueKind == JsonValueKind.Object && meta.RootElement.TryGetProperty("import", out var values))
            return TextureSettings.Read(values);
        return new TextureSettings();
    }

    /// <summary>Настройки модели правят в редакторе.</summary>
    public void EditModel(string name, JsonElement values)
    {
        var settings = ModelSettings.Read(values);
        if (!settings.SameShape(Settings(name))) models.Forget(name);
        editedModels[name] = settings;
    }

    /// <summary>.meta из Unity (YAML) рядом с клипами — не наш: молча пропускаем, а не пишем ошибку на каждый клип.</summary>
    private static JsonDocument? OurJson(byte[] bytes) =>
        bytes.AsSpan().TrimStart(" \t\r\n\uFEFF"u8) is { Length: > 0 } rest && rest[0] == (byte)'{' ? JsonDocument.Parse(bytes) : null;

    public ModelSettings Settings(string name)
    {
        if (editedModels.TryGetValue(name, out var now)) return now;
        if (modelFiles.Get(name + ".meta") is { } meta && meta.RootElement.ValueKind == JsonValueKind.Object && meta.RootElement.TryGetProperty("import", out var values))
            return ModelSettings.Read(values);
        return modelFiles.Get(name + ".pgmodel") is { } old ? ModelSettings.Read(old.RootElement) : new ModelSettings();
    }

    /// <summary>Материал правят в редакторе, в файл он ещё не записан.</summary>
    public void Edit(string name, JsonElement values) => edited[name] = values.Clone();

    /// <summary>Проверить, не пересохранили ли файлы в других программах.</summary>
    public bool Refresh() => textures.ForgetChanged() | maps.ForgetChanged() | graphs.ForgetChanged() | Vfx.ForgetChanged() | models.ForgetChanged() | materialFiles.ForgetChanged() | prefabFiles.ForgetChanged() | RefreshSettings() | RefreshClips();

    /// <summary>Выгрузить модели и картинки, которых нет в этих объектах. Понадобятся снова — прочитаются снова.</summary>
    public void Trim(IEnumerable<EntityRecord> records, IEnumerable<(string Model, string Material)> inCode)
    {
        HashSet<string> usedModels = [], usedMaterials = [], usedPictures = [];
        foreach (var record in records)
        {
            if (record.Components.TryGetValue("MeshRenderer", out var mesh))
            {
                usedModels.Add(new ComponentReader(mesh).Text("Model", ""));
                usedMaterials.Add(new ComponentReader(mesh).Text("Material", ""));
                if (new ComponentReader(mesh).Json("Materials") is { ValueKind: JsonValueKind.Object } slots)
                    foreach (var slot in slots.EnumerateObject())
                        if (slot.Value.ValueKind == JsonValueKind.String)
                            usedMaterials.Add(slot.Value.GetString()!);
            }
            if (record.Components.TryGetValue("VisualEffect", out var effect) && Vfx.Find(new ComponentReader(effect).Text("Graph", "")) is { } vfx)
                foreach (var output in vfx.Systems.SelectMany(s => s.Outputs))
                {
                    usedModels.Add(output.Model);
                    usedPictures.Add(output.Texture);
                }
            if (record.Components.TryGetValue("Trees", out var trees))
                foreach (var kind in PG.Core.Terrains.TreeKinds.Of(new ComponentReader(trees), Prefab))
                {
                    usedModels.Add(kind.Model);
                    usedMaterials.Add(kind.Material);
                }
            if (record.Components.TryGetValue("Image", out var image))
                usedPictures.Add(new ComponentReader(image).Text("Sprite", ""));
            if (record.Components.TryGetValue("ParticleSystem", out var dust))
            {
                usedPictures.Add(new ComponentReader(dust).Text("Texture", ""));
                usedModels.Add(new ComponentReader(dust).Text("Model", ""));
            }
            if (record.Components.TryGetValue("Terrain", out var land))
                for (int i = 1; i <= TerrainData.Layers; i++)
                    usedPictures.Add(new ComponentReader(land).Text($"Texture{i}", ""));
        }
        foreach (var (model, material) in inCode)
        {
            usedModels.Add(model);
            usedMaterials.Add(material);
        }
        foreach (var model in usedModels) usedMaterials.UnionWith(Settings(model).Materials.Values);
        foreach (var name in usedMaterials)
        {
            var values = edited.TryGetValue(name, out var now) ? now : materialFiles.Get(name)?.RootElement;
            if (values is not { } v) continue;
            var c = new ComponentReader(v);
            usedPictures.UnionWith([c.Text("Texture", ""), c.Text("NormalMap", ""), c.Text("EmissionMap", ""), .. graphs.Pictures(c.Text("Shader", ""), Own(v))]);
        }
        var gone = models.Keep(usedModels);
        var pictures = textures.Keep(usedPictures).Concat(maps.Keep(usedPictures)).Concat(gone.SelectMany(m => m.Textures)).ToHashSet();
        Materials.Forget(pictures);
        foreach (var model in gone) model.Dispose();
        foreach (var picture in pictures) picture.Dispose();
    }

    private bool RefreshSettings()
    {
        bool changed = modelFiles.ForgetChanged();
        if (!changed) return false;
        models.Clear();                     // настройки влияют на то, как модель прочитана
        skeletons.Forget();                 // и цепочки скелета, по которым .anim переносится
        clips.Clear();
        return changed;
    }

    private bool RefreshClips()
    {
        bool changed = clips.ForgetChanged();
        if (changed) models.Clear();        // позы модели посчитаны по старым клипам
        return changed;
    }

    /// <summary>Контроллер анимаций; null — нет такого файла.</summary>
    public Controller? Controller(string name)
    {
        if (editedControllers.TryGetValue(name, out var now)) return now;
        return controllerFiles.Get(name) is { } file ? PG.Core.Animation.Controller.Read(file.RootElement) : null;
    }

    public void EditController(string name, JsonElement values) => editedControllers[name] = PG.Core.Animation.Controller.Read(values);

    /// <summary>Клип правят в окне «Анимация».</summary>
    /// <summary>Тоже со скелетом своей модели, как файл: иначе переведённый из .anim клип в окне играл бы не так, как в игре.</summary>
    public void EditClip(string name, JsonElement values) => editedClips[name] = skeletons.Own(PgClip.Read(name, values));

    /// <summary>«Animations/Walk.anim» или «Models/Pony.glb#Walk»; без названия — первый клип файла.</summary>
    /// <summary>Для журнала первых кадров: мс на чтение клипов (вместе с уже прочитанными — почти 0) (17.12).</summary>
    public static long ClipMs;

    public Clip? Clip(string name)
    {
        if (editedClips.TryGetValue(name, out var now)) return now;
        int cut = name.LastIndexOf('#');
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        var list = clips.Get(cut < 0 ? name : name[..cut]);
        Interlocked.Add(ref ClipMs, (long)System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        return cut < 0 ? list?.FirstOrDefault() : list?.FirstOrDefault(c => c.Name == name[(cut + 1)..]);
    }

    /// <summary>Полный путь файла проекта; null — нет такого.</summary>
    public string? Find(string name) => files.Find(name);

    /// <summary>Картинка; null — не выбрана или не читается.</summary>
    public Texture? Picture(string name) =>
        PG.Core.Meshes.RuntimeTextures.Is(name) ? CodePictures.Picture(name)
        : VideoFiles.Is(name) ? Videos.Picture(name)
        : textures.Get(name);

    /// <summary>Карта нормалей: читается как данные, без поправки цвета; null — не выбрана или не читается.</summary>
    public Texture? NormalMap(string name) => name.Length == 0 ? null : maps.Get(name);

    /// <summary>Картинки из кода игры (Texture2D): видеокарте уходят после Apply, раз в кадр.</summary>
    public CodePictures CodePictures => codePictures ??= new CodePictures(device);

    private CodePictures? codePictures;

    /// <summary>Текст файла проекта (вычисление .pgcompute); null — нет такого.</summary>
    public string? ReadText(string name) => Find(name) is { } path && PG.Core.GameFiles.Exists(path) ? PG.Core.GameFiles.ReadAllText(path) : null;

    /// <summary>Пиксели файла картинки проекта для кода игры (Texture2D.Load); null — нет файла или не читается.</summary>
    public PG.Core.Meshes.RuntimePicture? ReadPixels(string name)
    {
        if (Find(name) is not { } path || !PG.Core.GameFiles.Exists(path)) return null;
        try
        {
            var image = StbImageSharp.ImageResult.FromMemory(PG.Core.GameFiles.ReadAllBytes(path), StbImageSharp.ColorComponents.RedGreenBlueAlpha);
            var picture = new PG.Core.Meshes.RuntimePicture(image.Width, image.Height);
            picture.Write(image.Data);
            return picture;
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or IOException)
        {
            Console.Error.WriteLine($"[Warning] {name}: {e.Message}");
            return null;
        }
    }

    /// <summary>Видео как картинки: телевизор в сцене, ролик на странице. Кадры обновляет <see cref="VideoFiles.Step"/>.</summary>
    public VideoFiles Videos => videos ??= new VideoFiles(device, files.Find);

    private VideoFiles? videos;

    /// <summary>Раз в кадр: свежие кадры видео — в их текстуры. Видео не было — ничего не стоит.</summary>
    public void StepVideos(Stride.Graphics.CommandList commands, float delta) => videos?.Step(commands, delta);

    /// <summary>Материалы деталей модели. own — материал объекта: он главнее материалов модели.</summary>
    /// <summary>slots — поле Materials у MeshRenderer: материалы отдельных деталей.</summary>
    /// <summary>То же, что MaterialsOf, но описанием, а не готовым материалом: из него запекается impostor. null — материал из файла.</summary>
    public MaterialLook?[] LooksOf(string model, LoadedModel file, string own, ComponentReader slots = default)
    {
        var (look, settings) = (Look(own), Settings(model));
        return [.. file.Parts.Select(part => PartLook(part, settings, look, slots))];
    }

    /// <summary>Запекания impostor: у каждой модели леса и рассыпки (Impostors.cs).</summary>
    public Impostors.Impostors Impostors => field ??= new Impostors.Impostors(device, Materials);

    public Stride.Rendering.Material[] MaterialsOf(string model, LoadedModel file, string own, ComponentReader slots = default)
    {
        var (look, settings) = (Look(own), Settings(model));
        return file.Parts.Select(part => PartLook(part, settings, look, slots) is { } l ? Materials.Create(l) : part.Material).ToArray();
    }

    /// <summary>
    /// Чем покрыта деталь модели: слот объекта, потом общий материал объекта, потом материал из настроек модели.
    /// Слот ищется по ключу «#номер» (ModelPart.Slot); записи до 14.12 — по имени материала или узла. null — тот, что внутри файла.
    /// </summary>
    public MaterialLook? PartLook(ModelPart part, ModelSettings settings, MaterialLook? common, ComponentReader slots)
    {
        if (part.Slot.Length > 0 && slots.Text(part.Slot, "") is { Length: > 0 } keyed && Look(keyed) is { } keyedLook) return keyedLook;
        if (slots.Text(part.MaterialName, "") is { Length: > 0 } own && Look(own) is { } look) return look;
        // слот по узлу модели: так приходят материалы из префабов Unity — по частям, а у ствола своего материала в файле может и не быть
        if (part.Node.Length > 0 && slots.Text(part.Node, "") is { Length: > 0 } byNode && Look(byNode) is { } nodeLook)
            return nodeLook;
        if (common is not null) return common;
        // настройки модели: по имени материала, а у детали без материала — по узлу («Достать материалы», её 12.12)
        bool found = part.Slot.Length > 0 && settings.Materials.TryGetValue(part.Slot, out var link)
            || settings.Materials.TryGetValue(part.MaterialName, out link)
            || part.Node.Length > 0 && settings.Materials.TryGetValue(part.Node, out link);
        return found ? Look(link!) : null;
    }

    public LoadedModel? Model(string name) => models.Get(name);

    private readonly Dictionary<string, LoadedModel> primitives = [];
    /// <summary>Готовая форма: куб, капсула. Живёт, пока живёт движок: их всего девять.</summary>
    public LoadedModel Primitive(string name)
    {
        if (primitives.TryGetValue(name, out var known)) return known;
        if (PG.Core.Meshes.RuntimeMeshes.Get(name) is not { } made) return primitives[name] = loader.Primitive(name);
        ForgetOldRuntimeMeshes();
        return primitives[name] = loader.Runtime(name, made);
    }

    /// <summary>Меши из кода, которые объект уже заменил новыми: вернуть видеопамять. Сразу удалять нельзя — пачка этого кадра ещё рисует.</summary>
    private void ForgetOldRuntimeMeshes()
    {
        foreach (var model in retired) model.Dispose();
        retired.Clear();
        foreach (var name in primitives.Keys.Where(k => PG.Core.Meshes.RuntimeMeshes.Is(k) && !PG.Core.Meshes.RuntimeMeshes.Has(k)).ToList())
        {
            retired.Add(primitives[name]);
            primitives.Remove(name);
        }
    }

    private readonly List<LoadedModel> retired = [];

    public MaterialLook? Look(string name)
    {
        if (edited.TryGetValue(name, out var values)) return Read(values);
        return materialFiles.Get(name) is { } file ? Read(file.RootElement) : null;
    }

    /// <summary>Граф правят на вкладке «Шейдеры».</summary>
    public void EditGraph(string name, JsonElement nodes) => graphs.Edit(name, nodes);

    private static ComponentReader Own(JsonElement material) =>
        Part(material, "Values");

    private static ComponentReader Part(JsonElement material, string name) =>
        new(material.ValueKind == JsonValueKind.Object && material.TryGetProperty(name, out var v) ? v : default);

    private MaterialLook Read(JsonElement json)
    {
        var c = new ComponentReader(json);
        return graphs.Look(c.Text("Shader", ""), Own(json), Part(json, "Surface"), (file, linear) => linear ? maps.Get(file) : Picture(file)) ?? Plain(c);
    }

    private MaterialLook Plain(ComponentReader c)
    {
        var (hair, eye) = CharacterLooks.Read(c.Float, (f, v) => c.Color(f, v).ToColor(), c.Text);
        return new MaterialLook
    {
        Look = c.Text("Look", "Realistic"),
        Hair = hair,
        Eye = eye,
        Normal = maps.Get(c.Text("NormalMap", "")),
        NormalStrength = c.Float("NormalStrength", 1f),
        Style = c.Text("Style", "Lit"),
        Blend = c.Text("Blend", "Opaque"),
        Cutoff = c.Float("Cutoff", .5f),
        TwoSided = c.Bool("TwoSided", false),
        Scatter = c.Color("ScatterColor", new(1, .3f, .2f)).ToColor(),
        ScatterPower = c.Float("ScatterPower", .5f),
        Outline = Math.Max(0, c.Float("Outline", 0)),
        Fur = Fur.FurLook.Read(c, maps.Get),         // маска — данные, а не цвет: читается как карта нормалей
        OutlineColor = c.Color("OutlineColor", default).ToColor(),
        Stencil = c.Text("Stencil", "None"),
        StencilBit = (int)c.Float("StencilNumber", 0),
        Color = c.Color("Color", System.Numerics.Vector3.One).ToColor(),
        Texture = Picture(c.Text("Texture", "")),             // и видео: телевизор
        Tiling = c.Float("Tiling", 1f),
        Metallic = c.Float("Metallic", 0f),
        Roughness = c.Float("Roughness", .6f),
        Emission = c.Color("Emission", System.Numerics.Vector3.One).ToColor(),
        EmissionPower = Math.Max(0f, c.Float("EmissionPower", 0f)),
        EmissionMap = Picture(c.Text("EmissionMap", "")),
        Opacity = Math.Clamp(c.Float("Opacity", 1f), 0f, 1f),
    };
    }
}
