using System.Text.Json;

namespace PG.Editor.Building;

/// <summary>Галочка профиля сборки: «Во весь экран», «VSync», «Зашифровать»…</summary>
public sealed record BuildBox(string Key, string Title, string Tip, bool On);

/// <summary>Форма окна «Сборка игры» — всё, от чего зависит, из чего она собрана. Ответ редактора на build_state, часть form.</summary>
/// <param name="About">Название, версия и автор игры одной строкой.</param>
/// <param name="Profiles">Названия профилей сборки.</param>
/// <param name="Active">Какой профиль выбран.</param>
/// <param name="Targets">Системы: (имя для сборки, подпись).</param>
/// <param name="Target">Выбранная система.</param>
/// <param name="Folder">Куда собирать.</param>
/// <param name="Defines">Scripting Defines через «;».</param>
/// <param name="Sizes">Размеры окна на выбор.</param>
/// <param name="Size">Выбранный размер.</param>
/// <param name="Boxes">Галочки профиля.</param>
/// <param name="AutoGraphics">Графические API — автоматически.</param>
/// <param name="Graphics">Графические API по порядку.</param>
/// <param name="GraphicsOrder">«Игра пробует по порядку: …».</param>
/// <param name="Scenes">Сцены: выбранные по порядку, потом остальные.</param>
/// <param name="First">С какой сцены начинается игра.</param>
public sealed record BuildForm(string About, IReadOnlyList<string> Profiles, int Active, IReadOnlyList<(string Key, string Title)> Targets, string Target,
    string Folder, string Defines, IReadOnlyList<(int Width, int Height)> Sizes, (int Width, int Height) Size, IReadOnlyList<BuildBox> Boxes,
    bool AutoGraphics, IReadOnlyList<CheckItem> Graphics, string GraphicsOrder, IReadOnlyList<CheckItem> Scenes, string First)
{
    private static string Text(JsonElement v) => v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    public static BuildForm Read(JsonElement f)
    {
        var graphics = f.GetProperty("graphics");
        var scenes = f.GetProperty("scenes").EnumerateArray().ToList();
        return new BuildForm(
            Text(f.GetProperty("about")), [.. f.GetProperty("profiles").EnumerateArray().Select(Text)], f.GetProperty("active").GetInt32(),
            [.. f.GetProperty("targets").EnumerateArray().Select(t => (Text(t[0]), Text(t[1])))], Text(f.GetProperty("target")),
            Text(f.GetProperty("folder")), Text(f.GetProperty("defines")),
            [.. f.GetProperty("sizes").EnumerateArray().Select(s => (s[0].GetInt32(), s[1].GetInt32()))],
            (f.GetProperty("size")[0].GetInt32(), f.GetProperty("size")[1].GetInt32()),
            [.. f.GetProperty("boxes").EnumerateArray().Select(b => new BuildBox(Text(b.GetProperty("key")), Text(b.GetProperty("title")), Text(b.GetProperty("tip")), b.GetProperty("on").GetBoolean()))],
            graphics.GetProperty("auto").GetBoolean(),
            [.. graphics.GetProperty("items").EnumerateArray().Select(i => new CheckItem(Text(i.GetProperty("key")), Text(i.GetProperty("title")),
                i.GetProperty("on").GetBoolean(), i.GetProperty("enabled").GetBoolean(), Text(i.GetProperty("tip"))))],
            Text(graphics.GetProperty("order")),
            [.. scenes.Select(s => new CheckItem(Text(s.GetProperty("name")), Text(s.GetProperty("name")), s.GetProperty("on").GetBoolean()))],
            Text(scenes.FirstOrDefault(s => s.GetProperty("first").GetBoolean()) is { ValueKind: JsonValueKind.Object } first ? first.GetProperty("name") : default));
    }

    /// <summary>Строки в новом порядке: ту, что стояла на from, поставить на to.</summary>
    public static List<CheckItem> Reordered(IReadOnlyList<CheckItem> items, int from, int to)
    {
        var moved = items.ToList();
        var item = moved[from];
        moved.RemoveAt(from);
        moved.Insert(to, item);
        return moved;
    }

    /// <summary>Ключи отмеченных строк по порядку; с — с переключённой галочкой у строки key.</summary>
    public static string[] Checked(IReadOnlyList<CheckItem> items, string? key = null, bool on = false) =>
        [.. items.Where(i => i.Enabled && (i.Key == key ? on : i.On)).Select(i => i.Key)];
}

/// <summary>Ход сборки: идёт ли она, что сейчас делается, какая часть пройдена, табличка шейдеров, какие кнопки доступны.</summary>
public sealed record BuildProgress(bool Busy, string Status, float Part, JsonElement? Shaders, bool CanBuild, bool CanRun, bool CanOpen)
{
    public static BuildProgress Read(JsonElement p) => new(
        p.GetProperty("busy").GetBoolean(), p.GetProperty("status").GetString() ?? "", p.GetProperty("part").GetSingle(),
        p.GetProperty("shaders") is { ValueKind: JsonValueKind.Object } shaders ? shaders.Clone() : null,
        p.GetProperty("can_build").GetBoolean(), p.GetProperty("can_run").GetBoolean(), p.GetProperty("can_open").GetBoolean());
}
