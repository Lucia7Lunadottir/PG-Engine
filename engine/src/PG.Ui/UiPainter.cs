using System.Numerics;

namespace PG.Pages;

/// <summary>Что нарисовать: прямоугольник, картинку или строку текста. Clip — за этим краем не видно. Soft — размытый край, для теней.</summary>
public readonly record struct UiDraw(UiBox Box, UiBox Clip, Vector4 Color)
{
    public UiGradient? Gradient { get; init; }
    /// <summary>Прозрачность для перехода цветов: у остального она уже в цвете.</summary>
    public float Opacity { get; init; } = 1;
    public float Radius { get; init; }
    public float Border { get; init; }
    public Vector4 BorderColor { get; init; }
    public float Soft { get; init; }
    public string Image { get; init; } = "";
    public string Text { get; init; } = "";
    public string Font { get; init; } = "";
    public float FontSize { get; init; }
    public float Spacing { get; init; }
    public bool Bold { get; init; }
    public bool Italic { get; init; }
    public float Slice { get; init; }
    /// <summary>Во сколько раз края на экране меньше Slice; 0 — столько же.</summary>
    public float SliceScale { get; init; }
    public Vector4 Part { get; init; } = new(0, 0, 1, 1);
    /// <summary>Поворот на экране; null — ровно.</summary>
    public Matrix3x2? Turn { get; init; }
    /// <summary>Смешивать прозрачность по свету, как Unity в линейном цвете (холсты из Canvas), а не на глаз, как браузер.</summary>
    public bool LinearBlend { get; init; }
}

/// <summary>Превращает разложенную страницу в список того, что рисовать.</summary>
internal sealed class UiPainter(UiLayout layout, Vector2 screen, List<UiDraw> draws, IUiMeasure measure)
{
    /// <summary>Что досталось от родителей: видимая часть, прозрачность, увеличение и сдвиг.</summary>
    private readonly record struct Around(UiBox Clip, float Opacity, float Scale, Vector2 Move, Matrix3x2? Turn = null)
    {
        public UiBox Map(UiBox b) => new(b.X * Scale + Move.X, b.Y * Scale + Move.Y, b.Width * Scale, b.Height * Scale);
    }

    private const float Thumb = 6, Knob = 18, Track = 6, Tick = 6;

    public void Paint(UiElement root, float zoom)
    {
        if (!root.Style.Hidden)
            Paint(root, new Around(new UiBox(0, 0, screen.X * zoom, screen.Y * zoom), 1, zoom, default));
    }

    private static Vector4 Dim(Vector4 color, float opacity) => color with { W = color.W * opacity };

    private void Paint(UiElement e, Around a)
    {
        var s = e.Style;
        a = a with { Opacity = a.Opacity * s.Opacity };
        if (s.Hidden || a.Opacity <= 0) return;
        if (s.Scale != 1 || s.Move != default)
        {
            var middle = UiTransform.Middle(e);
            a = a with { Scale = a.Scale * s.Scale, Move = a.Move + a.Scale * (middle * (1 - s.Scale) + s.Move) };
        }
        if (s.Turn != 0)
        {
            var pin = UiTransform.Middle(e) * a.Scale + a.Move;
            var turn = Matrix3x2.CreateRotation(s.Turn * MathF.PI / 180, pin);
            a = a with { Turn = a.Turn is { } up ? turn * up : turn };
        }
        var box = a.Map(e.Box);
        int first = draws.Count;
        Body(s, box, a);
        if (e.Tag == "progress") Progress(e, box, a);
        if (e.Picture is { } picture) Foreign(picture, box, a);
        if (UiControls.IsCheck(e) && !s.OwnLook && UiControls.IsMixed(e))          // разные у выделенных — черта
            draws.Add(new UiDraw(box.Inside(new UiEdges(box.Height / 2 - 1, Tick, box.Height / 2 - 1, Tick)), a.Clip, Dim(s.Color, a.Opacity)) { Radius = 1 });
        else if (UiControls.IsCheck(e) && !s.OwnLook && e.Attributes.ContainsKey("checked"))
            draws.Add(CheckMark(s, box, a));
        if (UiControls.IsRange(e) && !s.OwnLook) Range(e, box, a);
        var inside = s.Clips ? a with { Clip = a.Clip.Cut(box) } : a;
        if ((e.Children.Count == 0 || e.Rect is not null) && UiControls.Words(e).Length + (e.Focused ? 1 : 0) > 0)
            Words(e, inside);
        if (UiControls.DropsDown(e) && !s.OwnLook)     // стрелка раскрывающегося списка у правого края
            Line(new UiBox(e.Box.X + e.Box.Width - s.FontSize - 6, e.Box.Y + (e.Box.Height - s.FontSize) / 2, s.FontSize, s.FontSize), "▾", s, Dim(s.Color, a.Opacity * .7f), inside);
        if (a.Turn is not null)
            for (int i = first; i < draws.Count; i++) draws[i] = draws[i] with { Turn = a.Turn };
        if (UiEdgeLines.Has(e)) UiEdgeLines.Paint(e, draws, a.Clip, a.Opacity, a.Scale, a.Move, a.Turn);      // связь Edge на холсте: свой поворот у каждого отрезка
        foreach (var child in e.Children) if (UiEdgeLines.Behind(child)) Paint(child, inside);      // связи с Behind — под соседями
        foreach (var child in e.Children) if (!UiEdgeLines.Behind(child)) Paint(child, inside);
        if (s.Scrolls && e.Room > 0 && !e.Attributes.ContainsKey("ownbar")) Bar(e, box, a);        // ownbar — у прокрутки своя полоса (Scrollbar)
    }

    /// <summary>
    /// Готовая картинка элемента (<see cref="UiElement.Picture"/>): каждое её рисование переносится туда, где стоит элемент,
    /// и увеличивается вместе с ним; за край элемента она не выходит.
    /// </summary>
    private void Foreign(IReadOnlyList<UiDraw> picture, UiBox box, Around a)
    {
        float k = a.Scale;
        var clip = a.Clip.Cut(box);
        var place = Matrix3x2.CreateScale(k) * Matrix3x2.CreateTranslation(box.X, box.Y);
        Matrix3x2.Invert(place, out var back);
        UiBox Placed(UiBox b) => new(box.X + b.X * k, box.Y + b.Y * k, b.Width * k, b.Height * k);
        foreach (var d in picture)
        {
            draws.Add(d with
            {
                Box = Placed(d.Box),
                Clip = clip.Cut(Placed(d.Clip)),
                Color = Dim(d.Color, a.Opacity),
                Radius = d.Radius * k,
                Border = d.Border * k,
                Soft = d.Soft * k,
                FontSize = d.FontSize * k,
                Spacing = d.Spacing * k,
                Turn = d.Turn is { } turn ? back * turn * place : null,
            });
        }
    }

    /// <summary>Вокруг чего элемент растёт и вращается.</summary>
    /// <summary>Картинка целиком внутри рамки, не искажаясь.</summary>
    private UiBox Fit(UiStyle s, UiBox box)
    {
        var size = measure.Picture(s.Image) * new Vector2(s.Crop.Z - s.Crop.X, s.Crop.W - s.Crop.Y);
        if (!s.PreserveAspect || size.X <= 0 || size.Y <= 0) return box;
        float k = Math.Min(box.Width / size.X, box.Height / size.Y);
        return new UiBox(box.X + (box.Width - size.X * k) / 2, box.Y + (box.Height - size.Y * k) / 2, size.X * k, size.Y * k);
    }

    /// <summary>Часть part внутри куска crop картинки — в долях всей картинки.</summary>
    private static Vector4 Within(Vector4 crop, Vector4 part)
    {
        var size = new Vector2(crop.Z - crop.X, crop.W - crop.Y);
        return new Vector4(crop.X + part.X * size.X, crop.Y + part.Y * size.Y, crop.X + part.Z * size.X, crop.Y + part.W * size.Y);
    }

    private static UiBox Cut(UiBox b, Vector4 part) => new(b.X + b.Width * part.X, b.Y + b.Height * part.Y, b.Width * (part.Z - part.X), b.Height * (part.W - part.Y));

    private void Body(UiStyle s, UiBox box, Around a)
    {
        float k = a.Scale, radius = s.Radius * k;
        if (s.Shadow is { } shadow)
        {
            float more = shadow.Spread * k;
            draws.Add(new UiDraw(new UiBox(box.X + shadow.Offset.X * k - more, box.Y + shadow.Offset.Y * k - more, box.Width + 2 * more, box.Height + 2 * more), a.Clip, Dim(shadow.Color, a.Opacity)) { Radius = radius, Soft = shadow.Blur * k });
        }
        var b = s.Border;
        bool even = b.Left == b.Top && b.Top == b.Right && b.Right == b.Bottom && s.BorderColor.Left == s.BorderColor.Top && s.BorderColor.Top == s.BorderColor.Right && s.BorderColor.Right == s.BorderColor.Bottom;
        float border = even && s.BorderColor.Left.W > 0 ? b.Left * k : 0;
        if (s.Background.W > 0 || s.Gradient is not null || s.Image.Length > 0 || border > 0)
        {
            var color = s.Image.Length > 0 && s.Background.W <= 0 ? Vector4.One : s.Background;
            if (s.Part.X < s.Part.Z && s.Part.Y < s.Part.W)
                draws.Add(new UiDraw(Cut(Fit(s, box), s.Part), a.Clip, Dim(color, a.Opacity)) { Gradient = s.Gradient, Opacity = a.Opacity, Radius = radius, Border = border, BorderColor = Dim(s.BorderColor.Left, a.Opacity), Image = s.Image, Slice = s.Slice, SliceScale = (s.SliceScale > 0 ? s.SliceScale : 1) / Math.Max(.001f, a.Scale), Part = Within(s.Crop, s.Part) });     // край на экране меньше вместе с холстом
        }
        if (even) return;
        Side(b.Left, s.BorderColor.Left, box with { Width = b.Left * k });
        Side(b.Right, s.BorderColor.Right, box with { X = box.Right - b.Right * k, Width = b.Right * k });
        Side(b.Top, s.BorderColor.Top, box with { Height = b.Top * k });
        Side(b.Bottom, s.BorderColor.Bottom, box with { Y = box.Bottom - b.Bottom * k, Height = b.Bottom * k });
        void Side(float width, Vector4 color, UiBox line)
        {
            if (width > 0 && color.W > 0) draws.Add(new UiDraw(line, a.Clip, Dim(color, a.Opacity)));
        }
    }

    private void Progress(UiElement e, UiBox box, Around a)
    {
        float Number(string name, float usual) => float.TryParse(e.Get(name), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : usual;
        float part = Math.Clamp(Number("value", 0) / Math.Max(1e-6f, Number("max", 1)), 0, 1);
        if (part > 0)
            draws.Add(new UiDraw(box with { Width = box.Width * part }, a.Clip, Dim(e.Style.Color, a.Opacity)) { Radius = Math.Min(e.Style.Radius * a.Scale, box.Width * part / 2) });
    }

    private void Range(UiElement e, UiBox box, Around a)
    {
        float k = a.Scale, knob = Knob * k, track = Track * k, part = UiControls.Part(e), y = box.Y + box.Height / 2, x = box.X + part * Math.Max(0, box.Width - knob);
        var color = Dim(e.Focused || e.Hovered ? e.Style.Color : e.Style.Color * new Vector4(.85f, .85f, .85f, 1), a.Opacity);
        draws.Add(new UiDraw(new UiBox(box.X, y - track / 2, box.Width, track), a.Clip, Dim(color, .25f)) { Radius = track / 2 });
        draws.Add(new UiDraw(new UiBox(box.X, y - track / 2, x - box.X + knob / 2, track), a.Clip, color) { Radius = track / 2 });
        draws.Add(new UiDraw(new UiBox(x, y - knob / 2, knob, knob), a.Clip, color) { Radius = knob / 2 });
    }

    /// <summary>Полоска прокрутки.</summary>
    private void Bar(UiElement e, UiBox box, Around a)
    {
        var bar = a.Map(UiScroll.Bar(e));
        draws.Add(new UiDraw(bar, a.Clip, Dim(new Vector4(1, 1, 1, .35f), a.Opacity)) { Radius = Thumb / 2 });
    }

    private void Words(UiElement e, Around a)
    {
        var s = e.Style;
        var p = s.Padding.In(e.Parent?.Box.Width ?? e.Box.Width, screen);
        var inner = e.Box.Inside(new UiEdges(p.Left + s.Border.Left, p.Top + s.Border.Top, p.Right + s.Border.Right, p.Bottom + s.Border.Bottom));
        bool field = e.Tag is "input" or "select";
        if (field) (inner, a) = FieldRoom(e, inner, a);
        if (UiControls.IsMultiline(e))
        {
            Area(e, inner, a);
            return;
        }
        var lines = layout.Lines(e, inner.Width);
        if (s.BestFit && Shrink(e, inner) is { } smaller)
        {
            e.Style = s = smaller;
            lines = layout.Lines(e, inner.Width);
        }
        float high = s.FontSize * s.LineHeight, y = inner.Y;
        // одинокая надпись во flex стоит так, как стоял бы ребёнок
        bool middle = e.Tag is "button" or "input" or "select" || s.Flex && (s.Row ? s.Align : s.Justify) == "center" || s is { Align: "center", Justify: "center" };
        if (s.TextHeight >= 0) y += (inner.Height - lines.Count * high) * s.TextHeight;
        else if (middle) y += Math.Max(0, (inner.Height - lines.Count * high) / 2);
        var align = s.Flex && s.TextAlign == "left" && (s.Row ? s.Justify : s.Align) is "center" or "end" ? (s.Row ? s.Justify : s.Align) : s.TextAlign;
        bool hint = UiControls.IsText(e) && e.Get("value").Length == 0;
        var color = Dim(s.Color, a.Opacity * (hint ? .5f : 1));
        foreach (var line in lines)
        {
            float wide = layout.Wide(e, line), x = align switch { "center" => inner.X + (inner.Width - wide) / 2, "right" or "end" => inner.Right - wide, _ => inner.X };
            if (field) x = Math.Max(inner.X, x);        // длинное значение начинается с начала поля, а не вылезает влево
            Line(new UiBox(x, y + (high - s.FontSize) / 2, wide, s.FontSize), line, s, color, a);
            y += high;
        }
        if (!e.Focused || !UiControls.IsText(e)) return;
        var before = hint ? "" : UiControls.Words(e)[..Math.Clamp(e.Caret, 0, e.Get("value").Length)];
        draws.Add(new UiDraw(a.Map(new UiBox(inner.X + layout.Wide(e, before) + 1, inner.Y + (inner.Height - s.FontSize * 1.1f) / 2, 2, s.FontSize * 1.1f)), a.Clip, Dim(s.Color, a.Opacity)));
    }

    /// <summary>Уменьшать буквы, пока надпись не поместится. null — и так помещается.</summary>
    private UiStyle? Shrink(UiElement e, UiBox inner)
    {
        var usual = e.Style;
        for (float size = usual.FontSize; size > 6; size *= .92f)
        {
            e.Style = usual with { FontSize = size };
            var lines = layout.Lines(e, inner.Width);
            if (lines.Count * size * usual.LineHeight <= inner.Height + .5f && lines.All(l => layout.Wide(e, l) <= inner.Width + .5f))
                return size == usual.FontSize ? null : e.Style;
        }
        return usual with { FontSize = 6 };
    }

    /// <summary>Место под текст внутри поля: без рамки и отступов.</summary>
    private static UiBox Inner(UiElement e, Vector2 screen)
    {
        var s = e.Style;
        var p = s.Padding.In(e.Parent?.Box.Width ?? e.Box.Width, screen);
        return e.Box.Inside(new UiEdges(p.Left + s.Border.Left, p.Top + s.Border.Top, p.Right + s.Border.Right, p.Bottom + s.Border.Bottom));
    }

    /// <summary>На сколько текст многострочного поля сдвинут вверх, чтобы строка с курсором была видна.</summary>
    private static float AreaShift(UiElement e, List<UiTextLines.Span> spans, float room)
    {
        if (!e.Focused) return 0;
        float high = e.Style.FontSize * e.Style.LineHeight;
        int line = UiTextLines.LineOf(spans, Math.Clamp(e.Caret, 0, e.Get("value").Length));
        return Math.Max(0, (line + 1) * high - room);
    }

    /// <summary>Какому месту текста многострочного поля отвечает точка на странице (щелчок ставит туда курсор).</summary>
    internal static int CaretAt(UiElement e, Vector2 at, IUiMeasure measure, Vector2 screen)
    {
        var inner = Inner(e, screen);
        string text = e.Get("value");
        var spans = UiTextLines.Split(text, e.Style, measure, inner.Width);
        float high = e.Style.FontSize * e.Style.LineHeight;
        int line = (int)MathF.Floor((at.Y - inner.Y + AreaShift(e, spans, inner.Height)) / high);
        return UiTextLines.IndexAt(spans, text, line, at.X - inner.X, e.Style, measure);
    }

    /// <summary>Многострочное поле ввода: строки сверху вниз, перенос по словам, курсор на своей строке; пустое — серая подсказка.</summary>
    private void Area(UiElement e, UiBox inner, Around a)
    {
        var s = e.Style;
        string value = e.Get("value");
        bool hint = value.Length == 0;
        string text = hint ? e.Get("placeholder") : value;
        var spans = UiTextLines.Split(text, s, measure, inner.Width);
        float high = s.FontSize * s.LineHeight;
        float shift = hint ? 0 : AreaShift(e, spans, inner.Height);
        var color = Dim(s.Color, a.Opacity * (hint ? .5f : 1));
        for (int i = 0; i < spans.Count; i++)
        {
            float y = inner.Y + i * high - shift;
            if (y + high < inner.Y || y > inner.Bottom || spans[i].Length == 0) continue;
            string line = text.Substring(spans[i].Start, spans[i].Length);
            Line(new UiBox(inner.X, y + (high - s.FontSize) / 2, UiTextLines.Wide(text, spans[i].Start, spans[i].End, s, measure), s.FontSize), line, s, color, a);
        }
        if (!e.Focused) return;
        int caret = hint ? 0 : Math.Clamp(e.Caret, 0, value.Length);
        int at = hint ? 0 : UiTextLines.LineOf(spans, caret);
        float x = hint ? 0 : UiTextLines.Wide(value, spans[at].Start, caret, s, measure);
        var mark = new UiBox(inner.X + x + 1, inner.Y + at * high - shift + (high - s.FontSize * 1.1f) / 2, 2, s.FontSize * 1.1f);
        draws.Add(new UiDraw(a.Map(mark), a.Clip, Dim(s.Color, a.Opacity)));
    }

    private const float ListIcon = 16;

    /// <summary>
    /// Место под надпись поля ввода и списка: она не выходит за поле (и не лезет под стрелку списка), а у списка
    /// со значками слева стоит значок выбранного.
    /// </summary>
    private (UiBox Inner, Around Look) FieldRoom(UiElement e, UiBox inner, Around a)
    {
        if (UiControls.DropsDown(e) && !e.Style.OwnLook) inner = inner with { Width = Math.Max(0, inner.Width - e.Style.FontSize - 4) };
        a = a with { Clip = a.Clip.Cut(a.Map(inner)) };
        if (UiControls.IconOf(e) is not { Length: > 0 } icon) return (inner, a);
        var place = new UiBox(inner.X, inner.Y + (inner.Height - ListIcon) / 2, ListIcon, ListIcon);
        draws.Add(new UiDraw(a.Map(place), a.Clip, new Vector4(1, 1, 1, a.Opacity)) { Image = icon });
        float taken = ListIcon + 6;
        return (inner with { X = inner.X + taken, Width = Math.Max(0, inner.Width - taken) }, a);
    }

    /// <summary>Галочка в отмеченном поле: знак «✓» цветом текста поля, по середине квадрата.</summary>
    private UiDraw CheckMark(UiStyle s, UiBox box, Around a)
    {
        float size = box.Height * .8f;
        float wide = measure.Advance('✓', size, true, s.Font);
        var place = new UiBox(box.X + (box.Width - wide) / 2, box.Y + (box.Height - size) / 2, wide, size);
        return new UiDraw(place, a.Clip, Dim(s.Color, a.Opacity)) { Text = "✓", FontSize = size, Bold = true, Font = s.Font };
    }

    private void Line(UiBox box, string text, UiStyle s, Vector4 color, Around a)
    {
        UiDraw One(Vector2 shift, Vector4 tint) => new(a.Map(box with { X = box.X + shift.X, Y = box.Y + shift.Y }), a.Clip, tint)
            { Text = text, FontSize = s.FontSize * a.Scale, Bold = s.Bold, Italic = s.Italic, Font = s.Font, Spacing = s.Spacing * a.Scale };
        if (s.TextShadow is { } shadow)
        {
            // размытие букв: несколько бледных копий по кругу
            int copies = shadow.Blur > 0 ? 8 : 1;
            var tint = Dim(shadow.Color, a.Opacity * color.W / copies * (copies > 1 ? 1.6f : 1));
            for (int i = 0; i < copies; i++)
            {
                var (sin, cos) = MathF.SinCos(i * MathF.Tau / copies);
                draws.Add(One(shadow.Offset + new Vector2(cos, sin) * shadow.Blur * .22f, tint));
            }
        }
        draws.Add(One(default, color));
    }
}
