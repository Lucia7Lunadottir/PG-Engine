using System.Globalization;
using System.Numerics;
using System.Text.Json;
using PG.Core;
using PG.Pages;
using PG.Rendering;
using PG.UI;

namespace PG.EditorHost;

/// <summary>Холсты идущей игры: объекты с Canvas и всё, что в них лежит.</summary>
public sealed class PlayCanvases(World world, SceneView view, IUiMeasure measure)
{
    private readonly Dictionary<string, CanvasTree> trees = [];
    private object? known;

    /// <summary>Холсты от нижнего к верхнему.</summary>
    public IEnumerable<(UiDocument Document, int Order)> All => trees.Values.Select(t => (t.Document, OrderOf(t.Root)));

    /// <summary>Корень холста, если этот объект — холст.</summary>
    public UiElement? RootOf(string id) => trees.TryGetValue(id, out var tree) ? tree.Document.Root : null;

    private int OrderOf(string id) => world.Find(id) is { IsNull: false } e && e.HasComponent<Canvas>() ? e.GetComponent<Canvas>().Order : 0;

    private CanvasParts Read(string id)
    {
        if (!view.Records.All.TryGetValue(id, out var record)) return default;
        return world.Find(id) is { IsNull: false } e ? CanvasParts.Read(e, record) with { Active = record.Active && e.Enabled } : CanvasParts.Read(record);
    }

    public void Step()
    {
        var rects = view.Records.With(nameof(RectTransform));
        if (!ReferenceEquals(rects, known))
        {
            known = rects;
            Rebuild(rects);
        }
        foreach (var tree in trees.Values)
        {
            tree.Sync(Read);
            Hook(tree);
            FollowScrolls(tree);
        }
        TrySelect();
    }

    // --- EventTrigger: наведение, нажатие, выбор ----------------------------------------------------------
    private readonly HashSet<UiElement> hooked = [];
    private (CanvasTree Tree, UiElement Element)? lit;

    /// <summary>Элементам с EventTrigger и полосам прокрутки — слушать мышь. Один раз на элемент.</summary>
    private void Hook(CanvasTree tree)
    {
        foreach (var id in tree.Ids)
        {
            if (world.Find(id) is not { IsNull: false } entity) continue;
            if (!entity.HasComponent<EventTrigger>() && !entity.HasComponent<Scrollbar>()) continue;
            var element = tree.Element(id);
            if (!hooked.Add(element)) continue;
            element.Pointer += (kind, at) => Pointed(tree, element, kind, at);
            element.HoverChanged += over => Hovered(tree, element, over);
        }
    }

    private void Pointed(CanvasTree tree, UiElement element, string kind, Vector2 at)
    {
        var owner = Owner(tree, element);
        if (owner.IsNull) return;
        if (owner.HasComponent<Scrollbar>() && kind is "down" or "move") Dragged(tree, element, owner, at, kind == "down");
        if (owner.HasComponent<Scrollbar>() && kind == "up") dragging = null;
        if (!owner.HasComponent<EventTrigger>()) return;
        var trigger = owner.GetComponent<EventTrigger>();
        if (kind == "down") trigger.OnPointerDown.Invoke();
        else if (kind == "up") trigger.OnPointerUp.Invoke();
    }

    private void Hovered(CanvasTree tree, UiElement element, bool over)
    {
        var owner = Owner(tree, element);
        if (owner.IsNull || !owner.HasComponent<EventTrigger>()) return;
        var trigger = owner.GetComponent<EventTrigger>();
        if (over) trigger.OnPointerEnter.Invoke();
        else trigger.OnPointerExit.Invoke();
    }

    /// <summary>Элемент подсветили (геймпадом, стрелками или мышью): у прежнего — OnDeselect, у нового — OnSelect.</summary>
    private void Selected(CanvasTree tree, UiElement element)
    {
        if (lit is { } before && before.Element != element && Owner(before.Tree, before.Element) is { IsNull: false } old && old.HasComponent<EventTrigger>())
            old.GetComponent<EventTrigger>().OnDeselect.Invoke();
        lit = (tree, element);
        var owner = Owner(tree, element);
        if (!owner.IsNull && owner.HasComponent<EventTrigger>()) owner.GetComponent<EventTrigger>().OnSelect.Invoke();
    }

    /// <summary>Выбрать элемент объекта, как Selectable.Select() в Unity.</summary>
    public void Select(string id)
    {
        pendingSelect = (id, 0);
        TrySelect();
    }

    // выбрать элемент панели, которую та же кнопка только что включила: SetActive сработает в конце кадра — пробуем ещё пару кадров
    private (string Id, int Tries)? pendingSelect;
    private const int SelectTries = 60;

    private void TrySelect()
    {
        if (pendingSelect is not { } pending) return;
        foreach (var tree in trees.Values)
        {
            if (!tree.Ids.Contains(pending.Id)) continue;
            var element = tree.Element(pending.Id);
            tree.Document.Choose(element);
            if (element.Focused)
            {
                pendingSelect = null;
                return;
            }
        }
        pendingSelect = pending.Tries + 1 < SelectTries ? (pending.Id, pending.Tries + 1) : null;
    }

    // --- Scrollbar: полоса прокрутки ведёт ScrollRect, а он — её ---------------------------------------------
    private (UiElement Bar, string Scroll)? dragging;

    /// <summary>Ползунок полосы — по прокрутке списка: его место и размер, как у Scrollbar в Unity.</summary>
    private void FollowScrolls(CanvasTree tree)
    {
        foreach (var id in tree.Ids)
        {
            if (world.Find(id) is not { IsNull: false } entity || !entity.HasComponent<ScrollRect>()) continue;
            var scroll = entity.GetComponent<ScrollRect>();
            var list = tree.Element(id);
            if (scroll.VerticalBar.Entity is { IsNull: false } vertical && vertical.HasComponent<Scrollbar>())
                Follow(list, vertical, list.Box.Height);
            if (scroll.HorizontalBar.Entity is { IsNull: false } horizontal && horizontal.HasComponent<Scrollbar>())
                Follow(list, horizontal, list.Box.Width);
        }
    }

    private static void Follow(UiElement list, Friflo.Engine.ECS.Entity barEntity, float shown)
    {
        ref var bar = ref barEntity.GetComponent<Scrollbar>();
        float part = list.Room > 0 ? list.Scroll / list.Room : 0;
        float value = bar.Direction is ScrollbarDirection.BottomToTop or ScrollbarDirection.RightToLeft ? 1 - part : part;
        float size = list.Room > 0 ? Math.Clamp(shown / (shown + list.Room), .05f, 1) : 1;
        bool changed = Math.Abs(bar.Value - value) > 1e-4f || Math.Abs(bar.Size - size) > 1e-4f;
        (bar.Value, bar.Size) = (value, size);
        if (changed) bar.OnChange.Invoke(JsonSerializer.SerializeToElement(value));
        if (bar.Handle.Entity is not { IsNull: false } handle || !handle.HasComponent<RectTransform>()) return;
        ref var rect = ref handle.GetComponent<RectTransform>();
        float start = value * (1 - size);
        bool upright = bar.Direction is ScrollbarDirection.BottomToTop or ScrollbarDirection.TopToBottom;
        bool backwards = bar.Direction is ScrollbarDirection.TopToBottom or ScrollbarDirection.RightToLeft;
        float low = backwards ? 1 - start - size : start, high = low + size;
        var (min, max) = upright ? (new Vector2(0, low), new Vector2(1, high)) : (new Vector2(low, 0), new Vector2(high, 1));
        if (rect.AnchorMin != min || rect.AnchorMax != max) (rect.AnchorMin, rect.AnchorMax) = (min, max);
    }

    /// <summary>Тянут полосу мышью: список прокручивается туда, где мышь.</summary>
    private void Dragged(CanvasTree tree, UiElement element, Friflo.Engine.ECS.Entity owner, Vector2 at, bool start)
    {
        var bar = owner.GetComponent<Scrollbar>();
        if (!bar.Interactable) return;
        string? listId = null;
        foreach (var id in tree.Ids)
            if (world.Find(id) is { IsNull: false } e && e.HasComponent<ScrollRect>() && e.GetComponent<ScrollRect>() is var s
                && (s.VerticalBar.Entity == owner || s.HorizontalBar.Entity == owner))
                listId = id;
        if (listId is null) return;
        if (start) dragging = (element, listId);
        if (dragging is not { } now || now.Bar != element) return;
        var box = element.Box;
        bool upright = bar.Direction is ScrollbarDirection.BottomToTop or ScrollbarDirection.TopToBottom;
        float along = upright ? (at.Y - box.Y) / Math.Max(1, box.Height) : (at.X - box.X) / Math.Max(1, box.Width);
        var list = tree.Element(listId);
        list.ScrollTo(Math.Clamp(along, 0, 1) * list.Room);
    }

    private void Rebuild(IReadOnlyList<KeyValuePair<string, EntityRecord>> rects)
    {
        var children = rects.Where(r => r.Value.Parent is not null).GroupBy(r => r.Value.Parent!).ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.OrderBy(r => r.Value.Order).Select(r => r.Key).ToList());
        var roots = view.Records.With(nameof(Canvas)).Where(r => view.Records.IsActive(r.Key)).Select(r => r.Key).ToHashSet();
        foreach (var gone in trees.Keys.Where(id => !roots.Contains(id)).ToList()) trees.Remove(gone);
        foreach (var id in roots)
        {
            if (!trees.TryGetValue(id, out var tree))
            {
                trees[id] = tree = new CanvasTree(id, screen => world.Find(id) is { IsNull: false } e && e.HasComponent<Canvas>() ? e.GetComponent<Canvas>().ScaleFor(screen) : 1, measure);
                tree.Document.Clicked += e => Clicked(tree, e);
                tree.Document.Highlighted += e => Sound(tree, e, hover: true);
                tree.Document.Highlighted += e => Selected(tree, e);
                tree.Document.BackPressed += e => Back(tree, e);
                tree.Document.Changed += (e, value) => Changed(tree, e, value);
            }
            tree.Build(id => children.GetValueOrDefault(id, []), Read, id => view.Records.All[id].Name);
        }
    }

    private Friflo.Engine.ECS.Entity Owner(CanvasTree tree, UiElement e) => tree.IdOf(e) is { } id && world.Find(id) is { } found ? found : default;

    private void Clicked(CanvasTree tree, UiElement e)
    {
        var owner = Owner(tree, e);
        if (!owner.IsNull && owner.HasComponent<EventTrigger>())
        {
            var trigger = owner.GetComponent<EventTrigger>();
            trigger.OnPointerClick.Invoke();
            trigger.OnSubmit.Invoke();
        }
        if (owner.IsNull || !owner.HasComponent<UiButton>()) return;
        Sound(tree, e, hover: false);
        owner.GetComponent<UiButton>().OnClick.Invoke();
    }

    /// <summary>Звук кнопки: HoverSound, когда подсветили, ClickSound, когда нажали. Группа UI микшера.</summary>
    private void Sound(CanvasTree tree, UiElement e, bool hover)
    {
        var owner = Owner(tree, e);
        if (owner.IsNull || !owner.HasComponent<UiButton>()) return;
        var button = owner.GetComponent<UiButton>();
        if ((hover ? button.HoverSound : button.ClickSound) is { Length: > 0 } clip) Audio.Play(new AudioClipLink(clip));
    }

    /// <summary>«Назад» на холсте: Canvas.OnBack у объекта холста.</summary>
    private void Back(CanvasTree tree, UiElement e)
    {
        var owner = Owner(tree, e);
        if (!owner.IsNull && owner.HasComponent<Canvas>()) owner.GetComponent<Canvas>().OnBack.Invoke();
        if (!owner.IsNull && owner.HasComponent<EventTrigger>()) owner.GetComponent<EventTrigger>().OnCancel.Invoke();
    }

    /// <summary>Игрок сдвинул ползунок: записать в компонент и позвать событие.</summary>
    private void Changed(CanvasTree tree, UiElement e, string value)
    {
        var owner = Owner(tree, e);
        if (owner.IsNull) return;
        if (owner.HasComponent<Slider>() && float.TryParse(value, CultureInfo.InvariantCulture, out float number))
        {
            ref var slider = ref owner.GetComponent<Slider>();
            slider.Value = number;
            slider.OnChange.Invoke(JsonSerializer.SerializeToElement(number));
        }
        else if (owner.HasComponent<Toggle>())
        {
            ref var toggle = ref owner.GetComponent<Toggle>();
            toggle.IsOn = value == "true";
            toggle.OnChange.Invoke(JsonSerializer.SerializeToElement(toggle.IsOn));
        }
        else if (owner.HasComponent<InputField>())
        {
            ref var field = ref owner.GetComponent<InputField>();
            field.Value = value;
            field.OnChange.Invoke(JsonSerializer.SerializeToElement(value));
        }
        else if (owner.HasComponent<Dropdown>())
        {
            ref var list = ref owner.GetComponent<Dropdown>();
            if (owner.HasComponent<LanguageList>())
                Localization.SetLanguage(Localization.Languages.FirstOrDefault(l => Localization.NameOf(l) == value) ?? "");
            if (owner.HasComponent<ScreenModeList>())
                PG.Settings.PlayerOptions.SetFullscreen(Array.IndexOf(CanvasParts.ScreenModes, value) == 0);
            if (owner.HasComponent<ResolutionList>() && PG.Settings.PlayerOptions.Resolutions.FirstOrDefault(r => $"{r.Width} × {r.Height}" == value) is { Width: > 0 } size)
                PG.Settings.PlayerOptions.SetResolution(size.Width, size.Height);
            var shown = list.All.Select(option => Localization.Get(option, option)).ToArray();      // варианты видны переведёнными (CanvasParts)
            list.Value = Math.Max(0, Array.IndexOf(shown, value));
            list.OnChange.Invoke(JsonSerializer.SerializeToElement(list.Value));
        }
    }
}
