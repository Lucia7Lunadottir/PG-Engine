using System.Numerics;
using PG.Editor.Animation;
using PG.Pages;
using PG.UIElements;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Части окна «Анимация»: лента ключей (перемотка, перенос и удаление ключа) и дерево «что можно двигать».</summary>
public sealed class AnimationPartsTests
{
    private sealed class Ruler : IUiMeasure
    {
        public float Advance(char letter, float size, bool bold, string font) => size / 2;

        public Vector2 Picture(string name) => default;
    }

    private static readonly Vector2 Size = new(700, 200);

    private static UiDocument Page(VisualElement shown)
    {
        var page = new UiDocument(HtmlReader.Read($"<style>{EditorStyle.Css}</style>", _ => null), new Ruler());
        shown.style.width = Size.X;
        shown.style.height = Size.Y;
        VisualElement.Of(page.Root).Add(shown);
        page.Draw(Size);
        return page;
    }

    private static void Click(UiDocument page, Vector2 at)
    {
        page.Mouse(at, true);
        page.Mouse(at, false);
        page.Draw(Size);
    }

    [Fact]
    public void LaneScrubsMovesAndRemovesKeys()
    {
        var lane = new KeyLane();
        var page = Page(lane);
        lane.Show([new LaneRow("Position", [0, 1]), new LaneRow("⚑ Step", [.5])], 1, 0);
        page.Draw(Size);
        var scrubbed = new List<double>();
        var moved = new List<(int, double, double)>();
        var removed = new List<(int, double)>();
        var picked = new List<int>();
        lane.Scrubbed += scrubbed.Add;
        lane.KeyMoved += (row, old, now) => moved.Add((row, old, now));
        lane.KeyRemoved += (row, time) => removed.Add((row, time));
        lane.RowPicked += picked.Add;
        Click(page, new Vector2(lane.XOf(.25), 10));                  // по линейке — перемотать
        Assert.Equal(.25, scrubbed[^1], 2);
        Assert.Empty(picked);
        var key = new Vector2(lane.XOf(0), KeyLane.YOf(0));
        page.Mouse(key, true);
        page.Mouse(new Vector2(lane.XOf(.3), KeyLane.YOf(0)), true);
        Assert.Empty(moved);                                          // пока тянут — клип не тронут
        page.Mouse(new Vector2(lane.XOf(.5), KeyLane.YOf(0)), true);
        page.Mouse(new Vector2(lane.XOf(.5), KeyLane.YOf(0)), false);
        Assert.Single(moved);
        Assert.Equal((0, 0.0), (moved[0].Item1, moved[0].Item2));
        Assert.Equal(.5, moved[0].Item3, 2);
        Assert.Equal(0, picked[^1]);
        Click(page, new Vector2(lane.XOf(.5), KeyLane.YOf(1)));       // ключ события: выбрать и перемотать к нему
        Assert.Equal((1, .5), lane.Chosen);
        Assert.Equal(.5, scrubbed[^1]);
        page.Key("Delete");
        Assert.Equal([(1, .5)], removed);
        page.Key("Delete");                                           // ключ уже не выбран: второй раз удалять нечего
        Assert.Single(removed);
    }

    [Fact]
    public void MiddleButtonReachesTheElementButPressesNothing()
    {
        int clicks = 0;
        var buttons = new List<int>();
        var button = new Button(() => clicks++) { text = "Play" };
        button.RegisterCallback<PointerDownEvent>(e => buttons.Add(e.button));
        var page = Page(button);
        var at = Middle(button);
        page.Modifiers(ctrl: false, shift: false, alt: false, middle: true);
        Click(page, at);
        Assert.Equal(0, clicks);                                      // средней кнопкой кнопку не нажать
        Assert.Equal([2], buttons);                                   // но элемент о ней узнал: button = 2, как в Unity
        page.Modifiers(false, false, false);
        Click(page, at);
        Assert.Equal(1, clicks);
        Assert.Equal([2, 0], buttons);
    }

    [Fact]
    public void ElementHearsItsNewSizeAfterLayout()
    {
        var sizes = new List<float>();
        var box = new VisualElement();
        box.RegisterCallback<GeometryChangedEvent>(_ => sizes.Add(box.layout.width));
        var page = Page(box);
        Assert.Equal([700f], sizes);                                  // первый размер — тоже событие
        page.Draw(Size);
        Assert.Single(sizes);                                         // размер тот же — молчит
        box.style.width = 300;
        page.Draw(Size);
        Assert.Equal([700f, 300f], sizes);
    }

    private static TargetGroup[] Groups() =>
    [
        new("anim.object", "Объект", true, [new TargetItem("Position", "", "Position", "", []), new TargetItem("Rotation", "", "Rotation", "", [])]),
        new("anim.bones", "Кости", false, [new TargetItem("Turn", "Head", "Head", "", [("Place", "Сдвиг")])]),
    ];

    private static Vector2 Middle(VisualElement element) => new(element.layout.x + element.layout.width / 2, element.layout.y + element.layout.height / 2);

    private static Label Text(AnimTargets tree, string text) => tree.Query<Label>().First(label => label.text == text);

    [Fact]
    public void TreeOpensGroupsAndPicksTracks()
    {
        var tree = new AnimTargets();
        var page = Page(tree);
        tree.Show(Groups(), null);
        page.Draw(Size);
        var picked = new List<(string, string)>();
        tree.Picked += (kind, target) => picked.Add((kind, target));
        Assert.DoesNotContain(tree.Query<Label>(), label => label.text == "Head");     // «Кости» сначала свёрнуты
        Click(page, Middle(Text(tree, "Rotation")));
        Assert.Equal([("Rotation", "")], picked);
        Click(page, Middle(Text(tree, "Кости")));                      // раскрыть группу
        Assert.Single(picked);
        Click(page, Middle(Text(tree, "Head")));                       // кость — её поворот
        Assert.Equal(("Turn", "Head"), picked[^1]);
        Assert.DoesNotContain(tree.Query<Label>(), label => label.text == "Сдвиг");
        var arrow = tree.Query<Label>().First(label => label.text == "▸" && Math.Abs(label.layout.y - Text(tree, "Head").layout.y) < 4);
        Click(page, Middle(arrow));                                    // стрелка у кости: внутри — «Сдвиг»
        Assert.Equal(2, picked.Count);                                 // стрелка только раскрывает, выбор не меняет
        Click(page, Middle(Text(tree, "Сдвиг")));
        Assert.Equal(("Place", "Head"), picked[^1]);
        tree.Show(Groups(), ("Place", "Head"));                        // редактор сказал, что выбрано: строка подсвечена
        page.Draw(Size);
        Assert.Contains(tree.Query<VisualElement>(className: "an-tree-on"), row => row.Query<Label>().Any(label => label.text == "Сдвиг"));
        Assert.Contains(tree.Query<Label>(), label => label.text == "Head");           // раскрытое осталось раскрытым
    }
}
