using System.Globalization;
using System.Numerics;
using System.Text.Json;
using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>
/// Полоска с точками (кривые и градиенты): щелчок по пустому месту ставит точку, точку тянут мышью,
/// под полоской — поля выбранной точки и «✕». Пока тянут — только рисуем; записываем, когда отпустили: одна отмена на одно движение.
/// </summary>
public abstract class KeyStrip<TKey> : VisualElement
{
    protected const float Grab = 8;
    private readonly FieldSlot slot;
    protected readonly VisualElement strip = new();
    protected readonly VisualElement chosenRow = new Row();
    protected List<TKey> keys = [];
    protected int chosen;
    private bool dragging;
    private string shown = "";

    protected KeyStrip(string kind, string label, FieldSlot slot)
    {
        this.slot = slot;
        style.flexDirection = FlexDirection.Column;
        AddToClassList("pg-strip-field");
        // редактору (виджеты Qt): какое это поле, подпись и точки — он покажет свой редактор кривой и вернёт точки сюда
        Node.Set("type", kind);
        Node.Set("title", label);
        Node.Changed += Edited;
        Add(new Label(label));
        strip.AddToClassList("pg-strip");
        strip.RegisterCallback<PointerDownEvent>(e => Down(e.localPosition));
        strip.RegisterCallback<PointerMoveEvent>(e => { if (dragging && e.pressed) Drag(e.localPosition); });
        strip.RegisterCallback<PointerUpEvent>(_ => Up());
        Add(strip);
        chosenRow.AddToClassList("pg-pair");
        Add(chosenRow);
        Load();
        Bindings.Watch(this, Load);
    }

    protected abstract float TimeOf(TKey key);
    /// <summary>Новая точка там, куда щёлкнули.</summary>
    protected abstract TKey Made(Vector2 local, Vector2 size);
    /// <summary>Точку тянут: время по X, у кривой ещё и значение по Y.</summary>
    protected abstract TKey Moved(TKey key, Vector2 local, Vector2 size);
    /// <summary>Близко ли щелчок к точке.</summary>
    protected abstract bool Near(TKey key, Vector2 local, Vector2 size);
    protected abstract List<TKey> Read(JsonElement value);
    protected abstract object Plain(TKey key);
    protected abstract void Paint(Vector2 size);
    protected abstract void ShowChosen();

    private Vector2 Size => new(strip.layout.width, strip.layout.height);

    private void Load()
    {
        if (dragging) return;
        var value = slot.Read();
        if (value.GetRawText() == shown) return;
        shown = value.GetRawText();
        keys = Read(value);
        chosen = Math.Clamp(chosen, 0, Math.Max(0, keys.Count - 1));
        Node.Set("value", shown);
        Redraw();
    }

    /// <summary>Точки поменяли в редакторе (виджет Qt).</summary>
    private void Edited(string text)
    {
        try
        {
            using var json = JsonDocument.Parse(text);
            keys = Read(json.RootElement);
        }
        catch (JsonException)
        {
            return;
        }
        chosen = Math.Clamp(chosen, 0, Math.Max(0, keys.Count - 1));
        slot.Continue(keys.Select(Plain).ToList());         // редактор шлёт точки на каждом движении мыши: одна отмена на движение
        Redraw();
    }

    protected void Redraw()
    {
        strip.Clear();
        Paint(Size);
        chosenRow.Clear();
        if (keys.Count > 0) ShowChosen();
    }

    private void Down(Vector2 local)
    {
        int near = keys.FindIndex(k => Near(k, local, Size));
        if (near < 0)
        {
            keys.Add(Made(local, Size));
            near = keys.Count - 1;
        }
        chosen = near;
        dragging = true;
        Redraw();
    }

    private void Drag(Vector2 local)
    {
        keys[chosen] = Moved(keys[chosen], local, Size);
        Redraw();
    }

    private void Up()
    {
        if (!dragging) return;
        dragging = false;
        Write();
    }

    /// <summary>Записать все точки по порядку времени; выбранная остаётся выбранной.</summary>
    protected void Write(bool continued = false)
    {
        var mine = keys[chosen];
        keys = [.. keys.OrderBy(TimeOf)];
        chosen = keys.IndexOf(mine);
        (continued ? slot.Continue : slot.Write)(keys.Select(Plain).ToList());
    }

    protected void ChangeChosen(TKey key)
    {
        keys[chosen] = key;
        Write(continued: true);                         // печатают время, тянут прозрачность — одна отмена
    }

    protected Button RemoveButton() => new(() =>
    {
        if (keys.Count <= 1) return;                    // хотя бы одна точка остаётся
        keys.RemoveAt(chosen);
        chosen = Math.Max(0, chosen - 1);
        Write();
    }) { text = "✕", tooltip = EditorWords.Of("ramp.remove") };

    protected static float Clamp01(float v) => Math.Clamp(v, 0, 1);

    protected static bool IsNumber(JsonElement v) => v.ValueKind == JsonValueKind.Number;

    /// <summary>Испорченные точки отброшены; не осталось ни одной — одна, как у нового (ramps.clean в редакторе).</summary>
    protected static List<TKey> Fallback(List<TKey> keys, TKey usual) => keys.Count > 0 ? keys : [usual];

    /// <summary>Квадратик внутри полоски: left/top в процентах.</summary>
    protected VisualElement Dot(float x, float y, string className)
    {
        var dot = new VisualElement();
        dot.AddToClassList(className);
        dot.Node.SetStyle("left", Percent(x));
        dot.Node.SetStyle("top", Percent(y));
        strip.Add(dot);
        return dot;
    }

    protected static string Percent(float part) => (part * 100).ToString("0.###", CultureInfo.InvariantCulture) + "%";
}

/// <summary>Кривая (ramp): [[время, значение]]. Сглаживание — как в движке (editor/pg_editor/core/ramps.py).</summary>
public sealed class RampField(string label, FieldSlot slot) : KeyStrip<(float Time, float Value)>("ramp", label, slot)
{
    private const int Columns = 48;

    /// <summary>Верх полоски: не меньше единицы, иначе по самой высокой точке.</summary>
    private float Top => Math.Max(1, keys.Count == 0 ? 1 : keys.Max(k => k.Value) * 1.1f);

    protected override float TimeOf((float Time, float Value) key) => key.Time;
    protected override (float Time, float Value) Made(Vector2 local, Vector2 size) => (Clamp01(local.X / size.X), (1 - Clamp01(local.Y / size.Y)) * Top);
    protected override (float Time, float Value) Moved((float Time, float Value) key, Vector2 local, Vector2 size) => Made(local, size);

    protected override bool Near((float Time, float Value) key, Vector2 local, Vector2 size) =>
        Vector2.Distance(new(key.Time * size.X, (1 - key.Value / Top) * size.Y), local) < Grab;

    protected override List<(float Time, float Value)> Read(JsonElement value) => value.ValueKind != JsonValueKind.Array ? [(0, 1)] :
        Fallback([.. value.EnumerateArray().Where(k => k.ValueKind == JsonValueKind.Array && k.GetArrayLength() == 2 && IsNumber(k[0]) && IsNumber(k[1]))
            .Select(k => (Clamp01(k[0].GetSingle()), k[1].GetSingle())).OrderBy(k => k.Item1)], (0f, 1f));

    protected override object Plain((float Time, float Value) key) => new[] { MathF.Round(key.Time, 4), MathF.Round(key.Value, 4) };

    protected override void Paint(Vector2 size)
    {
        if (keys.Count == 0) return;
        var sorted = keys.OrderBy(k => k.Time).ToList();
        float top = Top;
        for (int i = 0; i < Columns; i++)
        {
            float t = (i + .5f) / Columns, v = At(sorted, t);
            var bar = new VisualElement();
            bar.AddToClassList("pg-ramp-bar");
            bar.Node.SetStyle("left", Percent((float)i / Columns));
            bar.Node.SetStyle("width", Percent(1f / Columns));
            bar.Node.SetStyle("height", Percent(Clamp01(v / top)));
            strip.Add(bar);
        }
        for (int i = 0; i < keys.Count; i++)
            Dot(keys[i].Time, 1 - keys[i].Value / top, i == chosen ? "pg-key-chosen" : "pg-key");
    }

    protected override void ShowChosen()
    {
        var key = keys[chosen];
        var time = new FloatField(EditorWords.Of("ramp.time")) { value = key.Time };
        time.RegisterValueChangedCallback(e => ChangeChosen(key with { Time = Clamp01(e.newValue) }));
        var value = new FloatField(EditorWords.Of("ramp.value")) { value = key.Value };
        value.RegisterValueChangedCallback(e => ChangeChosen(key with { Value = e.newValue }));
        chosenRow.Add(time);
        chosenRow.Add(value);
        chosenRow.Add(RemoveButton());
    }

    /// <summary>Значение кривой в момент time — тот же сплайн Эрмита, что в движке.</summary>
    internal static float At(IReadOnlyList<(float Time, float Value)> keys, float time)
    {
        if (time <= keys[0].Time) return keys[0].Value;
        for (int n = 1; n < keys.Count; n++)
        {
            var ((a, va), (b, vb)) = (keys[n - 1], keys[n]);
            if (time > b) continue;
            if (b - a < 1e-6f) return vb;
            float t = (time - a) / (b - a);
            return va * (2 * t * t * t - 3 * t * t + 1) + Slope(keys, n - 1) * (b - a) * (t * t * t - 2 * t * t + t)
                + vb * (3 * t * t - 2 * t * t * t) + Slope(keys, n) * (b - a) * (t * t * t - t * t);
        }
        return keys[^1].Value;
    }

    private static float Slope(IReadOnlyList<(float Time, float Value)> keys, int n)
    {
        float Between(int i)
        {
            float span = keys[i + 1].Time - keys[i].Time;
            return span > 1e-6f ? (keys[i + 1].Value - keys[i].Value) / span : 0;
        }
        if (keys.Count < 2) return 0;
        if (n == 0 || n == keys.Count - 1) return Between(Math.Max(0, n - 1));
        float before = Between(n - 1), after = Between(n), most = 3 * Math.Min(Math.Abs(before), Math.Abs(after));
        return before * after <= 0 ? 0 : Math.Clamp((before + after) / 2, -most, most);
    }
}

/// <summary>Градиент (цвет по жизни частицы): [[время, "#цвет", прозрачность]]. Полоска — сам градиент, точки — под ней.</summary>
public sealed class GradientField(string label, FieldSlot slot) : KeyStrip<(float Time, string Color, float Alpha)>("gradient", label, slot)
{
    protected override float TimeOf((float Time, string Color, float Alpha) key) => key.Time;

    protected override (float Time, string Color, float Alpha) Made(Vector2 local, Vector2 size)
    {
        float t = Clamp01(local.X / size.X);
        var (color, alpha) = ColorAt([.. keys.OrderBy(k => k.Time)], t);
        return (t, color, alpha);
    }

    protected override (float Time, string Color, float Alpha) Moved((float Time, string Color, float Alpha) key, Vector2 local, Vector2 size) => key with { Time = Clamp01(local.X / size.X) };

    protected override bool Near((float Time, string Color, float Alpha) key, Vector2 local, Vector2 size) => MathF.Abs(key.Time * size.X - local.X) < Grab;

    protected override List<(float Time, string Color, float Alpha)> Read(JsonElement value) => value.ValueKind != JsonValueKind.Array ? [(0, "#ffffff", 1)] :
        Fallback([.. value.EnumerateArray().Where(k => k.ValueKind == JsonValueKind.Array && k.GetArrayLength() == 3 && IsNumber(k[0]) && IsNumber(k[2])
                && k[1].ValueKind == JsonValueKind.String && k[1].GetString() is { Length: 7 } hex && hex[0] == '#' && hex.Skip(1).All(char.IsAsciiHexDigit))
            .Select(k => (Clamp01(k[0].GetSingle()), k[1].GetString()!, Clamp01(k[2].GetSingle()))).OrderBy(k => k.Item1)], (0f, "#ffffff", 1f));

    protected override object Plain((float Time, string Color, float Alpha) key) => new object[] { MathF.Round(key.Time, 4), key.Color, MathF.Round(key.Alpha, 3) };

    protected override void Paint(Vector2 size)
    {
        var sorted = keys.OrderBy(k => k.Time).ToList();
        var stops = sorted.Count == 1 ? [sorted[0], sorted[0] with { Time = 1 }] : sorted;
        strip.Node.SetStyle("background", "linear-gradient(to right, " + string.Join(", ", stops.Select(k => $"{Rgba(k.Color, k.Alpha)} {Percent(k.Time)}")) + ")");
        for (int i = 0; i < keys.Count; i++)
        {
            var dot = Dot(keys[i].Time, 1, i == chosen ? "pg-stop-chosen" : "pg-stop");
            dot.Node.SetStyle("background-color", keys[i].Color);
        }
    }

    protected override void ShowChosen()
    {
        var key = keys[chosen];
        var color = new ColorField { value = key.Color };
        color.RegisterValueChangedCallback(e => ChangeChosen(key with { Color = e.newValue }));
        var alpha = new Slider(EditorWords.Of("ramp.alpha"), 0, 1) { value = key.Alpha, showInputField = true };
        alpha.RegisterValueChangedCallback(e => ChangeChosen(key with { Alpha = e.newValue }));
        color.style.flexGrow = 1;
        alpha.style.flexGrow = 1;
        chosenRow.Add(color);
        chosenRow.Add(alpha);
        chosenRow.Add(RemoveButton());
    }

    private static string Rgba(string hex, float alpha)
    {
        int Part(int at) => int.TryParse(hex.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int v) ? v : 255;
        return hex.Length == 7 ? $"rgba({Part(1)},{Part(3)},{Part(5)},{alpha.ToString("0.###", CultureInfo.InvariantCulture)})" : hex;
    }

    /// <summary>Цвет и прозрачность между точками: для новой точки.</summary>
    private static (string, float) ColorAt(List<(float Time, string Color, float Alpha)> keys, float time)
    {
        if (keys.Count == 0) return ("#ffffff", 1);
        if (time <= keys[0].Time) return (keys[0].Color, keys[0].Alpha);
        for (int n = 1; n < keys.Count; n++)
        {
            var (a, b) = (keys[n - 1], keys[n]);
            if (time > b.Time) continue;
            float t = b.Time > a.Time ? (time - a.Time) / (b.Time - a.Time) : 1;
            int Mix(int at) => (int)MathF.Round(Convert.ToInt32(a.Color.Substring(at, 2), 16) * (1 - t) + Convert.ToInt32(b.Color.Substring(at, 2), 16) * t);
            return ($"#{Mix(1):x2}{Mix(3):x2}{Mix(5):x2}", a.Alpha + (b.Alpha - a.Alpha) * t);
        }
        return (keys[^1].Color, keys[^1].Alpha);
    }
}

internal sealed class StripMaker : IFieldMaker
{
    public IReadOnlyCollection<string> Kinds => ["ramp", "gradient"];

    public VisualElement Make(SchemaField f, FieldSlot slot) => f.Kind == "ramp"
        ? new RampField(Schema.Label(f.Name), slot)
        : new GradientField(Schema.Label(f.Name), slot);
}
