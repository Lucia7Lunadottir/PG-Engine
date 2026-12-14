using System.Numerics;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.InputActions;

/// <summary>
/// Средняя колонка «Управления»: действия, под ними назначения, у составных — их части («Up: W [Клавиатура]»).
/// У каждого действия «＋» справа — добавить назначение. Щелчок по строке — выбрать; правая кнопка — меню строки.
/// <para>
/// Строки строятся заново, только когда поменялись сами действия; выбрали другую строку — меняется лишь подсветка.
/// </para>
/// </summary>
public sealed class InputTree : VisualElement
{
    private const int Indent = 18;

    private readonly ScrollView scroll = new();
    private readonly List<(Where Where, VisualElement Row)> rows = [];
    private IReadOnlyList<ActionRow> shown = [];

    /// <summary>Щёлкнули по строке.</summary>
    public event Action<Where>? Chosen;

    /// <summary>«＋» у действия: какое действие и где показать меню.</summary>
    public event Action<ActionRow, Vector2>? AddWanted;

    /// <summary>Правая кнопка на строке: что это за строка, её действие и где показать меню.</summary>
    public event Action<Where, ActionRow, Vector2>? MenuWanted;

    /// <summary>Строки по порядку: что каждая значит и её текст (для тестов и проверки).</summary>
    public IReadOnlyList<(Where Where, string Text)> Rows => [.. rows.Select(r => (r.Where, r.Row.Q<Label>(className: "in-tree-text")?.text ?? ""))];

    public InputTree()
    {
        AddToClassList("in-tree");
        scroll.AddToClassList("in-tree-scroll");
        Add(scroll);
    }

    public void Show(IReadOnlyList<ActionRow> actions, Where chosen)
    {
        if (!Same(actions, shown))
        {
            shown = actions;
            Rebuild();
        }
        foreach (var (where, row) in rows)
            row.EnableInClassList("in-on", where == chosen);
    }

    private static bool Same(IReadOnlyList<ActionRow> a, IReadOnlyList<ActionRow> b) =>
        a.Count == b.Count && a.Zip(b).All(p => p.First.Id == p.Second.Id && p.First.Name == p.Second.Name && p.First.Kinds.SequenceEqual(p.Second.Kinds)
            && p.First.Bindings.Count == p.Second.Bindings.Count
            && p.First.Bindings.Zip(p.Second.Bindings).All(x => x.First.Title == x.Second.Title && x.First.Parts.SequenceEqual(x.Second.Parts)));

    private void Rebuild()
    {
        scroll.Clear();
        rows.Clear();
        foreach (var action in shown)
        {
            var top = Line(action, new Where(action.Id, -1, ""), action.Name, 0);
            top.AddToClassList("in-action");
            var plus = InputLook.Small("＋", () => { }, EditorWords.Of("input.bind"));
            plus.RegisterCallback<ClickEvent>(_ => AddWanted?.Invoke(action, new Vector2(plus.layout.x, plus.layout.yMax)));
            top.Add(plus);
            for (int number = 0; number < action.Bindings.Count; number++)
            {
                var binding = action.Bindings[number];
                Line(action, new Where(action.Id, number, ""), binding.Title, 1);
                foreach (var part in binding.Parts)
                    Line(action, new Where(action.Id, number, part.Value), part.Title, 2);
            }
        }
    }

    private VisualElement Line(ActionRow action, Where where, string text, int depth)
    {
        var row = new Row();
        row.AddToClassList("in-tree-row");
        row.style.paddingLeft = 8 + depth * Indent;
        var label = new Label(text);
        label.AddToClassList("in-tree-text");
        row.Add(label);
        row.RegisterCallback<ClickEvent>(_ => Chosen?.Invoke(where));
        row.RegisterCallback<ContextClickEvent>(e => MenuWanted?.Invoke(where, action, e.position));
        scroll.Add(row);
        rows.Add((where, row));
        return row;
    }
}
