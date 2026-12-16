using System.Text.Json;
using PG.Core;

namespace PG.EditorHost;

/// <summary>Что игра делает по просьбе редактора: пауза, клавиши, звук, правки на ходу.</summary>
public sealed partial class PlayGame
{
    protected override void Listen(Commands to)
    {
        to.On("actions", m => With(m, "actions", list => UseActions(list.Clone())));
        to.On("prefabs", m =>
        {
            With(m, "prefabs", UsePrefabs);
            With(m, "data", UseData);
            With(m, "layers", UseLayers);
        });
        to.On("mixer", m =>
        {
            With(m, "groups", UseMixer);
            With(m, "mixer", UseMixer);             // внутри reset
        });
        to.On("sound", m => UseSound(new ComponentReader(m)));
        to.On("input", Hear);
        to.On("watch_input", m => input.Watch(new ComponentReader(m).Bool("on", true)));
        to.On("pause", m =>
        {
            paused = new ComponentReader(m).Bool("on", true);
            if (!paused) LogicTrace.Resume();               // пошли дальше — точки остановки снова ловят
        });
        to.On("step", _ =>
        {
            oneStep = true;
            LogicTrace.Resume();
        });
        to.On("logic_breaks", m =>                          // точки остановки «Логики»: граф → узлы
        {
            var r = new ComponentReader(m);
            if (r.Json("nodes") is { ValueKind: System.Text.Json.JsonValueKind.Array } list)
                LogicTrace.SetBreaks(r.Text("graph", ""), list.EnumerateArray().Select(n => n.GetString() ?? ""));
        });
        to.On("solo", m => Solo(new ComponentReader(m).Text("id", "")));
        to.On("watch", m => watched = new ComponentReader(m).Text("id", ""));
        to.On("controllers", _ => UpdateAnimators());
        to.On("refresh", _ => RereadFiles());
        // «Сцена» показывает этот же мир и в игре (её 16.12: «два мира вместо одного»): вид редактора есть всегда
        editorFields = new FieldAnimation(SceneView, Assets.Materials.Animated, null);
        editor = new EditorView(GraphicsDevice, Scene, SceneView, Assets, editorFields, id => { if (animators is not null) animators.Held = id; }, id => world?.Find(id), PutBack);
        editor.Listen(to);
        tools = new SceneTools.SceneToolHost(SceneView, Messages, () => Assets.Folder, Profiler);          // ручки инструментов «Сцены» рисует движок
        tools.Listen(to);
        ParticleSystems.Chosen = editor.Chosen;         // в режиме редактирования частицы без Play On Awake играют, только пока выделены
        Effects.Chosen = editor.Chosen;
        if (preview) to.On("timeline", m => editTimeline?.Show(m));
    }

    private static void With(JsonElement message, string part, Action<JsonElement> action)
    {
        if (message.TryGetProperty(part, out var value) && value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
            action(value);
    }

    private void UsePrefabs(JsonElement prefabs) => Spawner.Use(prefabs);

    private void UseData(JsonElement files)
    {
        Spawner.Use(files);
        if (world is not null && files.ValueKind == JsonValueKind.Object)
            foreach (var file in files.EnumerateObject()) world.Data.Change(file.Name, file.Value.Clone());
    }

    private void UseLayers(JsonElement json)
    {
        IEnumerable<string[]> Pairs(string name) => json.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Where(p => p.ValueKind == JsonValueKind.Array).Select(p => p.EnumerateArray().Select(x => x.ToString()).ToArray()) : [];
        var names = json.TryGetProperty("layers", out var l) && l.ValueKind == JsonValueKind.Array ? l.EnumerateArray().Select(x => x.ToString()) : [];
        layers = new LayerSet(names, Pairs("ignore").Where(p => p.Length == 2).Select(p => (p[0], p[1])));
        if (world is not null) world.Layers = layers;
    }

    private void UseActions(JsonElement list)
    {
        actions = list;
        world?.Input.Load(list);
    }

    private void Hear(JsonElement state)
    {
        input.Hear(state);
        var c = new ComponentReader(state);
        if (!float.IsNaN(c.Float("x", float.NaN)))
            ui?.Mouse(new System.Numerics.Vector2(c.Float("x", 0), c.Float("y", 0)), input.Holds("Mouse/Left"));
        else ui?.Mouse(null, false);
        var keys = state.TryGetProperty("typed", out var typed) && typed.ValueKind == JsonValueKind.Array ? typed.EnumerateArray().Select(k => k.ToString()) : [];
        ui?.Keyboard(c.Float("wheel", 0), c.Text("text", ""), keys);
    }

    private void RereadFiles()
    {
        languages?.Reload();
        ui?.Reload();
    }

    private void UseMixer(JsonElement groups)
    {
        mixer = groups.Clone();
        sound?.UseMixer(mixer);
    }

    private void UseSound(ComponentReader c)
    {
        (muted, metered) = (c.Bool("muted", muted), c.Bool("meters", metered));
        if (sound is not null) (sound.Muted, sound.Watched) = (muted, metered);
    }

    /// <summary>Игра стоит, а камеру выделили: показать, что видит именно она.</summary>
    private void Solo(string id)
    {
        if (!preview) return;
        solo = id;
        if (cameras is not null) cameras.Solo = id;
    }

    private void UpdateAnimators()
    {
        foreach (var (id, _) in SceneView.Records.With(Animators.Name)) animators?.Update(id);
    }
}
