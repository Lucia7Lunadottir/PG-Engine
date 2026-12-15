using System.Numerics;
using System.Text.Json.Nodes;
using PG.Editor.InputActions;
using PG.Editor.Inspector;
using PG.Editor.Timeline;
using PG.UIElements;

namespace PG.Editor.Animators;

/// <summary>
/// Анимации состояния: одна или Blend Tree — несколько клипов, которые смешиваются по параметру (порог у каждого)
/// или по двум параметрам (клипы — точки на поле <see cref="TreeDots"/>, их двигают мышью).
/// </summary>
public sealed class MotionBox : SideForm
{
    /// <summary>Вид дерева «по одному параметру»; остальные — по двум.</summary>
    public const string OneParameter = "Line";
    private static readonly string[] Trees = [OneParameter, "Cartesian", "Directional"];

    public MotionBox(IAnimatorEdits edits, JsonObject data, AnimatorState state) : base(edits, "state", data, state)
    {
        int count = Motions.Count;
        bool plane = count > 1 && Text(data["tree"]) != OneParameter;
        Add(Title(EditorWords.Of(count > 1 ? "animator.tree" : "animator.motion")));
        if (count > 1) Tree(plane);
        if (plane)
        {
            Dots = new TreeDots();
            Dots.Moved += (n, at) => Change(n, m => (m["x"], m["y"]) = (at.X, at.Y));
            Add(Dots);
            ShowDots();
            OnUpdate(ShowDots);
        }
        for (int n = 0; n < count; n++) Motion(n, count > 1, plane);
        Add(new Button(Append) { text = EditorWords.Of("animator.add_motion") });
    }

    /// <summary>Поле с точками клипов; null — дерево по одному параметру или клип один.</summary>
    public TreeDots? Dots { get; }

    public List<DropdownField> Clips { get; } = [];

    private JsonArray Motions => Data["motions"]!.AsArray();

    private void ShowDots() => Dots?.Show([.. Motions.Select(m => new Vector2((float)Number(m!["x"]), (float)Number(m["y"])))]);

    /// <summary>Как смешивать и по каким параметрам.</summary>
    private void Tree(bool plane)
    {
        var kinds = Trees.Select(t => new Choice(t, EditorWords.Of($"animator.tree_{t}"))).ToList();
        Line("animator.tree_kind", Pick(kinds, () => Text(Data["tree"]), tree => Set("tree", tree)));
        var numbers = Plain(State.ParametersOf("Float", "Int").Prepend(""));
        Line(plane ? "animator.parameter_x" : "animator.parameter", Pick(numbers, () => Text(Data["blend"]), name => Set("blend", name)));
        if (plane) Line("animator.parameter_y", Pick(numbers, () => Text(Data["blendY"]), name => Set("blendY", name)));
    }

    /// <summary>Клип и, если их несколько, его место в дереве (порог или X и Y), скорость и «✕».</summary>
    private void Motion(int n, bool many, bool plane)
    {
        JsonNode Now() => Motions[n]!;
        var listed = Edits.Clips();
        var clip = Pick([.. listed.Select(c => new Choice(c.Value, c.Title))], () => Text(Now()["clip"]), value => Change(n, m => m["clip"] = value));
        clip.AddToClassList("sm-clip");
        Clips.Add(clip);
        Add(clip);
        if (!many) return;
        var row = new Row();
        row.AddToClassList("sm-motion");
        if (plane) row.Add(new Label((n + 1).ToString()));
        (string Caption, string Field)[] places = plane ? [("X", "x"), ("Y", "y")] : [(EditorWords.Of("animator.threshold"), "threshold")];
        foreach (var (caption, field) in places.Append((EditorWords.Of("animator.speed"), "speed")))
        {
            row.Add(new Label(caption));
            row.Add(NumberBox(() => Number(Now()[field]), v => Change(n, m => m[field] = v, MergeOf($"motion{n}{field}"))));
        }
        row.Add(InputLook.Small("✕", () => Remove(n)));
        Add(row);
    }

    /// <summary>Новый список клипов, где у клипа index что-то поменяли, — редактору.</summary>
    private void Change(int index, Action<JsonObject> change, string merge = "")
    {
        var list = Motions.DeepClone().AsArray();
        change(list[index]!.AsObject());
        Set("motions", list, merge);
    }

    private void Remove(int index)
    {
        var list = Motions.DeepClone().AsArray();
        list.RemoveAt(index);
        Set("motions", list);
    }

    /// <summary>Ещё один клип: его порог — на единицу дальше самого дальнего.</summary>
    private void Append()
    {
        var list = Motions.DeepClone().AsArray();
        double top = list.Count == 0 ? -1 : list.Max(m => Number(m!["threshold"]));
        list.Add(new JsonObject { ["clip"] = "", ["threshold"] = top + 1, ["speed"] = 1.0, ["x"] = 0.0, ["y"] = 0.0 });
        Set("motions", list);
    }
}

/// <summary>
/// Клипы Blend Tree по двум параметрам — точки на поле с осями. Точку тянут мышью; новое место сообщается, когда её отпустили.
/// </summary>
public sealed class TreeDots : VisualElement
{
    private const float Dot = 6;
    private const float Edge = 18;

    private List<Vector2> places = [];
    private float reach = 1;
    private int held = -1;

    public TreeDots()
    {
        AddToClassList("sm-dots");
        RegisterCallback<PointerDownEvent>(e => Down(e.localPosition));
        RegisterCallback<PointerMoveEvent>(e => { if (e.pressed) Drag(e.localPosition); });
        RegisterCallback<PointerUpEvent>(_ => Up());
        RegisterCallback<GeometryChangedEvent>(_ => Redraw());
    }

    /// <summary>Точку отпустили: её номер и новое место (в числах параметров).</summary>
    public event Action<int, Vector2>? Moved;

    public IReadOnlyList<Vector2> Places => places;

    public void Show(List<Vector2> shown)
    {
        if (held >= 0) return;                  // пока точку тянут, её место — у мыши
        places = shown;
        reach = Math.Max(1, shown.Count == 0 ? 1 : shown.Max(p => Math.Max(MathF.Abs(p.X), MathF.Abs(p.Y))));
        Redraw();
    }

    private float Scale => (Math.Min(layout.width, layout.height) / 2 - Edge) / reach;

    /// <summary>Где на элементе стоит точка с такими числами: середина — ноль, Y растёт вверх.</summary>
    public Vector2 Spot(Vector2 place) => new(layout.width / 2 + place.X * Scale, layout.height / 2 - place.Y * Scale);

    private void Down(Vector2 at)
    {
        held = -1;
        float best = Dot * 3;
        for (int n = 0; n < places.Count; n++)
        {
            var away = Spot(places[n]) - at;
            float far = MathF.Abs(away.X) + MathF.Abs(away.Y);
            if (far < best) (held, best) = (n, far);
        }
        Redraw();
    }

    private void Drag(Vector2 at)
    {
        if (held < 0 || Scale <= 0) return;
        float limit = reach * 1.2f;
        float x = (at.X - layout.width / 2) / Scale;
        float y = (layout.height / 2 - at.Y) / Scale;
        places[held] = new Vector2(MathF.Round(Math.Clamp(x, -limit, limit), 2), MathF.Round(Math.Clamp(y, -limit, limit), 2));
        Redraw();
    }

    private void Up()
    {
        int was = held;
        held = -1;
        if (was >= 0) Moved?.Invoke(was, places[was]);
        Redraw();
    }

    private void Redraw()
    {
        Clear();
        if (layout.width <= 1) return;
        var middle = Spot(Vector2.Zero);
        Add(StripShapes.Box(new Rect(0, middle.Y, layout.width, 1), "sm-axis"));
        Add(StripShapes.Box(new Rect(middle.X, 0, 1, layout.height), "sm-axis"));
        for (int n = 0; n < places.Count; n++)
        {
            var at = Spot(places[n]);
            Add(StripShapes.Box(new Rect(at.X - Dot, at.Y - Dot, 2 * Dot, 2 * Dot), n == held ? "sm-dot sm-dot-held" : "sm-dot"));
            Add(StripShapes.Text(new Rect(at.X + Dot + 3, at.Y - Dot - 12, 30, 16), (n + 1).ToString(), "sm-dot-name"));
        }
    }
}
