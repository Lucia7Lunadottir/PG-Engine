using System.Text.Json;
using PG.Editor;

namespace PG.EditorHost.Shell;

/// <summary>
/// Ответы окнам редактора внутри процесса хозяина окон — вместо Python (её 16.12: «переноси»). Каждый вопрос, который окна
/// задавали Python (Bridge.Call: «inspected», «profiler_reports»…), получает здесь ответ из ядра на C# (PG.Editor.Core).
/// Что ещё не перенесено — честный отказ с именем вопроса: окно покажет ошибку, а не молча пустоту.
/// План и список вопросов — docs/plan/CSHARP_SHELL.md.
/// </summary>
public sealed class ShellAnswers : IEditorAnswers
{
    private readonly Dictionary<string, Func<Dictionary<string, object?>, object?>> answers = [];

    /// <summary>Что окна прислали хозяину (ошибки, «открыть файл»…): хозяин разбирает это раз в кадр.</summary>
    public Queue<object> Posted { get; } = new();

    public ShellAnswers()
    {
        // профайлер: игра ещё не запускается из хозяина — отчётов нет
        On("profiler_reports", _ => new { run = 0, reports = Array.Empty<object>() });
        // слова редактора на её языке — те же locales/<язык>.json, что у Python (tr)
        On("translate", with => Words.Of(Strings(with, "keys")));
    }

    /// <summary>Научить хозяина отвечать на вопрос окна.</summary>
    public void On(string name, Func<Dictionary<string, object?>, object?> answer) => answers[name] = answer;

    public IEnumerable<string> Known => answers.Keys;

    public JsonElement Answer(string name, Dictionary<string, object?> with)
    {
        if (!answers.TryGetValue(name, out var answer)) throw new EditorException($"«{name}»: в редакторе на C# ещё не перенесено");
        return JsonSerializer.SerializeToElement(answer(with));
    }

    public void Post(object message) => Posted.Enqueue(message);

    /// <summary>Строка из вопроса окна; нет — пусто.</summary>
    public static string Text(Dictionary<string, object?> with, string name) => with.GetValueOrDefault(name) switch
    {
        JsonElement { ValueKind: JsonValueKind.String } json => json.GetString() ?? "",
        null => "",
        var other => other.ToString() ?? "",
    };

    /// <summary>Да/нет из вопроса окна.</summary>
    public static bool Flag(Dictionary<string, object?> with, string name) => with.GetValueOrDefault(name) switch
    {
        bool b => b,
        JsonElement { ValueKind: JsonValueKind.True } => true,
        _ => false,
    };

    private static IEnumerable<string> Strings(Dictionary<string, object?> with, string name) => with.GetValueOrDefault(name) switch
    {
        IEnumerable<string> list => list,
        JsonElement { ValueKind: JsonValueKind.Array } json => json.EnumerateArray().Select(e => e.GetString() ?? ""),
        System.Collections.IEnumerable any => any.Cast<object?>().Select(o => o?.ToString() ?? ""),
        _ => [],
    };

    /// <summary>
    /// Слова редактора: editor/pg_editor/locales/&lt;язык&gt;.json рядом с движком. Язык — системный (LANG), нет такого — английский;
    /// нет слова — английское, нет и его — сам ключ (как tr у Python).
    /// </summary>
    /// <summary>Слова редактора по ключам — и окнам через translate, и хозяину (заголовки групп, наборы).</summary>
    public static Dictionary<string, string> Translate(IEnumerable<string> keys) => Words.Of(keys);

    private static class Words
    {
        private static readonly Lazy<(Dictionary<string, string> Own, Dictionary<string, string> English)> Tables = new(Load);

        public static Dictionary<string, string> Of(IEnumerable<string> keys)
        {
            var (own, english) = Tables.Value;
            return keys.Distinct().ToDictionary(k => k, k => own.GetValueOrDefault(k) ?? english.GetValueOrDefault(k) ?? k);
        }

        private static (Dictionary<string, string>, Dictionary<string, string>) Load()
        {
            var folder = Folder();
            var code = (Environment.GetEnvironmentVariable("LANG") ?? "en").Split('.', '_')[0].ToLowerInvariant();
            return (Read(folder, code), Read(folder, "en"));
        }

        private static Dictionary<string, string> Read(string? folder, string code)
        {
            var path = folder is null ? null : Path.Combine(folder, code + ".json");
            if (path is null || !File.Exists(path)) return [];
            using var json = JsonDocument.Parse(File.ReadAllText(path));
            return json.RootElement.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.String).ToDictionary(p => p.Name, p => p.Value.GetString()!);
        }

        /// <summary>Вверх от сборки движка до папки с editor/pg_editor/locales.</summary>
        private static string? Folder()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
                if (Path.Combine(dir.FullName, "editor", "pg_editor", "locales") is var found && Directory.Exists(found)) return found;
            return null;
        }
    }
}
