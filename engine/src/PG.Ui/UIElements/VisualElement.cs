using PG.Pages;

namespace PG.UIElements;

/// <summary>
/// Элемент интерфейса, как VisualElement в UI Toolkit. Один и тот же для игры (страницы, холсты) и расширений редактора.
/// Внутри — узел страницы PG.Pages.UiElement: раскладку, рисование, мышь и геймпад делает движок интерфейса.
/// Собирать в C#: <c>root.Add(new Button(Play) { text = "Играть" })</c>; найти: <c>root.Q&lt;Button&gt;("play")</c>.
/// </summary>
public class VisualElement
{
    private readonly Dictionary<Type, List<Delegate>> callbacks = [];
    private bool hooked;

    public VisualElement() : this(new UiElement("div")) { }

    /// <summary>Обёртка готового узла (из HTML, UXML или холста) или нового узла с этим тегом.</summary>
    protected VisualElement(UiElement node)
    {
        Node = node;
        node.Owner = this;
        style = new Style(node);
    }

    /// <summary>Узел страницы под этим элементом: для тех, кто знает PG.Pages.</summary>
    public UiElement Node { get; }

    /// <summary>Куда кладутся дети: у ScrollView и Foldout — внутренняя часть.</summary>
    public virtual VisualElement contentContainer => this;

    public Style style { get; }

    public string name { get => Node.Id; set => Node.Id = value ?? ""; }

    public object? userData { get; set; }

    public string tooltip { get => Node.Get("title"); set => Node.Set("title", value ?? ""); }

    /// <summary>Где элемент сейчас на экране, после раскладки.</summary>
    public Rect layout => new(Node.Box.X, Node.Box.Y, Node.Box.Width, Node.Box.Height);

    public Rect worldBound => layout;

    // --- классы USS -------------------------------------------------------------------------------
    public void AddToClassList(string className) => Node.SetClass(className, true);

    /// <summary>Прокрутить окна вокруг так, чтобы элемент было видно, — когда он разложится (как ScrollView.ScrollTo).</summary>
    public void ScrollIntoView() => UiScroll.RevealLater(Node);

    public void RemoveFromClassList(string className) => Node.SetClass(className, false);

    public bool ClassListContains(string className) => Node.HasClass(className);

    public void EnableInClassList(string className, bool enable) => Node.SetClass(className, enable);

    public void ToggleInClassList(string className) => Node.SetClass(className, !Node.HasClass(className));

    public IEnumerable<string> GetClasses() => Node.Classes;

    // --- включён и виден ----------------------------------------------------------------------------
    public bool enabledSelf => !Node.Disabled;

    public bool enabledInHierarchy
    {
        get
        {
            for (UiElement? e = Node; e is not null; e = e.Parent)
                if (e.Disabled) return false;
            return true;
        }
    }

    public virtual void SetEnabled(bool value)
    {
        if (value) Node.Unset("disabled");
        else Node.Set("disabled", "");
    }

    /// <summary>false — не видно, но место занимает (visibility: hidden).</summary>
    public bool visible
    {
        get => Node.Own.GetValueOrDefault("visibility") != "hidden";
        set => style.visibility = value ? Visibility.Visible : Visibility.Hidden;
    }

    public bool focusable { get => Node.Attributes.ContainsKey("tabindex"); set { if (value) Node.Set("tabindex", "0"); else Node.Unset("tabindex"); } }

    // --- дерево -------------------------------------------------------------------------------------
    public VisualElement? parent => Node.Parent is { } up ? Of(up) : null;

    public int childCount => contentContainer.Node.Children.Count;

    public VisualElement this[int index] => Of(contentContainer.Node.Children[index]);

    public IEnumerable<VisualElement> Children() => contentContainer.Node.Children.Select(Of);

    public int IndexOf(VisualElement child) => contentContainer.Node.Children.ToList().IndexOf(child.Node);

    public void Add(VisualElement child)
    {
        for (UiElement? up = contentContainer.Node; up is not null; up = up.Parent)
            if (up == child.Node) throw new ArgumentException("Элемент нельзя положить внутрь него самого");
        contentContainer.Node.Add(child.Node);
    }

    public void Insert(int index, VisualElement child)
    {
        var list = contentContainer.Node.Children.Where(c => c != child.Node).ToList();
        list.Insert(Math.Clamp(index, 0, list.Count), child.Node);
        contentContainer.Node.SetChildren(list);
    }

    public void Remove(VisualElement child) => contentContainer.Node.Remove(child.Node);

    public void RemoveAt(int index) => contentContainer.Node.Remove(contentContainer.Node.Children[index]);

    public void RemoveFromHierarchy() => Node.Parent?.Remove(Node);

    public void Clear() => contentContainer.Node.Clear();

    /// <summary>Наверх среди соседей: рисуется последним.</summary>
    public void BringToFront()
    {
        if (Node.Parent is { } up) up.SetChildren([.. up.Children.Where(c => c != Node), Node]);
    }

    public void SendToBack()
    {
        if (Node.Parent is { } up) up.SetChildren([Node, .. up.Children.Where(c => c != Node)]);
    }

    // --- поиск ----------------------------------------------------------------------------------------
    /// <summary>Первый внутри с этим типом, именем и классом: <c>root.Q&lt;Button&gt;("play")</c>.</summary>
    public T? Q<T>(string? name = null, string? className = null) where T : VisualElement => Query<T>(name, className).FirstOrDefault();

    public VisualElement? Q(string? name = null, string? className = null) => Q<VisualElement>(name, className);

    /// <summary>Все внутри, включая сам элемент: <c>root.Query&lt;Button&gt;().ToList()</c>.</summary>
    public IEnumerable<T> Query<T>(string? name = null, string? className = null) where T : VisualElement =>
        Node.Everyone().Where(n => (name is null || n.Id == name) && (className is null || n.HasClass(className))).Select(Of).OfType<T>().Distinct();

    // --- события ------------------------------------------------------------------------------------
    public void RegisterCallback<TEvent>(EventCallback<TEvent> callback) where TEvent : EventBase
    {
        if (!callbacks.TryGetValue(typeof(TEvent), out var list)) callbacks[typeof(TEvent)] = list = [];
        list.Add(callback);
        Hook();
        if (typeof(TEvent) == typeof(WheelEvent)) HookWheel();
        if (typeof(TEvent) == typeof(KeyDownEvent)) HookKeys();
        if (typeof(TEvent) == typeof(FocusOutEvent)) HookFocus();
        if (typeof(TEvent) == typeof(GeometryChangedEvent)) HookGeometry();
    }

    /// <summary>Узел, в который печатают: у поля ввода это его строка, а не обёртка с подписью.</summary>
    protected virtual PG.Pages.UiElement InputNode => Node;

    private bool focusHooked, geometryHooked;

    private void HookGeometry()
    {
        if (geometryHooked) return;
        geometryHooked = true;
        Node.Resized += () => Send(new GeometryChangedEvent());
    }

    private void HookFocus()
    {
        if (focusHooked) return;
        focusHooked = true;
        InputNode.FocusLost += why => Send(new FocusOutEvent { cancelled = why == "Escape", submitted = why == "Enter" });
    }

    /// <summary>Начать печатать в этом поле сразу, без щелчка по нему (поле переименования).</summary>
    public void Focus() => PG.Pages.UiFocus.Later(InputNode);

    private bool wheelHooked, keysHooked;

    /// <summary>Колесо слушает только тот, кто о нём просил: слушающий элемент забирает колесо у прокрутки страницы.</summary>
    private void HookWheel()
    {
        if (wheelHooked) return;
        wheelHooked = true;
        Node.Wheeled += (notches, at) =>
        {
            var keys = PG.Pages.UiKeys.Now;
            var local = at - new System.Numerics.Vector2(Node.Box.X, Node.Box.Y);
            Send(new WheelEvent { delta = notches, position = at, localPosition = local, ctrlKey = keys.Ctrl, shiftKey = keys.Shift, altKey = keys.Alt });
        };
    }

    /// <summary>Клавиши — так же: их получает ближайший к мыши элемент, который их слушает.</summary>
    private void HookKeys()
    {
        if (keysHooked) return;
        keysHooked = true;
        Node.KeyPressed += key =>
        {
            var keys = PG.Pages.UiKeys.Now;
            Send(new KeyDownEvent { key = key, ctrlKey = keys.Ctrl, shiftKey = keys.Shift, altKey = keys.Alt });
        };
    }

    public void UnregisterCallback<TEvent>(EventCallback<TEvent> callback) where TEvent : EventBase
    {
        if (callbacks.TryGetValue(typeof(TEvent), out var list)) list.Remove(callback);
    }

    /// <summary>Вызвать подписчиков события этого вида.</summary>
    protected internal void Send<TEvent>(TEvent evt) where TEvent : EventBase
    {
        evt.target ??= this;
        if (!callbacks.TryGetValue(typeof(TEvent), out var list)) return;
        foreach (var callback in list.ToArray()) ((EventCallback<TEvent>)callback)(evt);
    }

    /// <summary>Слушать узел один раз: щелчки и наведение мыши.</summary>
    private bool pointing;

    private void Hook()
    {
        if (hooked) return;
        hooked = true;
        Node.Clicked += () => Send(new ClickEvent());
        Node.HoverChanged += on =>
        {
            if (on) Send(new PointerEnterEvent());
            else Send(new PointerLeaveEvent());
        };
        Action<string, System.Numerics.Vector2> point = (kind, at) =>
        {
            var local = at - new System.Numerics.Vector2(Node.Box.X, Node.Box.Y);
            var keys = PG.Pages.UiKeys.Now;
            switch (kind)
            {
                case "context":
                    Send(new ContextClickEvent { position = at, localPosition = local, button = 1, ctrlKey = keys.Ctrl, shiftKey = keys.Shift, altKey = keys.Alt });
                    break;
                case "down":
                    pointing = true;
                    Send(new PointerDownEvent { position = at, localPosition = local, button = keys.Middle ? 2 : 0, ctrlKey = keys.Ctrl, shiftKey = keys.Shift, altKey = keys.Alt });
                    break;
                case "up":
                    pointing = false;
                    Send(new PointerUpEvent { position = at, localPosition = local });
                    break;
                default:
                    Send(new PointerMoveEvent { position = at, localPosition = local, pressed = pointing, button = keys.Middle ? 2 : 0, ctrlKey = keys.Ctrl, shiftKey = keys.Shift, altKey = keys.Alt });
                    break;
            }
        };
        Node.Pointer += point;
        // у поля мышь ловит само поле (полоска ползунка): нажали на нём — ему же и «отпустили»; без этого PointerUpEvent
        // до поля не доходил (её 17.12: мимика должна меняться по отпусканию)
        if (InputNode != Node) InputNode.Pointer += point;
    }

    public override string ToString() => $"{GetType().Name} {name}";

    // --- обёртки готовых узлов -----------------------------------------------------------------------
    /// <summary>
    /// Элемент UI Toolkit для узла страницы: тот, что уже есть, или новая обёртка по тегу.
    /// button — Button, input — Toggle, Slider или TextField, select — DropdownField, progress — ProgressBar, img — Image, текст — Label.
    /// </summary>
    public static VisualElement Of(UiElement node)
    {
        if (node.Owner is VisualElement known) return known;
        return node.Tag switch
        {
            "button" => new Button(node),
            "input" when node.Get("type") == "checkbox" => new Toggle(node),
            "input" when node.Get("type") == "range" => new Slider(node),
            "input" => new TextField(node),
            "select" => new DropdownField(node),
            "progress" => new ProgressBar(node),
            "img" => new Image(node),
            "p" or "span" or "label" or "h1" or "h2" or "h3" or "b" or "i" => new Label(node),
            _ when node.Children.Count == 0 && node.Text.Length > 0 => new Label(node),
            _ => new VisualElement(node),
        };
    }
}

/// <summary>Прямоугольник на экране, как Rect.</summary>
public readonly record struct Rect(float x, float y, float width, float height)
{
    public float xMax => x + width;
    public float yMax => y + height;
    public bool Contains(System.Numerics.Vector2 point) => point.X >= x && point.X < xMax && point.Y >= y && point.Y < yMax;
}
