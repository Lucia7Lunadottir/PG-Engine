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
        foreach (var tree in trees.Values) tree.Sync(Read);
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
            list.Value = Math.Max(0, Array.IndexOf(list.All, value));
            list.OnChange.Invoke(JsonSerializer.SerializeToElement(list.Value));
        }
    }
}
