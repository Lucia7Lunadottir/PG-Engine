using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PG.Editor.Animators;

/// <summary>Плашка на поле «Аниматора»: состояние, группа состояний или одна из тех, что есть всегда.</summary>
/// <param name="Id">id состояния или группы; у постоянных — "entry:", "any", "exit", "up".</param>
/// <param name="Name">Надпись.</param>
/// <param name="X">Где стоит на поле.</param>
/// <param name="Y">Где стоит на поле.</param>
/// <param name="Look">Вид: state, group, entry, any, exit, up.</param>
/// <param name="First">С неё начинает открытая группа (рыжая плашка).</param>
public sealed record StateBox(string Id, string Name, float X, float Y, string Look, bool First)
{
    /// <summary>Entry, Any State, Exit и «наружу»: их нельзя выделить и удалить.</summary>
    public bool Fixed => Look is not ("state" or "group");

    /// <summary>«Наружу»: её место не записывается в файл — его помнит само поле.</summary>
    public bool Pinned => Look == "up";

    public bool IsGroup => Look == "group";

    /// <summary>От неё можно вести стрелку (из Exit и «наружу» — нельзя).</summary>
    public bool Starts => Look is not ("exit" or "up");
}

/// <summary>Стрелка между двумя плашками: все переходы в эту сторону (их id) рисуются одной.</summary>
public sealed record StateArrow(string From, string To, IReadOnlyList<string> Ids);

/// <summary>Параметр контроллера: Float, Int, Bool или Trigger и его значение по умолчанию.</summary>
public sealed record AnimParameter(string Name, string Type, double Default);

/// <summary>Слой контроллера в списке слева: id (запись слоя графа), название, вес и есть ли маска костей.</summary>
public sealed record AnimLayer(string Id, string Name, double Weight, bool Masked);

/// <summary>Всё, что показывает окно «Аниматор», как это прислал редактор (команда animator_state).</summary>
/// <param name="Version">Растёт с каждой переменой: окно не перечитывает всё зря.</param>
/// <param name="View">Растёт, когда показали другое поле (файл, слой, группу): окно покажет его целиком.</param>
/// <param name="Key">Открытый контроллер: путь файла от папки проекта.</param>
/// <param name="Files">Контроллеры проекта: путь и имя для списка.</param>
/// <param name="Open">Контроллер открыт.</param>
/// <param name="Layer">Номер показанного слоя (по порядку; сам слой — <see cref="LayerId"/>).</param>
/// <param name="Layers">Слои контроллера.</param>
/// <param name="Parameters">Параметры контроллера.</param>
/// <param name="Boxes">Плашки открытой группы.</param>
/// <param name="Arrows">Стрелки между ними.</param>
/// <param name="Path">Путь до открытой группы: id и название — «Base Layer › Air».</param>
/// <param name="Side">Свойства выбранного: состояние, группа или переходы стрелки.</param>
/// <param name="Scripts">Скрипты состояний из кода проекта: имя класса → поля.</param>
public sealed record AnimatorState(long Version, long View, string Key, IReadOnlyList<(string Key, string Name)> Files, bool Open, int Layer,
    IReadOnlyList<AnimLayer> Layers, IReadOnlyList<AnimParameter> Parameters, IReadOnlyList<StateBox> Boxes, IReadOnlyList<StateArrow> Arrows,
    IReadOnlyList<(string Key, string Name)> Path, JsonObject Side, JsonElement Scripts)
{
    public static readonly AnimatorState Empty = new(-1, -1, "", [], false, 0, [], [], [], [], [], new JsonObject { ["kind"] = "" }, default);

    public StateBox? Box(string id) => Boxes.FirstOrDefault(b => b.Id == id);

    /// <summary>id показанного слоя; пусто — контроллер не открыт.</summary>
    public string LayerId => Layer < Layers.Count ? Layers[Layer].Id : "";

    /// <summary>Имена параметров этих типов — для списков «Множитель», «Параметр», условий.</summary>
    public List<string> ParametersOf(params string[] types) => [.. Parameters.Where(p => types.Contains(p.Type)).Select(p => p.Name)];

    private static string Text(JsonElement v) => v.GetString() ?? "";

    private static (string, string) Pair(JsonElement v) => (Text(v[0]), Text(v[1]));

    public static AnimatorState Read(JsonElement s) => new(
        s.GetProperty("version").GetInt64(), s.GetProperty("view").GetInt64(), Text(s.GetProperty("key")),
        [.. s.GetProperty("files").EnumerateArray().Select(Pair)], s.GetProperty("open").GetBoolean(), s.GetProperty("number").GetInt32(),
        [.. s.GetProperty("layers").EnumerateArray().Select(OneLayer)],
        [.. s.GetProperty("parameters").EnumerateArray().Select(OneParameter)],
        [.. s.GetProperty("nodes").EnumerateArray().Select(OneBox)],
        [.. s.GetProperty("arrows").EnumerateArray().Select(OneArrow)],
        [.. s.GetProperty("path").EnumerateArray().Select(Pair)],
        JsonNode.Parse(s.GetProperty("side").GetRawText())!.AsObject(), s.GetProperty("scripts").Clone());

    private static AnimLayer OneLayer(JsonElement l) =>
        new(Text(l.GetProperty("id")), Text(l.GetProperty("name")), l.GetProperty("weight").GetDouble(), l.GetProperty("masked").GetBoolean());

    private static AnimParameter OneParameter(JsonElement p) =>
        new(Text(p.GetProperty("name")), Text(p.GetProperty("type")), p.GetProperty("default").GetDouble());

    private static StateBox OneBox(JsonElement n) => new(Text(n.GetProperty("id")), Text(n.GetProperty("name")), n.GetProperty("x").GetSingle(),
        n.GetProperty("y").GetSingle(), Text(n.GetProperty("look")), n.GetProperty("first").GetBoolean());

    private static StateArrow OneArrow(JsonElement a) =>
        new(Text(a.GetProperty("from")), Text(a.GetProperty("to")), [.. a.GetProperty("ids").EnumerateArray().Select(Text)]);
}

/// <summary>Что играет в идущей игре (команда animator_live): полоски на плашках, живые стрелки, значения параметров.</summary>
/// <param name="Version">Версия показанного контроллера: выросла — окну перечитать всё.</param>
/// <param name="On">Игра идёт и рассказывает об аниматоре.</param>
/// <param name="Bars">Плашка → доля полоски от 0 до 1.</param>
/// <param name="Arrows">Стрелки, по которым сейчас идёт переход.</param>
/// <param name="Values">Значения параметров по порядку.</param>
public sealed record AnimatorLive(long Version, bool On, IReadOnlyDictionary<string, float> Bars, IReadOnlySet<(string From, string To)> Arrows,
    IReadOnlyList<double> Values)
{
    public static readonly AnimatorLive Empty = new(-1, false, new Dictionary<string, float>(), new HashSet<(string, string)>(), []);

    public static AnimatorLive Read(JsonElement s) => new(
        s.GetProperty("version").GetInt64(), s.GetProperty("on").GetBoolean(),
        s.GetProperty("bars").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetSingle()),
        s.GetProperty("arrows").EnumerateArray().Select(a => (a[0].GetString() ?? "", a[1].GetString() ?? "")).ToHashSet(),
        [.. s.GetProperty("values").EnumerateArray().Select(v => v.GetDouble())]);
}

/// <summary>
/// Что части окна «Аниматор» просят у окна: команду редактору (animator_… или общую graph_… с её параметрами), меню у точки,
/// список клипов.
/// Части окна сами с редактором не говорят — так их можно проверить без него.
/// </summary>
public interface IAnimatorEdits
{
    /// <summary>Просьба редактору; после неё окно перечитывает, что показать.</summary>
    void Do(string command, Dictionary<string, object?> with);

    /// <summary>Показать меню у точки окна.</summary>
    void ShowMenu(PopupMenu menu, Vector2 at);

    /// <summary>Клипы проекта: значение и подпись.</summary>
    IReadOnlyList<(string Value, string Title)> Clips();
}
