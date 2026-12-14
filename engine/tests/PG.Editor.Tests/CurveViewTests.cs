using System.Numerics;
using System.Text.Json;
using PG.Editor.Animation;
using PG.Pages;
using PG.UIElements;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>
/// Поле кривых окна «Анимация»: ключи тянут по одному и группой, рамка выделяет, ручка меняет наклон, средняя кнопка
/// двигает вид, колесо с Ctrl — масштаб времени, клавиши Delete, A, подписи X Y Z прячут составляющую.
/// </summary>
public sealed class CurveViewTests
{
    private sealed class Ruler : IUiMeasure
    {
        public float Advance(char letter, float size, bool bold, string font) => size / 2;

        public Vector2 Picture(string name) => default;
    }

    /// <summary>Клип «в памяти»: делает с ключами то же, что редактор по просьбе окна, и помнит, о чём просили.</summary>
    private sealed class Clip : ICurveEdits
    {
        public List<(double Time, double[] Value, object? Mode)> Keys = [];
        public List<string> Gestures = [];
        public List<double> Dropped = [];
        public List<double> Added = [];
        public CurveView? View;

        public void Show() => View!.Show("clip|Position|", Read(), 1, true, 0);

        private List<CurveKey> Read() => [.. Keys.OrderBy(k => k.Time).Select(k =>
            CurveKey.Read(JsonSerializer.SerializeToElement(k.Mode is null ? [k.Time, k.Value] : new object[] { k.Time, k.Value, k.Mode })))];

        private int At(double time) => Keys.FindIndex(k => Math.Abs(k.Time - time) < 1e-4);

        public void Drag(IReadOnlyList<object?[]> moves, string gesture)
        {
            Gestures.Add(gesture);
            foreach (var move in moves)
            {
                int n = At((double)move[0]!);
                Keys[n] = ((double)move[1]!, (double[])move[2]!, Keys[n].Mode);
            }
            Show();
        }

        public void Mode(IReadOnlyList<double> times, object mode, string gesture)
        {
            Gestures.Add(gesture);
            foreach (double time in times) Keys[At(time)] = Keys[At(time)] with { Mode = mode is "" ? null : mode };
            Show();
        }

        public void Drop(IReadOnlyList<double> times)
        {
            Dropped.AddRange(times);
            Keys.RemoveAll(k => times.Any(t => Math.Abs(t - k.Time) < 1e-4));
            Show();
        }

        public void Add(double time) => Added.Add(time);
    }

    private static readonly Vector2 Size = new(700, 260);

    /// <summary>Поле 700 × 260 с дорожкой места: x идёт по этим ключам (время, x); y всегда 0.5, z — 0.</summary>
    private static (UiDocument Page, CurveView View, Clip Clip) Opened(params (double Time, double X)[] keys)
    {
        var clip = new Clip { Keys = [.. keys.Select(k => (k.Time, new[] { k.X, .5, 0 }, (object?)null))] };
        var page = new UiDocument(HtmlReader.Read($"<style>{EditorStyle.Css}</style>", _ => null), new Ruler());
        var view = new CurveView(clip);
        clip.View = view;
        view.style.width = Size.X;
        view.style.height = Size.Y;
        VisualElement.Of(page.Root).Add(view);
        page.Draw(Size);                                // раскладка дала полю размер: оно подогнало вид под него
        clip.Show();
        page.Draw(Size);
        return (page, view, clip);
    }

    private static void Drag(UiDocument page, Vector2 from, Vector2 to, int steps = 5)
    {
        page.Mouse(from, true);
        for (int i = 1; i <= steps; i++) page.Mouse(from + (to - from) * i / steps, true);
        page.Mouse(to, false);
        page.Draw(Size);
    }

    private static void Click(UiDocument page, Vector2 at)
    {
        page.Mouse(at, true);
        page.Mouse(at, false);
        page.Draw(Size);
    }

    [Fact]
    public void FieldTakesItsSizeFromTheLayout()
    {
        var (_, view, _) = Opened((0, 0), (.5, 4), (1, 0));
        Assert.Equal(700, view.Space.Width);
        Assert.Equal(260, view.Space.Height);
        Assert.True(view.Space.High > 4 && view.Space.Low < 0);       // вид подогнан: кривая видна целиком
    }

    [Fact]
    public void KeyIsDraggedInTimeAndValueAsOneUndoStep()
    {
        var (page, view, clip) = Opened((0, 0), (.5, 4), (1, 0));
        var start = view.Space.Point(1, 0);
        Drag(page, start, start + new Vector2(60, -30));
        var key = clip.Keys.OrderBy(k => k.Time).ElementAt(1);
        Assert.True(key.Time > .52 && key.Value[0] > 4.2, $"{key.Time} {key.Value[0]}");
        Assert.Equal(.5, key.Value[1]);                               // тянули X: Y не тронут
        Assert.Single(clip.Gestures.Distinct());                      // всё движение — одна отмена
    }

    [Fact]
    public void ShiftKeepsTimeCtrlKeepsValue()
    {
        var (page, view, clip) = Opened((0, 0), (.5, 4), (1, 0));
        var start = view.Space.Point(1, 0);
        page.Mouse(start, true);
        page.Modifiers(ctrl: false, shift: true, alt: false);
        page.Mouse(start + new Vector2(60, -30), true);
        page.Mouse(start + new Vector2(60, -30), false);
        var key = clip.Keys.OrderBy(k => k.Time).ElementAt(1);
        Assert.Equal(.5, key.Time);
        Assert.True(key.Value[0] > 4.2);
        page.Modifiers(false, false, false);
    }

    [Fact]
    public void FreeModeGivesArmsAndAnArmTurnsTheSlope()
    {
        var (page, view, clip) = Opened((0, 0), (.5, 4), (1, 0));
        Click(page, view.Space.Point(1, 0));
        var menu = view.Menu();
        Assert.Equal(5, menu.Texts.Count);
        Assert.True(menu.Choose(menu.Texts[4]));                      // «Своя: ручки»
        view.Space.ViewFixed = true;
        var arm = view.Space.ArmEnd(1, 0, 1);
        Drag(page, arm, arm + new Vector2(0, -60));
        var mode = (Dictionary<string, object>)clip.Keys.OrderBy(k => k.Time).ElementAt(1).Mode!;
        Assert.True(((double[])mode["out"])[0] > 3);
        Assert.Equal((double[])mode["in"], (double[])mode["out"]);    // ручки на одной прямой: кривая без излома
    }

    [Fact]
    public void DeleteDropsTheKeyAndDoubleClickAddsOne()
    {
        var (page, view, clip) = Opened((0, 0), (.5, 4), (1, 0));
        Click(page, view.Space.Point(1, 0));
        page.Key("Delete");
        Assert.Equal([.5], clip.Dropped);
        Assert.Equal(2, clip.Keys.Count);
        var empty = new Vector2(view.Space.XOf(.5), 20);
        Click(page, empty);
        Assert.Empty(clip.Added);                                     // один щелчок — только бегунок
        Click(page, empty);
        Assert.Single(clip.Added);
        Assert.Equal(.5, clip.Added[0], 2);
    }

    [Fact]
    public void BoxSelectsManyKeysAndTheyMoveTogether()
    {
        var (page, view, clip) = Opened((0, 0), (.4, 4), (.6, 4), (1, 0));
        var space = view.Space;
        space.ViewFixed = true;
        var (a, b) = (space.Point(1, 0), space.Point(2, 0));
        Drag(page, a - new Vector2(15, 15), b + new Vector2(15, 15));                  // рамкой
        Assert.Equal([.4, .6], space.Selection.Times());
        Assert.Empty(clip.Gestures);                                                    // рамка ничего не правит
        Drag(page, a, a + new Vector2(0, space.YOf(2) - space.YOf(4)));                // потянула один — едут оба
        Assert.Equal([0, 2, 2, 0], clip.Keys.OrderBy(k => k.Time).Select(k => Math.Round(k.Value[0], 1)));
        Assert.Single(clip.Gestures.Distinct());
        page.Mouse(a, false);
        page.Type("a");
        Assert.Equal(4, space.Selection.Times().Count);
        space.Selection.Clear();
        space.Selection.Add(.4, 0);
        space.Selection.Add(.6, 0);
        page.Key("Delete");
        Assert.Equal([.4, .6], clip.Dropped);
    }

    [Fact]
    public void ChannelLabelHidesAPartAndWheelZooms()
    {
        var (page, view, _) = Opened((0, 0), (.5, 4), (1, 0));
        var space = view.Space;
        Assert.Equal([0, 1, 2], space.Visible());
        Click(page, new Vector2(700 - 8 - 2 * 22 + 10, 10));          // подпись «Y»: вторая из трёх справа сверху
        Assert.Equal([0, 2], space.Visible());
        double span = space.Span;
        double tall = space.High - space.Low;
        page.Wheel(new Vector2(space.XOf(.5), 100), 1);               // колесо — значения крупнее
        Assert.True(space.High - space.Low < tall);
        Assert.Equal(span, space.Span);
        page.Modifiers(ctrl: true, shift: false, alt: false);
        page.Wheel(new Vector2(space.XOf(.5), 100), 1);               // с Ctrl — время крупнее
        Assert.True(space.Span < span);
        page.Modifiers(false, false, false);
        page.Mouse(new Vector2(300, 100), false);
        page.Type("f");                                               // F — снова показать всё
        Assert.Equal(1, space.Span);
    }

    [Fact]
    public void MiddleButtonMovesTheViewAndEditsNothing()
    {
        var (page, view, clip) = Opened((0, 0), (.5, 4), (1, 0));
        var space = view.Space;
        double low = space.Low;
        var key = space.Point(1, 0);
        page.Modifiers(ctrl: false, shift: false, alt: false, middle: true);
        page.Mouse(key, true);                                        // средней кнопкой прямо по ключу
        page.Mouse(key + new Vector2(0, 40), true);
        page.Mouse(key + new Vector2(0, 40), false);
        page.Modifiers(false, false, false);
        Assert.True(space.Low > low);                                 // вид уехал за мышью
        Assert.True(space.ViewFixed);
        Assert.Empty(clip.Gestures);                                  // а ключ остался на месте
        Assert.Equal(4, clip.Keys.OrderBy(k => k.Time).ElementAt(1).Value[0]);
    }
}
