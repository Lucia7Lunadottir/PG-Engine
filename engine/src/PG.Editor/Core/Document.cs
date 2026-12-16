using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>
/// Документ сцены (перенос с editor core/document.py, её 16.12: «работать без Python»): данные по разделам, выделение,
/// история отмены, путь файла. Раздел — {id: запись}, запись — JSON-объект, как в файле.
/// Любая правка идёт через <see cref="Edit"/> или <see cref="Patch"/> — поэтому Ctrl+Z одинаково работает во всех окнах
/// (в Unity это Undo.RecordObject). Окна не спрашивают «что нового» — они подписаны на события Changed и Selected.
/// Записи, отданные в Edit, потом не меняют: ими пользуется отмена. Нужно изменить — берут <see cref="Copy"/>.
/// </summary>
public sealed class Document
{
    private bool quiet;
    private readonly Dictionary<string, HashSet<string>> unsaidChanges = [];
    private readonly HashSet<string> unsaidSelection = [];

    public Document(IRecordRules? rules = null)
    {
        Rules = rules ?? KeepAsIs.Rules;
        Data = Empty();
        Selection = Sections.All.Keys.ToDictionary(s => s, _ => new List<string>());
    }

    /// <summary>Правила содержимого записей (компоненты, узлы): ими чинится файл при загрузке.</summary>
    public IRecordRules Rules { get; }

    /// <summary>{раздел: {id: запись}}.</summary>
    public Dictionary<string, JsonObject> Data { get; private set; }

    /// <summary>{раздел: [id выделенных]}. Выделение не попадает в Ctrl+Z.</summary>
    public Dictionary<string, List<string>> Selection { get; private set; }

    public UndoStack Undo { get; } = new();

    /// <summary>Файл сцены; null — ещё не сохраняли.</summary>
    public string? Path { get; private set; }

    /// <summary>На каком языке показывать игру; пусто — язык игрока.</summary>
    public string Language { get; set; } = "";

    /// <summary>Правка: раздел, какие id изменились.</summary>
    public event Action<string, IReadOnlySet<string>>? Changed;

    /// <summary>В разделе поменялось выделение.</summary>
    public event Action<string>? Selected;

    /// <summary>Открыли другую сцену или новую: перечитать всё.</summary>
    public event Action? Loaded;

    /// <summary>Сохранили под другим именем или открыли файл: заголовок окна.</summary>
    public event Action? PathChanged;

    /// <summary>Записи легли в раздел (правка, отмена, повтор) — ровно что записано: так копия документа у Python-редактора
    /// повторяет его шаг в шаг (DocService).</summary>
    public event Action<string, IReadOnlyDictionary<string, JsonObject?>>? Written;

    private static Dictionary<string, JsonObject> Empty() => Sections.All.Keys.ToDictionary(s => s, _ => new JsonObject());

    // --- правки -------------------------------------------------------------------------------------
    /// <summary>
    /// changes: {id: новая запись или null — удалить}. merge — одинаковая метка склеивает подряд идущие правки
    /// (перетаскивание) в одну отмену. Ничего не поменялось — в историю не попадает (force — всё равно).
    /// </summary>
    public void Edit(string text, string section, IReadOnlyDictionary<string, JsonObject?> changes, object? merge = null, bool force = false)
    {
        var items = Data[section];
        var before = changes.Keys.ToDictionary(i => i, i => items[i] as JsonObject);
        var after = changes.ToDictionary(c => c.Key, c => c.Value);
        if (force || before.Any(b => !JsonNode.DeepEquals(b.Value, after[b.Key])))
            Undo.Push(new EditStep(this, text, section, before, after, merge));
    }

    /// <summary>Изменить одно значение: keys — путь внутри записи.</summary>
    public void Patch(string text, string section, string id, IReadOnlyList<string> keys, JsonNode? value, object? merge = null)
    {
        var record = Copy(section, id);
        if (keys.Count == 0) throw new ArgumentException("empty path", nameof(keys));
        JsonObject at = record;
        foreach (var key in keys.Take(keys.Count - 1))
        {
            if (at[key] is not JsonObject next) at[key] = next = new JsonObject();
            at = next;
        }
        at[keys[^1]] = value?.DeepClone();
        Edit(text, section, new Dictionary<string, JsonObject?> { [id] = record }, merge);
    }

    /// <summary>Глубокая копия записи: её можно менять как угодно и потом отдать в Edit.</summary>
    public JsonObject Copy(string section, string id) => (JsonObject)Data[section][id]!.DeepClone();

    /// <summary>Положить записи в раздел (null — удалить), сказать окнам, снять выделение с удалённых. Только для шагов отмены.</summary>
    internal void Write(string section, IReadOnlyDictionary<string, JsonObject?> values)
    {
        var items = Data[section];
        foreach (var (id, value) in values)
        {
            if (value is null)
            {
                items.Remove(id);
                continue;
            }
            // запись из истории кладётся та же, без копии (5 МБ земли — на каждую правку кисти): записи не меняют на месте,
            // правят через Copy; узел, ещё сидящий в другом JSON (просьба редактора), — копируется.
            // Как у словаря Python: старая запись меняется на своём месте (порядок объектов в файле тот же), новая — в конец
            if (ReferenceEquals(items[id], value)) continue;
            items[id] = value.Parent is null ? value : value.DeepClone();
        }
        Written?.Invoke(section, values);
        TellChanged(section, [.. values.Keys]);
        var kept = Selection[section].Where(items.ContainsKey).ToList();
        if (kept.Count != Selection[section].Count) Select(section, kept);
    }

    /// <summary>
    /// Подложить записи без шага истории и без событий: их Python-редактор положил в свою копию мимо правки (открытый клип,
    /// контроллер, материал). Следующая правка тогда помнит их как «до» — и Ctrl+Z вернёт их, а не удалит.
    /// </summary>
    public void Seed(string section, IReadOnlyDictionary<string, JsonObject?> records)
    {
        foreach (var (id, record) in records)
        {
            if (record is null) Data[section].Remove(id);
            else Data[section][id] = record.Parent is null ? record : record.DeepClone();
        }
    }

    // --- много правок разом -------------------------------------------------------------------------
    /// <summary>Дальше пойдёт много правок: окна узнают о них разом, в Release.</summary>
    public void Hold() => quiet = true;

    /// <summary>Конец пачки правок после Hold: разослать накопленные Changed и Selected по одному разу.</summary>
    public void Release()
    {
        quiet = false;
        var changes = unsaidChanges.ToList();
        var chosen = unsaidSelection.ToList();
        unsaidChanges.Clear();
        unsaidSelection.Clear();
        foreach (var (section, ids) in changes) Changed?.Invoke(section, ids);
        foreach (var section in chosen) Selected?.Invoke(section);
    }

    private void TellChanged(string section, HashSet<string> ids)
    {
        if (!quiet)
        {
            Changed?.Invoke(section, ids);
            return;
        }
        if (!unsaidChanges.TryGetValue(section, out var all)) unsaidChanges[section] = all = [];
        all.UnionWith(ids);
    }

    /// <summary>Выделить записи раздела (как Selection.objects).</summary>
    public void Select(string section, IEnumerable<string> ids)
    {
        var list = ids.ToList();
        if (list.SequenceEqual(Selection[section])) return;
        Selection[section] = list;
        if (quiet) unsaidSelection.Add(section);
        else Selected?.Invoke(section);
    }

    private static double Order(JsonNode? record) => Section.Number(record?["order"]) ?? 0;

    /// <summary>Записи раздела по полю order — порядок в «Иерархии» (при равных — как лежат).</summary>
    public List<(string Id, JsonObject Record)> Ordered(string section) =>
        [.. Data[section].Select(e => (e.Key, (JsonObject)e.Value!)).OrderBy(e => Order(e.Item2))];

    /// <summary>order для новой записи: в самый конец списка.</summary>
    public double NextOrder(string section) => (Data[section].Count == 0 ? 0 : Data[section].Max(e => Order(e.Value))) + 1;

    /// <summary>Число order так, как его записал бы Python: целое, если все order целые (max(...) + 1), иначе дробное.</summary>
    public static JsonNode OrderValue(double order, bool whole) => whole ? JsonValue.Create((long)order) : JsonValue.Create(order);

    /// <summary>Все ли order раздела целые (тогда и следующие целые).</summary>
    public bool WholeOrders(string section) => Data[section].All(e => e.Value?["order"] is not JsonValue v || v.ToJsonString().IndexOfAny(['.', 'e', 'E']) < 0);

    /// <summary>Удалить записи вместе с зависимыми (у объекта сцены — с детьми). Одна отмена на всё.</summary>
    public void Delete(string text, string section, IEnumerable<string> ids)
    {
        var gone = Sections.All[section].WithDependents(Data[section], ids);
        Edit(text, section, gone.ToDictionary(i => i, _ => (JsonObject?)null));
    }

    /// <summary>Ctrl+D: копии записей рядом с исходными, выделены копии. Возвращает {старый id: новый id}.</summary>
    public Dictionary<string, string> Duplicate(string text, string section, IReadOnlyList<string> ids) => InsertCopies(text, section, Data[section], ids);

    /// <summary>Вставить копии записей items (своих или из буфера обмена) и выделить их.</summary>
    public Dictionary<string, string> InsertCopies(string text, string section, JsonObject items, IReadOnlyList<string> ids)
    {
        var (copies, mapping) = Sections.All[section].Clone(items, ids, NewId);
        double order = NextOrder(section);
        bool whole = WholeOrders(section) && order % 1 == 0;
        foreach (var (_, item) in copies.OrderBy(c => Order(c.Value)).ToList())
        {
            item!["order"] = OrderValue(order, whole);
            order++;
        }
        Edit(text, section, copies.ToDictionary(c => c.Key, c => (JsonObject?)c.Value!.DeepClone()));
        Select(section, ids.Where(mapping.ContainsKey).Select(i => mapping[i]));
        return mapping;
    }

    /// <summary>Новый id записи: 12 случайных букв и цифр (как GUID в Unity, только короче).</summary>
    public static string NewId() => MakeId();

    /// <summary>Откуда берутся id: в сверке с Python-редактором — те же по порядку.</summary>
    public static Func<string> MakeId { get; set; } = () => Guid.NewGuid().ToString("N")[..12];

    // --- файл ---------------------------------------------------------------------------------------
    /// <summary>Заменить всё открытое: новая сцена (data = null) или загруженная. История отмены очищается.</summary>
    public void Reset(Dictionary<string, JsonObject>? data = null, string? path = null)
    {
        Undo.Clear();
        Data = Empty();
        if (data is not null)
            foreach (var (name, items) in data) Data[name] = items;
        Selection = Sections.All.Keys.ToDictionary(s => s, _ => new List<string>());
        Path = path;
        Loaded?.Invoke();
        foreach (var s in Sections.All.Keys) Selected?.Invoke(s);
        PathChanged?.Invoke();
    }

    /// <summary>Сначала файл проверяется целиком и только потом заменяет открытую сцену. Испорчен — FormatException.</summary>
    public void Load(string path) => Reset(SceneFile.Read(File.ReadAllText(path), Rules), path);

    /// <summary>Записать сцену в .pgscene. Разделы, которые живут в своих файлах (материалы…), сюда не идут.</summary>
    public void Save(string path)
    {
        SceneFile.Write(path, Data);
        Path = path;
        Undo.SetClean();
        PathChanged?.Invoke();
    }

    /// <summary>Одна правка в истории: помнит записи «до» и «после» целиком.</summary>
    private sealed class EditStep(Document doc, string text, string section, Dictionary<string, JsonObject?> before, Dictionary<string, JsonObject?> after, object? merge) : IUndoStep
    {
        private Dictionary<string, JsonObject?> after = after;

        public string Text => text;

        public void Redo() => doc.Write(section, after);

        public void Undo() => doc.Write(section, before);

        /// <summary>Склеиваются только правки с той же меткой, того же раздела и тех же записей.</summary>
        public bool Absorb(IUndoStep next)
        {
            if (merge is null || next is not EditStep other || !Equals(other.Merge, merge) || other.Section != section || !other.after.Keys.ToHashSet().SetEquals(after.Keys))
                return false;
            after = other.after;
            return true;
        }

        private object? Merge => merge;

        private string Section => section;
    }
}
