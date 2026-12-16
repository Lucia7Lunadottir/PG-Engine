using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PG.Editor.Core;

/// <summary>
/// Animator Controller и Avatar Mask из Unity (.controller и .mask, сохранённые текстом) → .pgcontroller (перенос с editor
/// core/unity/unity_controller.py и unity_mask.py). Переводится: параметры, слои, состояния, стрелки с условиями, Blend Tree
/// по одному и двум параметрам, вложенные автоматы (группы), скрипты состояний (имя класса и поля). Не переводятся Direct
/// Blend Tree и дерево в дереве — о них сообщает список «не перевелось».
/// </summary>
public static partial class UnityController
{
    [GeneratedRegex(@"^--- !u!(\d+) &(-?\d+).*\n", RegexOptions.Multiline)]
    private static partial Regex DocumentRule();

    [GeneratedRegex(@"^guid: (\w+)", RegexOptions.Multiline)]
    private static partial Regex GuidRule();

    [GeneratedRegex(@"^ *- m_Path: ?(.*(?:\n(?! *m_Weight:).*)*)\n *m_Weight: ?([\d.]+)", RegexOptions.Multiline)]
    private static partial Regex MaskRule();

    private static readonly Dictionary<string, string> Kinds = new() { ["1"] = "Float", ["3"] = "Int", ["4"] = "Bool", ["9"] = "Trigger" };
    private static readonly Dictionary<string, string> Modes = new() { ["1"] = "If", ["2"] = "IfNot", ["3"] = "Greater", ["4"] = "Less", ["6"] = "Equals", ["7"] = "NotEqual" };
    private static readonly Dictionary<string, string> TreeKinds = new() { ["0"] = "Line", ["1"] = "Directional", ["2"] = "Directional", ["3"] = "Cartesian" };
    private const string State = "1102", Transition = "1101", Machine = "1107", Entry = "1109", Tree = "206", Controller = "91", Script = "114";
    private const int Depth = 8;

    private static Dictionary<string, string> Guids(IEnumerable<string> roots, string pattern, bool relative, string project)
    {
        var result = new Dictionary<string, string>();
        foreach (var root in roots.Distinct())
        {
            if (!Directory.Exists(root)) continue;
            foreach (var meta in Directory.EnumerateFiles(root, pattern, SearchOption.AllDirectories))
            {
                string text;
                try { text = File.ReadAllText(meta); }
                catch (IOException) { continue; }
                var found = GuidRule().Match(text);
                var file = meta[..^".meta".Length];
                if (found.Success && File.Exists(file))
                    result.TryAdd(found.Groups[1].Value, relative ? Path.GetRelativePath(project, file).Replace('\\', '/') : file);
            }
        }
        return result;
    }

    /// <summary>{номер Unity: путь в проекте} по файлам .anim.meta, скопированным вместе с анимациями.</summary>
    public static Dictionary<string, string> ClipGuids(string project) => Guids([project], "*.anim.meta", true, project);

    /// <summary>{номер Unity: файл маски} по .mask.meta в проекте и в папке Assets контроллера.</summary>
    public static Dictionary<string, string> MaskFiles(string project, string near)
    {
        var home = Path.GetDirectoryName(Path.GetFullPath(near))!;
        for (var p = home; p is not null; p = Path.GetDirectoryName(p))
            if (Path.GetFileName(p) == "Assets") { home = p; break; }
        return Guids([project, home], "*.mask.meta", false, project);
    }

    /// <summary>Отмеченные кости маски или null, если костей в ней нет (Humanoid отмечает части тела).</summary>
    public static List<string>? MaskBones(string path)
    {
        string text;
        try { text = File.ReadAllText(path); }
        catch (IOException) { return null; }
        var found = MaskRule().Matches(text);
        if (found.Count == 0) return null;
        var names = new SortedSet<string>(StringComparer.Ordinal);
        foreach (Match m in found)
        {
            if (double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) <= 0) continue;
            var path0 = string.Join(" ", m.Groups[1].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim('\'', '"');
            var name = path0[(path0.LastIndexOf('/') + 1)..];
            if (name.Length > 0) names.Add(name);
        }
        return [.. names];
    }

    // --- разбор текста Unity --------------------------------------------------------------------------
    private static string Field(string text, string name, string fallback = "")
    {
        var m = Regex.Match(text, $@"^ *-? *{name}: ?(.*)$", RegexOptions.Multiline);
        return m.Success ? m.Groups[1].Value.Trim().Trim('\'', '"') : fallback;
    }

    private static double Number(string text, string name, double fallback = 0) =>
        double.TryParse(Field(text, name, fallback.ToString(CultureInfo.InvariantCulture)), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;

    private static (string Id, string? Guid) Ref(string text, string name)
    {
        var m = Regex.Match(text, $@"^ *-? *{name}: \{{fileID: (-?\d+)(?:, guid: (\w+))?", RegexOptions.Multiline);
        return m.Success ? (m.Groups[1].Value, m.Groups[2].Success ? m.Groups[2].Value : null) : ("0", null);
    }

    private static string Block(string text, string name)
    {
        var m = Regex.Match(text, $@"^( *){name}:[ ]*\n((?:(?:\1-.*|\1  .*)\n?)*)", RegexOptions.Multiline);
        return m.Success ? m.Groups[2].Value : "";
    }

    private static List<string> Items(string block)
    {
        if (block.Trim().Length == 0) return [];
        int indent = block.Length - block.TrimStart(' ').Length;
        return [.. Regex.Split(block, $"^ {{{indent}}}- ", RegexOptions.Multiline).Where(p => p.Trim().Length > 0)];
    }

    private static IEnumerable<string> Ids(string block) => Regex.Matches(block, @"fileID: (-?\d+)").Select(m => m.Groups[1].Value);

    private static JsonNode? ValueOf(string text)
    {
        text = text.Trim().Trim('\'', '"');
        if (text.Contains('.') || text.Contains('e', StringComparison.OrdinalIgnoreCase))
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : text;
        return long.TryParse(text, CultureInfo.InvariantCulture, out var n) ? n : text;
    }

    private static (double, double) Place(string item)
    {
        var at = Regex.Match(item, @"m_Position: \{x: ([-\d.]+), y: ([-\d.]+)");
        return at.Success ? (double.Parse(at.Groups[1].Value, CultureInfo.InvariantCulture), double.Parse(at.Groups[2].Value, CultureInfo.InvariantCulture)) : (0, 0);
    }

    /// <summary>(контроллер, что не перевелось). Не контроллер Unity — FormatException.</summary>
    public static (JsonObject Controller, SortedSet<string> Lost) Convert(string path, string project)
    {
        var reader = new Reader(File.ReadAllText(path), ClipGuids(project), MaskFiles(project, path));
        var result = reader.Read();
        if (reader.Missing.Count > 0) reader.Lost.Add($"{reader.Missing.Count} clips");
        return (result, reader.Lost);
    }

    private sealed class Reader
    {
        private readonly Dictionary<string, (string Kind, string Text)> docs = [];
        private readonly Dictionary<string, string> clips, masks;
        private string root = "0";
        public HashSet<string> Missing { get; } = [];
        public SortedSet<string> Lost { get; } = new(StringComparer.Ordinal);

        public Reader(string text, Dictionary<string, string> clips, Dictionary<string, string> masks)
        {
            var heads = DocumentRule().Matches(text);
            for (int n = 0; n < heads.Count; n++)
            {
                int start = heads[n].Index + heads[n].Length, end = n + 1 < heads.Count ? heads[n + 1].Index : text.Length;
                docs[heads[n].Groups[2].Value] = (heads[n].Groups[1].Value, text[start..end]);
            }
            this.clips = clips;
            this.masks = masks;
        }

        private string TextOf(string id, string kind) => docs.TryGetValue(id, out var d) && d.Kind == kind ? d.Text : "";

        public JsonObject Read()
        {
            var text = docs.Values.FirstOrDefault(d => d.Kind == Controller).Text
                ?? throw new FormatException("not a Unity animator controller (save it as text: Project Settings → Editor → Force Text)");
            var parameters = new JsonArray();
            foreach (var item in Items(Block(text, "m_AnimatorParameters")))
            {
                var kind = Kinds.GetValueOrDefault(Field(item, "m_Type"), "Float");
                var key = kind switch { "Float" => "m_DefaultFloat", "Int" => "m_DefaultInt", _ => "m_DefaultBool" };
                parameters.Add(new JsonObject { ["name"] = Field(item, "m_Name"), ["type"] = kind, ["default"] = Number(item, key) });
            }
            var layers = new JsonArray([.. Items(Block(text, "m_AnimatorLayers")).Select((item, n) => (JsonNode)Layer(item, n))]);
            if (layers.Count == 0) layers.Add(AnimController.Layer("Base Layer"));
            return new JsonObject { ["parameters"] = parameters, ["layers"] = layers };
        }

        private JsonObject Layer(string item, int number)
        {
            var one = AnimController.Layer(Field(item, "m_Name"), number == 0 ? 1.0 : Number(item, "m_DefaultWeight"));
            var mask = Ref(item, "m_Mask").Guid;
            if (mask is not null && masks.TryGetValue(mask, out var file) && MaskBones(file) is { } bones) one["mask"] = new JsonArray([.. bones.Select(b => (JsonNode)b)]);
            if (mask is not null && one["mask"] is null) Lost.Add($"AvatarMask ({Records.Text(one["name"])})");
            root = Ref(item, "m_StateMachine").Id;
            MachineOf(one, root, "", 0);
            one["default"] = Ref(TextOf(root, Machine), "m_DefaultState").Id;
            return AnimGroups.Clean(one);
        }

        private void MachineOf(JsonObject one, string id, string where, int depth)
        {
            var text = TextOf(id, Machine);
            if (text.Length == 0 || depth > Depth) return;
            foreach (var item in Items(Block(text, "m_ChildStates")))
            {
                var (x, y) = Place(item);
                StateOf(one, Ref(item, "m_State").Id, where, x, y);
            }
            foreach (var r in Ids(Block(text, "m_AnyStateTransitions"))) TransitionOf(one, r, AnimController.Any);
            foreach (var r in Ids(Block(text, "m_EntryTransitions"))) TransitionOf(one, r, AnimGroups.Entry + where);
            var groups = one["groups"]!.AsObject();
            foreach (var item in Items(Block(text, "m_ChildStateMachines")))
            {
                var child = Ref(item, "m_StateMachine").Id;
                var inner = TextOf(child, Machine);
                if (inner.Length == 0 || groups.ContainsKey(child)) continue;
                var (x, y) = Place(item);
                groups[child] = Records.With(AnimGroups.Group(Field(inner, "m_Name"), x, y, where), ("default", Ref(inner, "m_DefaultState").Id), ("behaviours", Scripts(inner)));
                MachineOf(one, child, child, depth + 1);
            }
            string? start = null;                   // стрелки от групп: «first: группа, second: стрелки»
            foreach (Match m in Regex.Matches(Block(text, "m_StateMachineTransitions").Replace("- first", "first"), @"(first: |- )\{fileID: (-?\d+)"))
                if (m.Groups[1].Value == "first: ") start = m.Groups[2].Value;
                else if (start is not null && groups.ContainsKey(start)) TransitionOf(one, m.Groups[2].Value, start);
        }

        private void StateOf(JsonObject one, string id, string where, double x, double y)
        {
            var text = TextOf(id, State);
            if (text.Length == 0) return;
            var (motions, tree) = MotionOf(Ref(text, "m_Motion"), 0);
            bool on = Field(text, "m_SpeedParameterActive") == "1";
            var state = Records.With(AnimController.State(Field(text, "m_Name"), x, y), ("motions", motions));
            foreach (var (k, v) in tree) state[k] = v?.DeepClone();
            state = Records.With(state, ("group", where), ("behaviours", Scripts(text)), ("speed", Number(text, "m_Speed", 1.0)),
                ("speedParameter", on ? Field(text, "m_SpeedParameter") : ""));
            one["states"]![id] = state;
            foreach (var r in Ids(Block(text, "m_Transitions"))) TransitionOf(one, r, id);
        }

        private JsonArray Scripts(string text)
        {
            var result = new JsonArray();
            foreach (var r in Ids(Block(text, "m_StateMachineBehaviours")))
            {
                var body = TextOf(r, Script);
                var name = Field(body, "m_EditorClassIdentifier");
                name = name[(name.LastIndexOf("::", StringComparison.Ordinal) is var at and >= 0 ? at + 2 : 0)..];
                if (name.Length == 0)
                {
                    Lost.Add("StateMachineBehaviour");
                    continue;
                }
                var values = new JsonObject();
                foreach (var line in body[body.IndexOf("m_EditorClassIdentifier", StringComparison.Ordinal)..].Split('\n').Skip(1))
                    if (Regex.Match(line.TrimEnd('\r'), @"^  (\w+): ([^{\[].*)$") is { Success: true } p) values[p.Groups[1].Value] = ValueOf(p.Groups[2].Value);
                result.Add(new JsonObject { ["type"] = name, ["values"] = values });
            }
            return result;
        }

        private (JsonArray Motions, JsonObject Tree) MotionOf((string Id, string? Guid) r, int depth)
        {
            if (r.Guid is not null)
            {
                var clip = clips.GetValueOrDefault(r.Guid, "");
                if (clip.Length == 0) Missing.Add(r.Guid);
                return (new JsonArray(AnimController.Motion(clip)), []);
            }
            var text = TextOf(r.Id, Tree);
            if (text.Length == 0 || depth > Depth) return ([], []);
            var kind = TreeKinds.GetValueOrDefault(Field(text, "m_BlendType", "0"));
            if (kind is null) Lost.Add("Direct Blend Tree");
            var motions = new JsonArray();
            foreach (var item in Items(Block(text, "m_Childs")))
            {
                var (inner, _) = MotionOf(Ref(item, "m_Motion"), depth + 1);
                if (inner.Count > 1) Lost.Add("Blend Tree inside Blend Tree");
                var (x, y) = Place(item);
                motions.Add(AnimController.Motion(inner.Count > 0 ? Records.Text(inner[0]!["clip"]) ?? "" : "", Number(item, "m_Threshold"), Number(item, "m_TimeScale", 1.0), x, y));
            }
            return (motions, new JsonObject { ["tree"] = kind ?? AnimController.Trees[0], ["blend"] = Field(text, "m_BlendParameter"), ["blendY"] = Field(text, "m_BlendParameterY") });
        }

        private void TransitionOf(JsonObject one, string id, string start)
        {
            var text = TextOf(id, Transition) is { Length: > 0 } t ? t : TextOf(id, Entry);
            if (text.Length == 0 || Field(text, "m_Mute") == "1") return;
            var end = Ref(text, "m_DstState").Id;
            var machine = Ref(text, "m_DstStateMachine").Id;
            if (TextOf(end, State).Length == 0)
                end = machine == root ? Ref(TextOf(machine, Machine), "m_DefaultState").Id : TextOf(machine, Machine).Length > 0 ? machine : AnimGroups.Exit;
            var conditions = new JsonArray([.. Items(Block(text, "m_Conditions")).Select(item => (JsonNode)new JsonObject
            {
                ["parameter"] = Field(item, "m_ConditionEvent"), ["mode"] = Modes.GetValueOrDefault(Field(item, "m_ConditionMode"), "If"), ["value"] = Number(item, "m_EventTreshold"),
            })]);
            one["transitions"]!.AsArray().Add(Records.With(AnimController.Transition(start, end), ("conditions", conditions), ("duration", Number(text, "m_TransitionDuration")),
                ("exitTime", Field(text, "m_HasExitTime") == "1" ? Number(text, "m_ExitTime") : null), ("fixed", Field(text, "m_HasFixedDuration") == "1"),
                ("offset", Number(text, "m_TransitionOffset")), ("toSelf", Field(text, "m_CanTransitionToSelf") == "1")));
        }
    }
}
