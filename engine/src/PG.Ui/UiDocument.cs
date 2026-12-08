using System.Numerics;

namespace PG.Pages;

/// <summary>Что нарисовать: прямоугольник, картинку или строку текста. Clip — за этим краем не видно.</summary>
public readonly record struct UiDraw(UiBox Box, UiBox Clip, Vector4 Color, Vector4 Color2, bool Across, float Radius, float Border, Vector4 BorderColor, string Image, string Text, float FontSize, bool Bold);

/// <summary>Открытая страница: раскладка, мышь, что рисовать. Пересчитывается, только если что-то изменилось.</summary>
public sealed class UiDocument(UiPage page, IUiMeasure measure)
{
    private readonly StyleMaker styles = new(page.Rules);
    private readonly List<UiDraw> draws = [];
    private Vector2 screen;
    private int revision = -1;
    private UiElement? over, pressed;
    private bool down;

    public UiElement Root => page.Root;

    /// <summary>Нажали на элемент.</summary>
    public event Action<UiElement>? Clicked;

    /// <summary>Мышь над чем-то видимым: игре этот щелчок не нужен.</summary>
    public bool Busy => over is not null;

    public IReadOnlyList<UiDraw> Draw(Vector2 size)
    {
        if (size == screen && revision == Root.Revision) return draws;
        (screen, revision) = (size, Root.Revision);
        styles.Apply(Root);
        var layout = new UiLayout(measure, size);
        layout.Arrange(Root);
        draws.Clear();
        if (!Root.Style.Hidden) Paint(Root, new UiBox(0, 0, size.X, size.Y), 1, layout);
        return draws;
    }

    private static Vector4 Dim(Vector4 color, float opacity) => color with { W = color.W * opacity };

    private void Paint(UiElement e, UiBox clip, float opacity, UiLayout layout)
    {
        var s = e.Style;
        opacity *= s.Opacity;
        if (s.Hidden || opacity <= 0) return;
        if (s.Background.W > 0 || s.Background2 is { W: > 0 } || s.Image.Length > 0 || s is { Border: > 0, BorderColor.W: > 0 })
        {
            var color = s.Image.Length > 0 && s.Background.W <= 0 ? Vector4.One : s.Background;
            draws.Add(new UiDraw(e.Box, clip, Dim(color, opacity), Dim(s.Background2 ?? color, opacity), s.GradientAcross, s.Radius, s.Border, Dim(s.BorderColor, opacity), s.Image, "", 0, false));
        }
        if (e.Tag == "progress") Progress(e, clip, opacity);
        if (s.Clips) clip = clip.Cut(e.Box);
        if (e.Text.Length > 0 && e.Children.Count == 0) Words(e, clip, opacity, layout);
        foreach (var child in e.Children) Paint(child, clip, opacity, layout);
    }

    private void Progress(UiElement e, UiBox clip, float opacity)
    {
        float Number(string name, float usual) => float.TryParse(e.Get(name), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : usual;
        float part = Math.Clamp(Number("value", 0) / Math.Max(1e-6f, Number("max", 1)), 0, 1);
        var color = Dim(e.Style.Color, opacity);
        if (part > 0) draws.Add(new UiDraw(e.Box with { Width = e.Box.Width * part }, clip, color, color, false, Math.Min(e.Style.Radius, e.Box.Width * part / 2), 0, default, "", "", 0, false));
    }

    private void Words(UiElement e, UiBox clip, float opacity, UiLayout layout)
    {
        var s = e.Style;
        var p = s.Padding.In(e.Parent?.Box.Width ?? e.Box.Width, screen);
        var inner = e.Box.Inside(new UiEdges(p.Left + s.Border, p.Top + s.Border, p.Right + s.Border, p.Bottom + s.Border));
        var lines = layout.Lines(e, inner.Width);
        float high = s.FontSize * s.LineHeight, y = inner.Y;
        if (s.Align == "center" && s.Justify == "center" || e.Tag == "button") y += Math.Max(0, (inner.Height - lines.Count * high) / 2);      // надпись на кнопке
        foreach (var line in lines)
        {
            float wide = layout.Wide(e, line), x = s.TextAlign switch { "center" => inner.X + (inner.Width - wide) / 2, "right" => inner.Right - wide, _ => inner.X };
            var color = Dim(s.Color, opacity);
            draws.Add(new UiDraw(new UiBox(x, y + (high - s.FontSize) / 2, wide, s.FontSize), clip, color, color, false, 0, 0, default, "", line, s.FontSize, s.Bold));
            y += high;
        }
    }

    // --- мышь -------------------------------------------------------------------------------------------
    /// <summary>Верхний элемент под точкой. Сам по себе body прозрачен для щелчков.</summary>
    public UiElement? At(Vector2 at) => Under(Root, at) is { } found && found != Root ? found : null;

    private static UiElement? Under(UiElement e, Vector2 at)
    {
        if (e.Style.Hidden || (e.Style.Clips && !e.Box.Has(at))) return null;
        for (int i = e.Children.Count - 1; i >= 0; i--)
            if (Under(e.Children[i], at) is { } inner) return inner;
        // пустая обёртка без фона щелчков не ловит: сквозь неё видно игру
        bool solid = e.Style.Background.W > 0 || e.Style.Image.Length > 0 || e.Text.Length > 0 || e.Tag is "button" or "progress" || e.Attributes.ContainsKey("onclick");
        return solid && e.Box.Has(at) ? e : null;
    }

    /// <summary>Где мышь и нажата ли левая кнопка. null — мыши над игрой нет.</summary>
    public void Mouse(Vector2? at, bool held)
    {
        var now = at is { } p ? At(p) : null;
        if (now != over)
        {
            Mark(over, e => e.Hovered = false);
            Mark(now, e => e.Hovered = true);
            over = now;
        }
        if (held && !down)
        {
            pressed = now;
            Mark(pressed, e => e.Pressed = true);
        }
        else if (!held && down)
        {
            Mark(pressed, e => e.Pressed = false);
            if (pressed is not null && now is not null) Click(Common(pressed, now));
            pressed = null;
        }
        down = held;
    }

    /// <summary>Нажали на надпись, отпустили на кнопке вокруг неё: нажата кнопка.</summary>
    private static UiElement? Common(UiElement a, UiElement b)
    {
        for (UiElement? up = a; up is not null; up = up.Parent)
            for (UiElement? other = b; other is not null; other = other.Parent)
                if (up == other) return up;
        return null;
    }

    private void Click(UiElement? from)
    {
        for (var e = from; e is not null; e = e.Parent)
        {
            if (e.Disabled) return;
            e.Click();
            Clicked?.Invoke(e);
        }
    }

    private static void Mark(UiElement? from, Action<UiElement> set)
    {
        for (var e = from; e is not null; e = e.Parent) set(e);
        from?.Touch();
    }
}
