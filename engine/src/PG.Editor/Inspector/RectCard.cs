using System.Numerics;
using System.Text.Json;
using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>
/// RectTransform: кнопка якорей (картинка) и четыре числа. Что числа значат, зависит от якорей:
/// растянут по оси — отступы Left/Right (Top/Bottom), нет — Pos X и Width (Pos Y и Height). Как rect_card.py.
/// </summary>
public sealed class RectCard : ICustomCard
{
    public static readonly string[] Across = ["Left", "Center", "Right", "Stretch"];
    public static readonly string[] Down = ["Top", "Center", "Bottom", "Stretch"];
    private static readonly Dictionary<string, (float, float)> AcrossValues = new() { ["Left"] = (0, 0), ["Center"] = (.5f, .5f), ["Right"] = (1, 1), ["Stretch"] = (0, 1) };
    private static readonly Dictionary<string, (float, float)> DownValues = new() { ["Top"] = (1, 1), ["Center"] = (.5f, .5f), ["Bottom"] = (0, 0), ["Stretch"] = (0, 1) };

    public string Component => "RectTransform";
    public bool Replaces(string field) => field is "Position" or "Size";

    /// <summary>Значения RectTransform, которые нужны карточке.</summary>
    internal readonly record struct Rect(Vector2 Position, Vector2 Size, Vector2 Pivot, Vector2 Min, Vector2 Max)
    {
        public bool Wide => Min.X != Max.X;
        public bool High => Min.Y != Max.Y;

        /// <summary>Четыре числа и их названия.</summary>
        public (string Name, float Value)[] Four() =>
        [
            Wide ? ("Left", Position.X - Size.X * Pivot.X) : ("Pos X", Position.X),
            High ? ("Top", -(Position.Y + Size.Y * (1 - Pivot.Y))) : ("Pos Y", Position.Y),
            Wide ? ("Right", -(Position.X + Size.X * (1 - Pivot.X))) : ("Width", Size.X),
            High ? ("Bottom", Position.Y - Size.Y * Pivot.Y) : ("Height", Size.Y),
        ];

        /// <summary>Число n поменяли на value: новые место и размер.</summary>
        public (Vector2 Position, Vector2 Size) With(int n, float value)
        {
            float[] position = [Position.X, Position.Y], size = [Size.X, Size.Y], pivot = [Pivot.X, Pivot.Y];
            int axis = n % 2;
            if (!(axis == 0 ? Wide : High))
            {
                (n < 2 ? position : size)[axis] = value;
            }
            else
            {
                float low = position[axis] - size[axis] * pivot[axis], high = low + size[axis];
                if (axis == 0) (low, high) = n == 0 ? (value, high) : (low, -value);
                else (low, high) = n == 1 ? (low, -value) : (value, high);
                size[axis] = high - low;
                position[axis] = low + size[axis] * pivot[axis];
            }
            return (new(position[0], position[1]), new(size[0], size[1]));
        }

        /// <summary>Как называются якоря; null — свои, ни один из готовых.</summary>
        public (string? Across, string? Down) Names()
        {
            (float, float) across = (Min.X, Max.X), down = (Min.Y, Max.Y);
            return (AcrossValues.FirstOrDefault(p => p.Value == across).Key, DownValues.FirstOrDefault(p => p.Value == down).Key);
        }

        public static Rect Read(JsonElement c)
        {
            static Vector2 Two(JsonElement c, string name) => c.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array && v.GetArrayLength() >= 2
                && v[0].ValueKind == JsonValueKind.Number && v[1].ValueKind == JsonValueKind.Number ? new(v[0].GetSingle(), v[1].GetSingle()) : default;
            return new(Two(c, "Position"), Two(c, "Size"), Two(c, "Pivot"), Two(c, "AnchorMin"), Two(c, "AnchorMax"));
        }
    }

    public VisualElement Top(SceneObject target)
    {
        var top = new VisualElement();
        top.AddToClassList("pg-rect");
        top.style.flexDirection = FlexDirection.Column;
        var row = new Row();
        row.AddToClassList("pg-pair");
        var picker = new VisualElement();
        picker.AddToClassList("pg-anchor-grid");
        picker.style.display = DisplayStyle.None;
        var anchors = new Button(() => picker.style.display = picker.style.display.value == DisplayStyle.None ? DisplayStyle.Flex : DisplayStyle.None) { tooltip = EditorWords.Of("ui.anchors") };
        anchors.AddToClassList("pg-anchor-button");
        anchors.Node.Set("type", "anchors");           // редактору (виджеты Qt): своя кнопка-сетка якорей; выбор приходит сюда
        row.Add(anchors);
        var grid = new VisualElement();
        grid.AddToClassList("pg-rect-grid");
        var boxes = new FloatField[4];
        for (int n = 0; n < 4; n++)
        {
            int k = n;
            boxes[n] = new FloatField(" ") { name = $"rect{n}" };      // подпись есть сразу: её текст меняется по якорям
            boxes[n].AddToClassList("pg-rect-number");
            boxes[n].RegisterValueChangedCallback(e =>
            {
                var (position, size) = Now(target).With(k, e.newValue);
                target.SetFields(Component, new() { ["Position"] = position, ["Size"] = size });
            });
            grid.Add(boxes[n]);
        }
        row.Add(grid);
        top.Add(row);
        var snap = new Toggle(EditorWords.Of("ui.snap")) { tooltip = EditorWords.Of("ui.snap_tip") };
        foreach (var down in Down)
        {
            var line = new Row();
            line.AddToClassList("pg-anchor-row");
            foreach (var across in Across)
            {
                var cell = new Button(() =>
                {
                    target.Anchor(across, down, snap.value);
                    picker.style.display = DisplayStyle.None;
                }) { tooltip = $"{across} · {down}" };
                cell.AddToClassList("pg-anchor-cell");
                cell.Add(Icon(across, down));
                line.Add(cell);
            }
            picker.Add(line);
        }
        picker.Add(snap);
        top.Add(picker);
        anchors.Node.Changed += chosen =>               // «Left,Top,true»: якоря и прижать ли (Alt в редакторе)
        {
            var parts = chosen.Split(',');
            if (parts.Length == 3 && Across.Contains(parts[0]) && Down.Contains(parts[1]))
                target.Anchor(parts[0], parts[1], parts[2] == "true");
        };
        void Load()
        {
            var rect = Now(target);
            var four = rect.Four();
            for (int n = 0; n < 4; n++)
            {
                boxes[n].label = four[n].Name;
                boxes[n].SetValueWithoutNotify(MathF.Round(four[n].Value, 3));
            }
            var (across, down) = rect.Names();
            anchors.Node.Set("value", $"{across},{down}");
            anchors.Clear();
            anchors.Add(Icon(across, down));
        }
        Load();
        Bindings.Watch(top, Load);
        return top;
    }

    private Rect Now(SceneObject target) => Rect.Read(target.ComponentValues.GetProperty(Component));

    /// <summary>Картинка якорей: рамка и в ней прямоугольник там, куда привязан элемент; растянутый — на всю сторону.</summary>
    internal static VisualElement Icon(string? across, string? down)
    {
        var frame = new VisualElement();
        frame.AddToClassList("pg-anchor-icon");
        var inner = new VisualElement();
        inner.AddToClassList("pg-anchor-inner");
        (string left, string width) = across switch { "Left" => ("10%", "30%"), "Center" => ("35%", "30%"), "Right" => ("60%", "30%"), "Stretch" => ("10%", "80%"), _ => ("30%", "40%") };
        (string top, string height) = down switch { "Top" => ("10%", "30%"), "Center" => ("35%", "30%"), "Bottom" => ("60%", "30%"), "Stretch" => ("10%", "80%"), _ => ("30%", "40%") };
        inner.Node.SetStyle("left", left);
        inner.Node.SetStyle("width", width);
        inner.Node.SetStyle("top", top);
        inner.Node.SetStyle("height", height);
        if (across is null || down is null) inner.AddToClassList("pg-anchor-custom");
        frame.Add(inner);
        return frame;
    }
}
