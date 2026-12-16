using System.Text.Json;
using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>
/// Документ на C# для Python-редактора, пока тот ещё есть (её 16.12: «работать без Python»): процесс
/// PG.EditorHost --document держит <see cref="Document"/>, а редактор (editor/pg_editor/core/doc_link.py) шлёт ему
/// правки, отмену, загрузку и сохранение и держит у себя копию данных для чтения. Одна строка JSON — просьба, одна — ответ,
/// по порядку. Сам документ никого не спрашивает — поэтому ожидание ответа не может зациклиться.
/// </summary>
public sealed class DocService(TextReader input, TextWriter output, IRecordRules rules)
{
    private readonly Document doc = new(rules);
    private readonly JsonArray writes = [];
    private int written;
    private bool editing;

    public Document Document => doc;

    public void Run()
    {
        doc.Written += (section, values) =>
        {
            written++;
            if (editing) return;            // правку редактор знает сам: 5 МБ земли обратно не гоним
            var records = new JsonObject();
            foreach (var (id, record) in values) records[id] = record?.DeepClone();
            writes.Add(new JsonArray(section, records));
        };
        while (input.ReadLine() is { } line)
        {
            writes.Clear();
            JsonObject reply;
            try
            {
                var m = JsonNode.Parse(line)!.AsObject();
                var what = (string?)m["do"] ?? "";
                editing = what == "edit";
                reply = Do(what, m);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // ошибка одной просьбы — ответом, а не падением процесса: иначе редактор теряет документ целиком
                Console.Error.WriteLine($"document: {e}");
                reply = new JsonObject { ["ok"] = false, ["error"] = $"{e.GetType().Name}: {e.Message}" };
            }
            if ((bool)reply["ok"]!)
            {
                reply["writes"] = editing ? new JsonArray() : writes.DeepClone();
                reply["clean"] = doc.Undo.IsClean;
                reply["count"] = doc.Undo.Count;
                reply["can_undo"] = doc.Undo.CanUndo;
                reply["can_redo"] = doc.Undo.CanRedo;
            }
            output.WriteLine(PyJson.Line(reply));
            output.Flush();
        }
    }

    private JsonObject Do(string what, JsonObject m)
    {
        var ok = new JsonObject { ["ok"] = true };
        switch (what)
        {
            case "edit":
                int before = doc.Undo.Count, index = doc.Undo.Index;
                var sent = m["changes"]!.AsObject();
                var changes = sent.ToDictionary(c => c.Key, c => c.Value as JsonObject);
                sent.Clear();                   // записи отцеплены от просьбы: документ возьмёт их без копии
                var section = (string)m["section"]!;
                if (m["deltas"] is JsonObject deltas)
                {
                    // запись, которую редактор положил в свою копию мимо правки (открытый файл): разницу не к чему приложить —
                    // пусть пришлёт целиком, а не падать
                    var missing = deltas.Select(d => d.Key).Where(id => !doc.Data[section].ContainsKey(id)).ToList();
                    if (missing.Count > 0) return new JsonObject { ["ok"] = false, ["error"] = "missing records", ["missing"] = new JsonArray([.. missing.Select(i => (JsonNode)i)]) };
                    foreach (var (id, steps) in deltas) changes[id] = Apply(doc.Copy(section, id), steps!.AsArray());
                }
                var stamp = Stamp();
                doc.Edit((string?)m["text"] ?? "", section, changes, m["merge"] is { } merge ? merge.ToJsonString() : null, (bool?)m["force"] ?? false);
                ok["pushed"] = Stamp() != stamp;
                break;
            case "seed":
                var seeded = m["records"]!.AsObject();
                var records = seeded.ToDictionary(c => c.Key, c => c.Value as JsonObject);
                seeded.Clear();
                doc.Seed((string)m["section"]!, records);
                break;
            case "undo": doc.Undo.Undo(); break;
            case "redo": doc.Undo.Redo(); break;
            case "begin_macro": doc.Undo.BeginMacro((string?)m["text"] ?? ""); break;
            case "end_macro": doc.Undo.EndMacro(); break;
            case "set_clean": doc.Undo.SetClean(); break;
            case "clear": doc.Undo.Clear(); break;
            case "reset":
                doc.Reset(m["data"] is JsonObject data ? data.ToDictionary(d => d.Key, d => (JsonObject)d.Value!.DeepClone()) : null, (string?)m["path"]);
                break;
            case "load":
                var path = (string)m["path"]!;
                if (m["project"] is JsonObject project && rules is SchemaRules schema) schema.UseProject(project);
                doc.Load(path);
                var all = new JsonObject();
                foreach (var (name, items) in doc.Data) all[name] = items.DeepClone();
                ok["data"] = all;
                break;
            case "save":
                doc.Save((string)m["path"]!);
                break;
            default:
                throw new ArgumentException($"unknown request: {what}");
        }
        return ok;
    }

    /// <summary>
    /// Разница записи от редактора (editor core/doc_link.delta): set — значение по пути, del — убрать ключ, cut — кусок
    /// длинной строки [начало, конец) заменить текстом. Так правка кисти земли не гонит 5 МБ строки целиком.
    /// </summary>
    public static JsonObject Apply(JsonObject record, JsonArray steps)
    {
        foreach (var node in steps)
        {
            var step = node!.AsArray();
            var path = step[1]!.AsArray().Select(k => (string)k!).ToList();
            if ((string)step[0]! == "set" && path.Count == 0)
            {
                record = (JsonObject)step[2]!.DeepClone();
                continue;
            }
            JsonObject at = record;
            foreach (var key in path.Take(path.Count - 1)) at = at[key] as JsonObject ?? throw new FormatException($"no object at {key}");
            var last = path[^1];
            switch ((string)step[0]!)
            {
                case "set":
                    at[last] = step[2]?.DeepClone();
                    break;
                case "del":
                    at.Remove(last);
                    break;
                case "cut":
                    var old = (string?)at[last] ?? throw new FormatException($"no text at {last}");
                    int start = (int)step[2]!, end = (int)step[3]!;
                    at[last] = string.Concat(old.AsSpan(0, start), (string)step[4]!, old.AsSpan(end));
                    break;
                default:
                    throw new FormatException($"unknown step {step[0]}");
            }
        }
        return record;
    }

    /// <summary>Что-то легло в документ: записей стало больше или история сдвинулась (склейка тоже пишет).</summary>
    private int Stamp() => written;
}
