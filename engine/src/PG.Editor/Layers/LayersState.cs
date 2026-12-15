using System.Text.Json;

namespace PG.Editor.Layers;

/// <summary>Что показывает окно «Слои и теги» — ответ редактора на команду layers_state.</summary>
/// <param name="Project">Открыт ли проект: без него списки пустые и править нечего.</param>
/// <param name="Fixed">Встроенные слои (Default): видны серыми, их не убрать.</param>
/// <param name="Layers">Слои проекта по порядку.</param>
/// <param name="Tags">Теги проекта.</param>
/// <param name="Ignore">Пары слоёв, которые НЕ сталкиваются; остальные сталкиваются.</param>
public sealed record LayersState(bool Project, IReadOnlyList<string> Fixed, IReadOnlyList<string> Layers, IReadOnlyList<string> Tags,
    IReadOnlyList<(string A, string B)> Ignore)
{
    public static readonly LayersState Empty = new(false, [], [], [], []);

    public static LayersState Read(JsonElement s) => new(
        s.GetProperty("project").GetBoolean(), Names(s.GetProperty("fixed")), Names(s.GetProperty("layers")), Names(s.GetProperty("tags")),
        [.. s.GetProperty("ignore").EnumerateArray().Select(pair => (pair[0].GetString() ?? "", pair[1].GetString() ?? ""))]);

    private static List<string> Names(JsonElement list) => [.. list.EnumerateArray().Select(n => n.GetString() ?? "")];

    /// <summary>Все слои по порядку: встроенные, потом слои проекта — строки таблицы столкновений.</summary>
    public IReadOnlyList<string> AllLayers => [.. Fixed, .. Layers];

    /// <summary>Сталкиваются ли два слоя (порядок в паре не важен).</summary>
    public bool Collides(string a, string b) => !Ignore.Contains((a, b)) && !Ignore.Contains((b, a));
}
