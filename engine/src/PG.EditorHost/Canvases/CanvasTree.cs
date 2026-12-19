using System.Globalization;
using System.Numerics;
using PG.Pages;
using PG.UI;

namespace PG.EditorHost;

/// <summary>Холст: держит элементы такими же, как объекты сцены. Один и тот же объект — один и тот же элемент, чтобы не сбивались мышь и прокрутка.</summary>
public sealed class CanvasTree
{
    private sealed class Node(UiElement element, CanvasParts parts)
    {
        public readonly UiElement Element = element;
        public CanvasParts Parts = parts;
        public bool Ghost, Locked, Unmarked;
    }

    private readonly Dictionary<string, Node> nodes = [];
    private readonly Dictionary<UiElement, string> ids = [];
    private readonly StateLooks looks = new();

    public string Root { get; }
    public UiDocument Document { get; }

    public CanvasTree(string root, Func<Vector2, float> scaler, IUiMeasure measure)
    {
        Root = root;
        var body = new UiElement("body") { Rect = new UiRect { AnchorMin = Vector2.Zero, AnchorMax = Vector2.One, Size = Vector2.Zero } };
        nodes[root] = new Node(body, default);
        ids[body] = root;
        Document = new UiDocument(new UiPage(body, []) { Scaler = scaler, LinearBlend = true }, measure);
    }

    public string? IdOf(UiElement element) => ids.GetValueOrDefault(element);

    public IEnumerable<string> Ids => nodes.Keys;

    public UiElement Element(string id) => nodes[id].Element;

    /// <summary>children — дети объекта по порядку; read — из чего он; name — как зовут.</summary>
    public void Build(Func<string, IReadOnlyList<string>> children, Func<string, CanvasParts> read, Func<string, string> name)
    {
        var seen = new HashSet<string>();
        void Visit(string id)
        {
            seen.Add(id);
            var own = new List<UiElement>();
            foreach (var child in children(id))
            {
                if (seen.Contains(child)) continue;
                var parts = read(child);
                var tag = Tag(parts);
                if (!nodes.TryGetValue(child, out var node) || node.Element.Tag != tag)
                {
                    if (node is not null) ids.Remove(node.Element);
                    var element = new UiElement(tag) { Rect = new UiRect() };
                    nodes[child] = node = new Node(element, default);
                    ids[element] = child;
                    element.Restyle = _ => Style(node);
                }
                node.Element.Id = name(child);
                node.Element.Set("data-entity", child);        // по нему геймпад находит соседа из NavUp…: имена у кнопок бывают одинаковые
                own.Add(node.Element);
                Visit(child);
            }
            nodes[id].Element.SetChildren(own);
        }
        Visit(Root);
        foreach (var id in nodes.Keys.Where(id => !seen.Contains(id)).ToList())
        {
            ids.Remove(nodes[id].Element);
            nodes.Remove(id);
        }
    }

    private static string Tag(in CanvasParts p) => p.Control switch { "button" => "button", "slider" or "toggle" or "input" => "input", "list" => "select", _ => "div" };

    /// <summary>Обновить то, что изменилось.</summary>
    public void Sync(Func<string, CanvasParts> read)
    {
        bool changed = false;
        var states = looks.Now(nodes.Values.Where(n => n.Parts.Looks is { Length: > 0 }).Select(n => (n.Parts.Looks, n.Element, n.Parts.Fade)));     // кнопки с видом по состояниям
        foreach (var (id, node) in nodes)
        {
            var now = read(id);
            if (id == Root) now.Rect = new RectTransform { AnchorMax = Vector2.One, Scale = Vector2.One, Pivot = new(.5f) };
            if (states.TryGetValue(id, out var changes)) now = StateLooks.Apply(now, changes);
            if (now == node.Parts) continue;
            node.Parts = now;
            changed = true;
            Use(node);
        }
        if (changed) Link();
    }

    /// <summary>То, что зависит от соседей: ползунок двигает полоску, галочка прячет знак, группа запирает детей.</summary>
    private void Link()
    {
        foreach (var node in nodes.Values)
        {
            node.Unmarked = false;
            node.Element.Unset("autofocus");
        }
        foreach (var node in nodes.Values)                      // стартовая кнопка холста — UiFocus.First выберет её первой
            if (node.Parts.FirstSelected is { Length: > 0 } first && nodes.TryGetValue(first, out var chosen)) chosen.Element.Set("autofocus", "");
        foreach (var node in nodes.Values)
        {
            var p = node.Parts;
            if (p.Control == "toggle" && !p.IsOn && p.Mark is { Length: > 0 } && nodes.TryGetValue(p.Mark, out var mark)) mark.Unmarked = true;
            if (p.Control != "slider") continue;
            float part = p.Max > p.Min ? Math.Clamp((p.Value - p.Min) / (p.Max - p.Min), 0, 1) : 0;
            if (p.Fill is { Length: > 0 } && nodes.TryGetValue(p.Fill, out var fill)) (fill.Element.Rect!.AnchorMin.X, fill.Element.Rect.AnchorMax.X) = (0, part);
            if (p.Handle is { Length: > 0 } && nodes.TryGetValue(p.Handle, out var handle)) (handle.Element.Rect!.AnchorMin.X, handle.Element.Rect.AnchorMax.X) = (part, part);
        }
        Inherit(nodes[Root].Element, false, false);
        nodes[Root].Element.Touch();
    }

    private void Inherit(UiElement e, bool ghost, bool locked)
    {
        if (!ids.TryGetValue(e, out var id)) return;
        var node = nodes[id];
        (node.Ghost, node.Locked) = (ghost || node.Parts.Group is { BlocksClicks: false }, locked || node.Parts.Group is { Interactable: false });
        if (node.Parts.Control is { Length: > 0 })
        {
            if (node.Locked || !node.Parts.Interactable) e.Set("disabled", "");
            else e.Unset("disabled");
        }
        foreach (var child in e.Children) Inherit(child, node.Ghost, node.Locked);
    }

    private static string Number(float v) => v.ToString(CultureInfo.InvariantCulture);

    private static void Use(Node node)
    {
        var (e, p, r) = (node.Element, node.Parts, node.Element.Rect!);
        (r.AnchorMin, r.AnchorMax, r.Pivot, r.Position, r.Size, r.Rotation, r.Scale) = (p.Rect.AnchorMin, p.Rect.AnchorMax, p.Rect.Pivot, p.Rect.Position, p.Rect.Size, p.Rect.Rotation, p.Rect.Scale);
        r.Group = p.Layout is { } g ? g.Kind switch { GroupKind.Row => UiGroup.Row, GroupKind.Column => UiGroup.Column, _ => UiGroup.Grid } : UiGroup.None;
        if (p.Layout is { } l)
        {
            (r.Padding, r.Spacing, r.Cell, r.Columns, r.Corner) = (new UiEdges(l.Left, l.Top, l.Right, l.Bottom), l.Spacing, l.Cell, l.Columns, (int)l.Align);
            (r.ControlWidth, r.ControlHeight, r.ExpandWidth, r.ExpandHeight, r.Reverse) = (l.ControlWidth, l.ControlHeight, l.ExpandWidth, l.ExpandHeight, l.Reverse);
        }
        (r.FitWidth, r.FitHeight) = p.Fitter is { } f ? (f.Width, f.Height) : (false, false);
        (r.Preferred, r.Flexible, r.Ignore) = p.Element is { } x ? (new Vector2(x.PreferredWidth, x.PreferredHeight), new Vector2(x.FlexibleWidth, x.FlexibleHeight), x.Ignore) : (new Vector2(-1), new Vector2(-1), false);
        e.Text = p.Control is "input" or "list" ? "" : p.Text?.Value ?? "";
        foreach (var (name, target) in new[] { ("nav-up", p.NavUp), ("nav-down", p.NavDown), ("nav-left", p.NavLeft), ("nav-right", p.NavRight) })
        {
            if (target.Length > 0) e.Set(name, "@" + target);       // UiFocus: @id — элемент с data-entity="id"
            else e.Unset(name);
        }
        CanvasEdge.Apply(e, p.Edge);
        if (p.Tabs) e.Set("tabs", "");
        else e.Unset("tabs");
        foreach (var (name, action) in new[] { ("tab-previous", p.TabPrevious), ("tab-next", p.TabNext), ("tab-list", p.TabList) })
        {
            if (p.Tabs && action.Length > 0) e.Set(name, action);      // UiPad листает этим действием вместо Q/E
            else e.Unset(name);
        }
        if (p.Back) e.Set("onback", "canvas");                  // «Назад» — Canvas.OnBack (PlayCanvases)
        else e.Unset("onback");
        if (p.OwnBar) e.Set("ownbar", "");                     // у прокрутки своя полоса (Scrollbar)
        else e.Unset("ownbar");
        switch (p.Control)
        {
            case "slider":
                e.Set("type", "range");
                e.Set("min", Number(p.Min));
                e.Set("max", Number(p.Max));
                e.Set("step", Number(p.Whole ? 1 : (p.Max - p.Min) / 1000));
                e.Set("value", Number(p.Value));
                break;
            case "toggle":
                e.Set("type", "checkbox");
                if (p.IsOn) e.Set("checked", "");
                else e.Unset("checked");
                break;
            case "input":
                e.Set("type", p.Password ? "password" : "text");
                e.Set("value", p.Words);
                e.Set("placeholder", p.Hint);
                if (p.MaxLength > 0) e.Set("maxlength", Number(p.MaxLength));
                else e.Unset("maxlength");
                break;
            case "list":
                e.Set("options", p.Options);
                e.Set("value", p.Words);
                break;
        }
        e.Touch();
    }

    // --- вид --------------------------------------------------------------------------------------------
    // галочка холста без своих картинок: тёмный квадрат со светлой рамкой
    private static readonly Vector4 BoxFill = new(.11f, .14f, .2f, .9f), BoxEdge = new(1, 1, 1, .7f);

    private static Vector4 Paint(Vector3 color, float alpha) => new(color, Math.Clamp(alpha, 0, 1));

    private static UiStyle Style(Node node)
    {
        var (e, p) = (node.Element, node.Parts);
        bool control = p.Control is { Length: > 0 }, off = e.Disabled;
        // выключена → нажата → наведена мышью → выбрана геймпадом или это открытая вкладка ряда (TabBar, класс selected) → обычная
        bool chosen = e.Focused || e.HasClass("selected");
        var state = !p.HasButton ? "" : off ? "disabled" : e.Pressed ? "pressed" : e.Hovered ? "hover" : chosen ? "selected" : "";
        var tint = p.Transition != ButtonTransition.ColorTint ? Vector3.One
            : state switch { "disabled" => p.Disabled, "pressed" => p.Pressed, "hover" => p.Hover, "selected" => p.Selected, _ => Vector3.One };
        var swap = p.Transition != ButtonTransition.SpriteSwap ? ""
            : state switch { "disabled" => p.DisabledSprite, "pressed" => p.PressedSprite, "hover" => p.HoverSprite, "selected" => p.SelectedSprite, _ => "" };
        float grow = state switch { "hover" or "pressed" => p.HoverScale, "selected" => p.SelectedScale, _ => 1 };
        var s = UiStyle.Usual with
        {
            Move = p.Shift,                     // сдвиг из вида кнопки (ButtonLooks): идёт плавно, как анимация в Unity
            Hidden = !p.Active || node.Unmarked, Opacity = Math.Clamp(p.Group?.Alpha ?? 1, 0, 1) * p.LookOpacity, Ghost = node.Ghost || !control && p.Image is not { BlocksClicks: true }, Solid = !node.Ghost && (control || p.Image is { BlocksClicks: true }),
            Clips = p.Mask || p.Scroll, Scrolls = p.Scroll, Scale = p.Rect.Scale.X * grow, Turn = -p.Rect.Rotation, Transition = p.HasButton ? p.Fade : p.LookFade,
            OwnLook = control && (p.Fill is { Length: > 0 } || p.Handle is { Length: > 0 } || p.Mark is { Length: > 0 }),
        };
        if (p.Control == "toggle" && !s.OwnLook && p.Image is null)
            s = s with { Background = BoxFill, Border = new UiEdges(2, 2, 2, 2), BorderColor = new UiBorderColors(BoxEdge, BoxEdge, BoxEdge, BoxEdge), Radius = 6 };     // квадрат, как Background у Toggle в Unity
        if (p.Image is { } image)
        {
            if (swap.Length > 0) image = image with { Sprite = new TextureLink(swap) };          // своя картинка на это состояние
            s = Picture(s, float.TryParse(e.Get("value"), CultureInfo.InvariantCulture, out float part) && e.Tag == "div" ? image with { Type = ImageType.Filled, FillAmount = part } : image, tint);      // Ui.SetProgress
        }
        if (p.Outline is { } o)
        {
            var edge = Paint(o.Color, o.Alpha);
            s = s with { Border = new UiEdges(o.Width, o.Width, o.Width, o.Width), BorderColor = new UiBorderColors(edge, edge, edge, edge) };
        }
        var shadow = p.Shadow is { } sh ? new UiShadow(new Vector2(sh.Offset.X, -sh.Offset.Y), sh.Blur, 0, Paint(sh.Color, sh.Alpha)) : null;
        if (p.Image is not null) s = s with { Shadow = shadow };
        if (p.Control == "input") s = s with { Padding = new UiSides(new(16, UnitKind.Pixels), new(0, UnitKind.Pixels), new(16, UnitKind.Pixels), new(0, UnitKind.Pixels)) };
        return p.Text is { } text ? Words(s, text, p.Image is null ? shadow : null) : s with { Color = Vector4.One };
    }

    private static UiStyle Picture(UiStyle s, in PG.UI.Image i, Vector3 tint)
    {
        float part = i.Type == ImageType.Filled ? Math.Clamp(i.FillAmount, 0, 1) : 1;
        return s with
        {
            Background = Paint(i.Color * tint, i.Alpha), Image = i.Sprite.Path, Radius = Math.Max(0, i.Radius), Slice = i.Type == ImageType.Sliced ? i.Border : 0, SliceScale = i.BorderScale, Crop = i.SpriteRect == default ? new Vector4(0, 0, 1, 1) : i.SpriteRect, PreserveAspect = i.PreserveAspect,
            Part = i.FillFrom switch { ImageFill.Right => new(1 - part, 0, 1, 1), ImageFill.Bottom => new(0, 1 - part, 1, 1), ImageFill.Top => new(0, 0, 1, part), _ => new(0, 0, part, 1) },
        };
    }

    private static UiStyle Words(UiStyle s, in PG.UI.Text t, UiShadow? shadow) => s with
    {
        Color = Paint(t.Color, t.Alpha), FontSize = Math.Clamp(t.FontSize, 1, 400), Font = t.Font.Path, Bold = t.Bold, Italic = t.Italic, Spacing = t.Spacing, LineHeight = Math.Clamp(t.LineHeight, .5f, 5), NoWrap = !t.Wrap, BestFit = t.BestFit,
        TextAlign = t.Align.ToString().ToLowerInvariant(), TextHeight = (int)t.Vertical / 2f, TextShadow = shadow,
    };
}
