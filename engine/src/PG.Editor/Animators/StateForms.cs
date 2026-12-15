using System.Text.Json.Nodes;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.Animators;

/// <summary>Свойства состояния: название, скорость, множитель скорости, анимации (одна или Blend Tree) и скрипты.</summary>
public sealed class StateForm : SideForm
{
    public StateForm(IAnimatorEdits edits, JsonObject data, AnimatorState state) : base(edits, "state", data, state)
    {
        Name = NameBox(() => Text(Data["name"]), name => Set("name", name));
        Speed = NumberBox(() => Number(Data["speed"], 1), speed => Set("speed", speed, MergeOf("speed")));
        var floats = Plain(state.ParametersOf("Float").Prepend(""));
        SpeedParameter = Pick(floats, () => Text(Data["speedParameter"]), name => Set("speedParameter", name));
        Line("animator.name", Name);
        Line("animator.speed", Speed);
        Line("animator.speed_parameter", SpeedParameter);
        Motions = Part(new MotionBox(edits, data, state));
        Scripts = Part(new StateScripts(edits, "state", data, state));
    }

    public TextField Name { get; }
    public FloatField Speed { get; }
    public DropdownField SpeedParameter { get; }
    public MotionBox Motions { get; }
    public StateScripts Scripts { get; }

    /// <summary>От чего зависит состав формы (а не значения в ней): сменилось — её строят заново.</summary>
    public static string Shape(JsonObject data, AnimatorState state)
    {
        var motions = data["motions"]!.AsArray();
        bool plane = motions.Count > 1 && Text(data["tree"]) != MotionBox.OneParameter;
        string parameters = string.Join(',', state.Parameters.Select(p => $"{p.Name}:{p.Type}"));
        return $"state|{Text(data["id"])}|{motions.Count}|{plane}|{parameters}|{StateScripts.Shape(data, state)}";
    }
}

/// <summary>Свойства группы состояний: название и скрипты.</summary>
public sealed class GroupForm : SideForm
{
    public GroupForm(IAnimatorEdits edits, JsonObject data, AnimatorState state) : base(edits, "group", data, state)
    {
        Name = NameBox(() => Text(Data["name"]), name => Set("name", name));
        Line("animator.name", Name);
        Scripts = Part(new StateScripts(edits, "group", data, state));
    }

    public TextField Name { get; }
    public StateScripts Scripts { get; }

    public static string Shape(JsonObject data, AnimatorState state) => $"group|{Text(data["id"])}|{StateScripts.Shape(data, state)}";
}

/// <summary>
/// Свойства одного перехода: «Idle → Run», время (ждать ли конца клипа, длительность) и условия. У стрелок от группы
/// и от Entry времени нет — только условия.
/// </summary>
public sealed class TransitionForm : SideForm
{
    public TransitionForm(IAnimatorEdits edits, JsonObject data, AnimatorState state) : base(edits, "transition", data, state)
    {
        Add(Title(Text(data["title"])));
        if (Flag(data["timing"])) Timing();
        Add(new Label(EditorWords.Of("animator.conditions")));
        var conditions = Conditions;
        for (int n = 0; n < conditions.Count; n++) Add(ConditionRow(n));
        AddCondition = new Button(Append) { text = EditorWords.Of("animator.add_condition") };
        AddCondition.SetEnabled(state.Parameters.Count > 0);
        Add(AddCondition);
    }

    public Toggle? HasExit { get; private set; }
    public FloatField? Duration { get; private set; }

    /// <summary>Галочка «Можно в себя»; есть только у стрелок из Any State.</summary>
    public Toggle? ToSelf { get; private set; }
    public Button AddCondition { get; }

    private JsonArray Conditions => Data["conditions"]!.AsArray();

    private void Timing()
    {
        HasExit = Check(() => Data["exitTime"] is not null, on => Set("exitTime", on ? .9 : null));
        Line("animator.has_exit", HasExit);
        if (Data["exitTime"] is not null)
            Line("animator.exit_time", NumberBox(() => Number(Data["exitTime"], .9), v => Set("exitTime", v, MergeOf("exitTime")), 0, 100));
        Duration = NumberBox(() => Number(Data["duration"]), v => Set("duration", v, MergeOf("duration")), 0, 60);
        Line("animator.duration", Duration);
        Line("animator.fixed", Check(() => Flag(Data["fixed"]), on => Set("fixed", on)));
        if (!Flag(Data["any"])) return;
        ToSelf = Check(() => Flag(Data["toSelf"]), on => Set("toSelf", on));       // из Any State: войти в состояние, которое уже играет
        Line("animator.to_self", ToSelf);
    }

    /// <summary>Условия без подсказок для окна (type, modes) — так они лежат в файле; change правит одно из них.</summary>
    private JsonArray Changed(int index, Action<JsonObject>? change)
    {
        var list = new JsonArray();
        for (int n = 0; n < Conditions.Count; n++)
        {
            var from = Conditions[n]!.AsObject();
            var one = new JsonObject { ["parameter"] = Text(from["parameter"]), ["mode"] = Text(from["mode"]), ["value"] = Number(from["value"]) };
            if (n == index) change?.Invoke(one);
            list.Add(one);
        }
        return list;
    }

    private void Append()
    {
        if (State.Parameters.Count == 0) return;
        var first = State.Parameters[0];
        var list = Changed(-1, null);
        list.Add(new JsonObject { ["parameter"] = first.Name, ["mode"] = FirstMode(first.Type), ["value"] = 0.0 });
        Set("conditions", list);
    }

    private static string FirstMode(string type) => type switch { "Float" or "Int" => "Greater", _ => "If" };

    /// <summary>Строка условия: параметр, сравнение (у Trigger его нет), число (у Float и Int) и «✕».</summary>
    private Row ConditionRow(int n)
    {
        JsonObject Now() => Conditions[n]!.AsObject();
        string type = Text(Now()["type"]);
        var row = new Row();
        row.AddToClassList("sm-condition");
        var names = Plain(State.Parameters.Select(p => p.Name));
        row.Add(Pick(names, () => Text(Now()["parameter"]), name => Set("conditions", Changed(n, c =>
        {
            c["parameter"] = name;
            c["mode"] = FirstMode(State.Parameters.First(p => p.Name == name).Type);
        }))));
        if (type != "Trigger")
        {
            var modes = Plain(Now()["modes"]!.AsArray().Select(Text));
            row.Add(Pick(modes, () => Text(Now()["mode"]), mode => Set("conditions", Changed(n, c => c["mode"] = mode))));
        }
        if (type is "Float" or "Int")
            row.Add(NumberBox(() => Number(Now()["value"]), v => Set("conditions", Changed(n, c => c["value"] = v), MergeOf($"condition{n}"))));
        row.Add(InputActions.InputLook.Small("✕", () =>
        {
            var list = Changed(-1, null);
            list.RemoveAt(n);
            Set("conditions", list);
        }));
        return row;
    }

    public static string Shape(JsonObject data)
    {
        var conditions = data["conditions"]!.AsArray().Select(c => $"{Text(c!["parameter"])}:{Text(c["type"])}");
        return $"{Text(data["id"])}|{Text(data["title"])}|{Flag(data["timing"])}|{Flag(data["any"])}|{data["exitTime"] is null}|{string.Join(',', conditions)}";
    }
}
