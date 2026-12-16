# 7. Ассеты и загрузка

Ассет — всё, что игра берёт из файлов: модели, картинки, звуки, материалы, клипы, шейдеры. У каждого два вида:
**исходник** в проекте и **готовый вид** для видеокарты. Перевод — импорт; готовое кэшируют, чтобы не делать дважды.
Ниже — как у нас загружается, кэшируется и перечитывается, по коду.

## 1. Кэш загруженного: `FileCache`

`PG.Rendering/Assets/FileCache.cs` — общий для всех видов ассетов (`AssetLibrary` держит по одному на картинки, карты
нормалей, модели, клипы, материалы…):

```csharp
public sealed class FileCache<T>(ProjectFiles files, Func<string, string, T?> load) where T : class     // (1)
{
    private readonly Dictionary<string, (T? Value, DateTime Time)> loaded = [];                        // (2)

    public T? Get(string name)
    {
        if (loaded.TryGetValue(name, out var known)) return known.Value;                               // (3)
        T? value = null;
        var path = files.Find(name);                                                                   // (4)
        if (path is not null)
        {
            try
            {
                value = load(name, path);                                                              // (5)
            }
            catch (Exception e)     // чужой файл может быть испорчен как угодно, движок из-за него падать не должен
            {
                Console.Error.WriteLine($"{name}: {e.Message}");                                       // (6)
            }
        }
        loaded[name] = (value, TimeOf(path));                                                          // (7)
        return value;
    }

    public bool ForgetChanged()                                                                        // (8)
    {
        var stale = loaded.Where(pair => TimeOf(files.Find(pair.Key)) != pair.Value.Time).Select(pair => pair.Key).ToList();
        stale.ForEach(Forget);
        return stale.Count > 0;
    }
}
```

1. Обобщённый класс: `T` — что хранится (`Texture`, `LoadedModel`…), `load` — как загрузить из файла.
2. Имя файла → загруженное + **время файла** в момент загрузки.
3. Уже загружали — отдать сразу. Одна картинка на 500 объектов грузится один раз.
4. Имя вида «Models/Pony.glb» → полный путь (`ProjectFiles`).
5. Загрузить.
6. Испорченный файл — строка в журнале и `null`, а не падение движка: объект просто без текстуры.
7. Запомнить даже `null` — не пытаться грузить испорченный файл каждый кадр.
8. «Перечитать»: файл пересохранили в Krita или Blender — время на диске другое — забыть. Зовётся, когда окно редактора
   снова активно (`AssetLibrary.Refresh` → `docs/dev/updates/5-files.md`).

## 2. Картинка: файл → текстура с уменьшенными копиями

`PG.Rendering/Assets/TextureLoader.cs`:

```csharp
public static Texture Load(GraphicsDevice device, ReadOnlySpan<byte> file, bool linear = false, TextureSettings? settings = null)
{
    settings ??= new TextureSettings();
    var image = ImageResult.FromMemory(file.ToArray(), ColorComponents.RedGreenBlueAlpha);       // (1)
    if (image.Width > MaxSize || image.Height > MaxSize)
        throw new InvalidDataException($"image is larger than {MaxSize} pixels");                // (2)
    var made = FromPixels(device, image.Data, image.Width, image.Height,
                          linear || settings.Linear, settings.MaxSize, settings.Mipmaps);        // (3)
    ...
}
```

1. PNG, JPEG, BMP, TGA распаковывает **StbImageSharp** в массив RGBA — по 4 байта на точку.
2. Больше 8192 — нельзя (память видеокарты). Исключение поймает `FileCache` (раздел 1, пункт 6).
3. `linear` — в картинке **данные**, а не цвет (карта нормалей): без поправки sRGB.

Уменьшенные копии (mipmaps) — каждая вдвое меньше прошлой, пока не останется 1 точка:

```csharp
private static List<(byte[] Pixels, int Width, int Height)> Mips(byte[] pixels, int width, int height)
{
    var result = new List<(byte[], int, int)> { (pixels, width, height) };
    while (width > 1 || height > 1)
    {
        int w = Math.Max(1, width / 2), h = Math.Max(1, height / 2);
        var small = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            int x0 = Math.Min(x * 2, width - 1), x1 = Math.Min(x0 + 1, width - 1),
                y0 = Math.Min(y * 2, height - 1), y1 = Math.Min(y0 + 1, height - 1);      // (1)
            for (int c = 0; c < 4; c++)
                small[(y * w + x) * 4 + c] = (byte)((pixels[(y0 * width + x0) * 4 + c] + pixels[(y0 * width + x1) * 4 + c]
                                                    + pixels[(y1 * width + x0) * 4 + c] + pixels[(y1 * width + x1) * 4 + c] + 2) / 4);   // (2)
        }
        result.Add((small, w, h));
        (pixels, width, height) = (small, w, h);
    }
    return result;
}
```

1. Четыре точки большой картинки (2 × 2) → одна точка маленькой. `Math.Min` — у нечётного края не выйти за картинку.
2. Среднее четырёх по каждому каналу (R, G, B, A); `+ 2` — округление, а не отбрасывание дробной части. Байты
   усредняются как есть.

Зачем: дерево вдали — 30 точек экрана, а текстура 2048. Без копий каждая точка экрана берёт одну случайную точку
текстуры — рябь. С копиями видеокарта берёт подходящую по размеру.

Цена: всё это — процессор при загрузке. 8 картинок 4096² — секунды. Это одна из причин долгой первой загрузки.

## 3. Модель

Формат движка — **glTF** (`.glb`), читает SharpGLTF (`PG.Rendering/Assets/ModelLoader.cs`). Модель из файла:

```csharp
public sealed record ModelPart(Mesh[] Levels, Material Material, string MaterialName, ShapeBuffer? Shapes);   // часть с одним материалом
public sealed record LoadedModel(IReadOnlyList<ModelPart> Parts, Vector3 Min, Vector3 Max, PoseBank? Poses);   // вся модель
```

- `Levels` — полная сетка и упрощённые (`MeshSimplifier`, meshoptimizer, строятся при загрузке) — для LOD (глава 6).
- `Min`, `Max` — коробка модели: отсечение, импостор, тень.
- `Poses` — кадры анимации, если есть кости (глава 9).

**Импорт.** FBX и OBJ переводит в `.glb` наш код (`PG.Import/Fbx/`, `PG.Import/ObjModels/`): сетки, материалы, кости,
скин, анимации. `.blend` и текстовый FBX — через установленный **Blender** без окна (`PG.Import/Blender.cs`): готовый
`.glb` кладётся рядом и берётся, пока он новее исходника.

## 4. Шейдеры: готовые на диске

`PG.EditorHost/ShaderCache.cs`:

```csharp
public static string Platform => $"{(OperatingSystem.IsWindows() ? "windows" : ...)}-{архитектура}-{Graphics}";   // (1)

public static void Use(string? project)
{
    var folder = project is null ? Shared : Path.Combine(ProjectFolders.Library(project), "Shaders", Platform);   // (2)
    if (folder == current) return;
    try
    {
        Directory.CreateDirectory(folder);
        if (!Fresh) Copy(Stock ?? Shared, folder, Linked && Stock is null);         // (3)
        VirtualFileSystem.RemountFileSystem(Mount, folder);                          // (4)
        current = folder;
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine($"shader cache: {e.Message}");                       // (5)
    }
}
```

1. Готовые шейдеры свои у каждой системы и графического API: SPIR-V у Vulkan, DXBC у Direct3D — например
   `linux-x64-vulkan`.
2. Папка: `Library/Shaders/<платформа>` проекта; без проекта — общий запас `~/.local/share/pg-engine/Shaders`.
3. Скопировать в проект общий запас: новый проект не собирает шейдеры движка заново.
4. Сказать Stride: «твой кэш шейдеров — здесь» (папка `/cache` его виртуальной файловой системы).
5. Нет прав или места — кэш останется прежним, движок не падает.

Имя файла в кэше — **отпечаток содержимого** шейдера, а не время: пересборка движка кэш не сбрасывает. Шейдер, которого
в кэше нет, собирается при **первом показе** материала — отсюда долгие первые кадры.

## 5. Загрузка сцены целиком

`PG.EditorHost/HostGame.cs`, `Reset` — когда редактор присылает всю сцену (открытие, Play):

```csharp
private void Reset(JsonElement m)
{
    ...
    SceneView.Clear();                                                       // (1)
    UseSettings(m);
    if (m.TryGetProperty("project", out var project) && project.GetString() is { } folder)
    {
        Assets.Open(folder);                                                 // (2)
        ShaderCache.Use(Assets.Folder);
    }
    Note("open");
    foreach (var part in Parts)                                              // (3)
    {
        commands.Run(part, m);
        Note(part);
    }
    SceneView.ShowTimes = [];
    SceneView.Apply(m.GetProperty("entities"));                              // (4)
    Note("entities");
    ...
    Console.Error.WriteLine("reset: " + string.Join(", ", steps) + "; components: " + ...);   // (5)
}
```

1. Убрать прошлую сцену.
2. Папка проекта, кэш шейдеров.
3. Части проекта по порядку: `shaders, vfx, materials, models, textures, clips, controllers, actions, prefabs, mixer`.
4. Все объекты: каждому компоненту — его вид `Show` (глава 4). Здесь грузятся модели и картинки (`FileCache.Get`).
5. **Сколько заняла каждая часть** — в журнал движка (с 17.12). Вид строки:
   `reset: open <мс> ms, shaders <мс> ms, …, entities <мс> ms; components: <компонент> <мс> ms, …` — компоненты дольше
   50 мс, от долгого к быстрому. Сразу видно, кто грузится долго.

Замер 17.12 на её Main, энергосбережение: загрузка сцены ~33 с, первый шаг мира 10 с, сборка шейдеров в первых кадрах
~7 с (журнал `first frame N: …`). Заглушек на время загрузки (простая форма, пока модель не готова) пока нет.

## Как сделать своё

- **Новый тип файла**: `FileCache<Твой>` в `AssetLibrary` с функцией загрузки, строка в `AssetLibrary.Refresh`
  (`… | твои.ForgetChanged()`) — тогда «перечитать после правки» работает само.
- **Долгая загрузка**: журнал `reset: …` — какая часть, какой компонент. Дальше — кэш готового на диске (как
  `ShaderCache`, `ClusterCache`), загрузка в фоне с заглушкой или не грузить то, чего не видно.
- **Испорченный файл** не должен ронять движок: исключение внутри `load` ловит `FileCache`.

## Проверить

- Журнал: `reset: …` до и после; второй запуск быстрее первого — кэш работает.
- Пересохранить картинку снаружи, переключиться в редактор — объект показывает новую.
