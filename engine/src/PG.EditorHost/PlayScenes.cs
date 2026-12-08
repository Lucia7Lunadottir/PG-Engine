using System.Text.Json;
using PG.Core;
using PG.Rendering;
using PG.Rendering.Assets;

namespace PG.EditorHost;

/// <summary>Сцены идущей игры: загрузка, выгрузка, смена.</summary>
public sealed class PlayScenes(World world, SceneView view, AssetLibrary assets, Messages messages)
{
    private const int CleanAfter = 4;           // кадров после смены: видеокарта успевает дорисовать прежнюю сцену

    private sealed record Coming(SceneOrder Order, Task<Dictionary<string, EntityRecord>?> Reading)
    {
        public List<string>? Models;
        public int Ready;
    }

    private readonly Dictionary<string, HashSet<string>> loaded = [];
    private readonly List<string> names = [];
    private readonly List<Coming> coming = [];
    private string openName = "";
    private Dictionary<string, EntityRecord> open = [];
    private int untilClean;

    /// <summary>Игра ушла из сцены, открытой в редакторе: правки в нём её больше не касаются.</summary>
    public bool LeftEditorScene { get; private set; }

    /// <summary>Объекты появились или исчезли: пусть физика, анимации и камеры узнают.</summary>
    public event Action<IReadOnlyCollection<string>>? Changed;

    /// <summary>Сменилась главная сцена: вот её вкладка «Интерфейс».</summary>
    public event Action<JsonElement>? CanvasShown;

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, JsonElement> canvases = new();

    /// <summary>Пора освободить память от прежней сцены.</summary>
    public event Action? Clean;

    /// <summary>Сцена, открытая в редакторе: с неё игра началась. Несохранённые правки в ней тоже есть.</summary>
    public void Start(string name)
    {
        (openName, open) = (name, view.Records.All.ToDictionary());
        loaded[name] = [.. open.Keys];
        names.Add(name);
        world.LoadedScenes = names;
    }

    public void Ask(SceneOrder order)
    {
        if (order.Action == SceneAction.Unload) Unload(order.Name);
        else if (order.Mode == LoadSceneMode.Additive && (loaded.ContainsKey(order.Name) || coming.Exists(c => c.Order.Name == order.Name))) Finish(order.Load);     // уже здесь
        else if (order.Action == SceneAction.LoadAsync) coming.Add(new Coming(order, Task.Run(() => Read(order.Name))));
        else if (Read(order.Name) is { } records) Show(order, records);
        else Fail(order);
    }

    /// <summary>Раз в кадр: продвинуть загрузки, которые идут сами.</summary>
    public void Step()
    {
        if (untilClean > 0 && --untilClean == 0) Clean?.Invoke();
        for (int i = 0; i < coming.Count; i++)
            if (Advance(coming[i])) coming.RemoveAt(i--);
    }

    /// <summary>true — закончили.</summary>
    private bool Advance(Coming load)
    {
        if (!load.Reading.IsCompleted) return false;
        var order = load.Order;
        if (load.Reading is not { IsCompletedSuccessfully: true, Result: { } records })
        {
            Fail(order);
            return true;
        }
        load.Models ??= ModelsOf(records.Values).ToList();
        if (load.Ready < load.Models.Count)
        {
            assets.Model(load.Models[load.Ready++]);        // по модели за кадр, чтобы игра не вздрагивала
            if (order.Load is { } now) now.Progress = .1f + .8f * load.Ready / load.Models.Count;
            return false;
        }
        if (order.Load is { AllowSceneActivation: false } waits)
        {
            waits.Progress = .9f;
            return false;
        }
        Show(order, records);
        return true;
    }

    private static IEnumerable<string> ModelsOf(IEnumerable<EntityRecord> records) => records
        .Select(r => r.Components.TryGetValue("MeshRenderer", out var mesh) ? new ComponentReader(mesh).Text("Model", "") : "").Where(name => name.Length > 0).Distinct();

    private void Show(SceneOrder order, Dictionary<string, EntityRecord> records)
    {
        var changed = new HashSet<string>();
        if (order.Mode == LoadSceneMode.Single)
        {
            foreach (var id in view.Records.All.Keys.Where(id => !world.IsKept(id)).ToList()) Remove(id, changed);
            loaded.Clear();
            names.Clear();
            LeftEditorScene = true;
            untilClean = CleanAfter;
            Changed?.Invoke(changed);       // сначала забыть прежних: в той же сцене заново у объектов те же id
        }
        var added = records.Where(r => !view.Records.All.ContainsKey(r.Key)).ToDictionary();      // кого сберегли с прошлого раза, второй раз не ставим
        foreach (var (id, record) in added) view.Wake(id, record);
        foreach (var id in added.Keys) view.Join(id);
        view.ShowWorld();
        foreach (var (id, record) in added)
            if (view.Records.IsActive(id)) world.Put(id, record);
        if (order.Mode == LoadSceneMode.Single && canvases.TryGetValue(order.Name, out var canvas)) CanvasShown?.Invoke(canvas);
        loaded[order.Name] = [.. added.Keys];
        names.Add(order.Name);
        Changed?.Invoke(added.Keys);
        Finish(order.Load);
    }

    private void Unload(string name)
    {
        if (names.Count < 2 || !loaded.Remove(name, out var ids)) return;      // единственную сцену убрать нельзя
        names.Remove(name);
        var changed = new HashSet<string>();
        foreach (var id in ids)
            if (view.Records.All.ContainsKey(id) && !world.IsKept(id)) Remove(id, changed);
        view.ShowWorld();
        untilClean = CleanAfter;
        Changed?.Invoke(changed);
    }

    private void Remove(string id, HashSet<string> changed)
    {
        world.Put(id, null);
        world.Copies.Return(id);
        view.Records.Put(id, null);
        view.Remove(id);
        changed.Add(id);
    }

    private static void Finish(SceneLoad? load)
    {
        if (load is not null) (load.Progress, load.IsDone) = (1, true);
    }

    private void Fail(SceneOrder order)
    {
        messages.Send(new { type = "error", key = "play.no_scene", text = order.Name });
        if (order.Load is { } load) (load.Failed, load.IsDone) = (true, true);
    }

    /// <summary>Объекты сцены из файла; null — нет такой или испорчена. Можно звать из другого потока.</summary>
    private Dictionary<string, EntityRecord>? Read(string name)
    {
        if (name == openName) return open;
        try
        {
            if (Find(name) is not { } path) return null;
            using var json = JsonDocument.Parse(File.ReadAllBytes(path));
            canvases[name] = json.RootElement.TryGetProperty("ui", out var ui) ? ui.Clone() : default;
            return json.RootElement.GetProperty("scene").EnumerateObject().ToDictionary(p => p.Name, p => EntityRecord.Parse(p.Value));
        }
        catch (Exception e) when (e is IOException or JsonException or KeyNotFoundException or InvalidOperationException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{name}: {e.Message}");
            return null;
        }
    }

    private string? Find(string name)
    {
        if (assets.Folder is not { } folder || name.Length == 0) return null;
        return Directory.EnumerateFiles(folder, "*.pgscene", SearchOption.AllDirectories).FirstOrDefault(path => Path.GetFileNameWithoutExtension(path) == name);
    }
}
