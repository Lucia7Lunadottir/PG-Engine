using System.Text.Json.Nodes;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.Animators;

/// <summary>
/// Правая часть «Аниматора»: свойства выбранного состояния, группы или переходов выбранной стрелки (их может быть несколько).
/// Форма строится заново, только если поменялось само устройство (выбрали другое, добавили клип или условие): иначе поле,
/// в котором печатают, потеряло бы ввод.
/// </summary>
public sealed class AnimatorSide : ScrollView
{
    private readonly IAnimatorEdits edits;
    private readonly List<SideForm> forms = [];
    private string shape = "?";

    public AnimatorSide(IAnimatorEdits edits)
    {
        this.edits = edits;
        AddToClassList("sm-side");
    }

    /// <summary>Формы, которые сейчас показаны: одна у состояния и группы, по одной на переход у стрелки.</summary>
    public IReadOnlyList<SideForm> Forms => forms;

    public void Show(AnimatorState state)
    {
        var records = Records(state.Side);
        string now = Shape(state, records);
        if (now == shape)
        {
            for (int n = 0; n < forms.Count; n++) forms[n].Update(records[n], state);
            Bindings.Refresh();             // поля скриптов читают значения сами: пусть перечитают из новой записи
            return;
        }
        shape = now;
        Clear();
        forms.Clear();
        string kind = SideForm.Text(state.Side["kind"]);
        foreach (var record in records)
        {
            SideForm form = kind switch
            {
                "state" => new StateForm(edits, record, state),
                "group" => new GroupForm(edits, record, state),
                _ => new TransitionForm(edits, record, state),
            };
            forms.Add(form);
            Add(form);
        }
        if (forms.Count == 0) Add(new HelpBox(EditorWords.Of("animator.hint"), HelpBoxMessageType.Info));
    }

    /// <summary>Записи выбранного: само состояние или группа, либо переходы стрелки; ничего не выбрано — пусто.</summary>
    private static List<JsonObject> Records(JsonObject side) => SideForm.Text(side["kind"]) switch
    {
        "state" or "group" => [side],
        "transition" => [.. side["items"]!.AsArray().Select(item => item!.AsObject())],
        _ => [],
    };

    private static string Shape(AnimatorState state, List<JsonObject> records)
    {
        string parameters = string.Join(',', state.Parameters.Select(p => $"{p.Name}:{p.Type}"));
        return SideForm.Text(state.Side["kind"]) switch
        {
            "state" => StateForm.Shape(records[0], state),
            "group" => GroupForm.Shape(records[0], state),
            "transition" => $"transition|{parameters}|{string.Join('/', records.Select(TransitionForm.Shape))}",
            _ => "",
        };
    }
}
