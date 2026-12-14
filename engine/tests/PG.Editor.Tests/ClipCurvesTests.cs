using System.Text.Json;
using PG.Editor.Animation;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>
/// Математика кривых клипа на C# считает то же, что редактор и игра (editor/pg_editor/core/anim/anim_clip.py):
/// числа в проверках посчитаны той функцией.
/// </summary>
public sealed class ClipCurvesTests
{
    private static List<CurveKey> Keys(string json) => [.. JsonDocument.Parse(json).RootElement.EnumerateArray().Select(CurveKey.Read)];

    /// <summary>Три ключа места: x идёт 0 → 4 → 0; mode — вид кривой после первого ключа (как он пишется в клип).</summary>
    private static List<CurveKey> Hill(string mode) =>
        Keys($"[[0, [0, 0.5, 0]{(mode.Length > 0 ? ", " + mode : "")}], [0.5, [4, 0.5, 0]], [1, [0, 0.5, 0]]]");

    private static double X(List<CurveKey> keys, double time, bool smooth = true) => Math.Round(ClipCurves.Curve(keys, 0, time, smooth)[0], 6);

    [Theory]
    [InlineData("", 0.625, 2.0, 3.584)]
    [InlineData("\"linear\"", 1.0, 2.0, 3.2)]
    [InlineData("\"step\"", 0.0, 0.0, 0.0)]
    [InlineData("\"auto\"", 0.625, 2.0, 3.584)]
    [InlineData("{\"in\": [0, 0, 0], \"out\": [16, 0, 0]}", 1.75, 3.0, 3.84)]
    public void CurveBetweenKeysMatchesTheEditor(string mode, double early, double middle, double late)
    {
        var keys = Hill(mode);
        Assert.Equal(early, X(keys, .125));
        Assert.Equal(middle, X(keys, .25));
        Assert.Equal(late, X(keys, .4));
    }

    [Fact]
    public void PlainKeysGoStraightWhenTheClipIsNotSmooth()
    {
        Assert.Equal(1.0, X(Hill(""), .125, smooth: false));
        Assert.Equal(.625, X(Hill(""), .125, smooth: true));          // отрицательная проверка: с «плавно» — кривая, не прямая
    }

    [Fact]
    public void AutoSlopesAreGentleAndDoNotOvershoot()
    {
        var keys = Keys("[[0, [0.0]], [0.3, [1.0], \"auto\"], [0.5, [5.0], \"auto\"], [1, [5.5], \"auto\"], [1.5, [2.0]]]");
        double[] slopes = [.. Enumerable.Range(0, 5).Select(n => Math.Round(ClipCurves.Slopes(keys, n).In[0], 6))];
        Assert.Equal([0.0, 10.0, 3.0, 0.0, 0.0], slopes);            // на вершине (ключ 3) наклон ноль: кривая не перелетает
        Assert.Equal(0.296296, Math.Round(ClipCurves.Curve(keys, 0, .2)[0], 6));
        Assert.Equal(3.175, Math.Round(ClipCurves.Curve(keys, 1, .4)[0], 6));
        Assert.Equal(5.468, Math.Round(ClipCurves.Curve(keys, 2, .8)[0], 6));
        Assert.Equal(4.268, Math.Round(ClipCurves.Curve(keys, 3, 1.2)[0], 6));
        for (int s = 0; s <= 50; s++) Assert.True(ClipCurves.Curve(keys, 2, .5 + s * .01)[0] <= 5.5 + 1e-9);
    }

    [Fact]
    public void NumbersTextAndSteppedKeysFromOtherPrograms()
    {
        var numbers = Keys("[[0, 2.0, \"auto\"], [1, 3.0, \"auto\"], [2, 10.0]]");
        Assert.False(numbers[0].Many);
        Assert.Equal(3.0, ClipCurves.Slopes(numbers, 1).Out[0]);
        Assert.Equal(2.125, ClipCurves.Curve(numbers, 0, .5)[0]);
        var words = Keys("[[0, \"a\"], [1, \"b\"]]");                 // выбор из списка: на графике — ноль, меняется ступенькой
        Assert.True(words[0].Text);
        Assert.Same(words[0].Values, ClipCurves.Curve(words, 0, .5));
        Assert.Same(words[1].Values, ClipCurves.Curve(words, 0, 1));
        var stepped = Keys("[[0, [0, 0, 0], {\"in\": [0, 0, 0], \"out\": [5, 5, 5], \"step\": true}], [1, [1, 1, 1]]]");
        Assert.Equal([0.0, 0.0, 0.0], ClipCurves.Curve(stepped, 0, .5));      // ступенька из .anim: наклон не мешает
    }

    [Fact]
    public void SelectionKeepsPartsAndFollowsMovedKeys()
    {
        var chosen = new KeySelection();
        chosen.Only(.4, 0);
        chosen.Add(.6, 0);
        chosen.Add(.6, 2);
        Assert.Equal([.4, .6], chosen.Times());
        Assert.Equal([0, 2], chosen.PartsAt(.6).Order());
        chosen.Toggle(.4, 0);
        Assert.False(chosen.HasKey(.4));
        chosen.Moved(new Dictionary<double, double> { [.6] = .7 });
        Assert.True(chosen.Has(.7, 2));
        chosen.Keep(Keys("[[0, [1, 1, 1]]]"));                        // ключа в 0.7 больше нет
        Assert.False(chosen.Any);
    }

    [Fact]
    public void GroupMoveStopsAtNeighboursAndEdges()
    {
        var space = new CurveSpace();
        space.Show("t", Keys("[[0, [0.0]], [0.4, [4.0]], [0.6, [4.0]], [1, [0.0]]]"), 1, true, dragging: false);
        space.Selection.Add(.4, 0);
        space.Selection.Add(.6, 0);
        var move = new GroupMove(space);
        var moves = move.To(dt: 5, dv: -2);                           // далеко вправо: упрутся в ключ на 1.0
        Assert.Equal(2, moves.Count);
        Assert.Equal(.6, moves[0][0]);                                // вправо — с последнего, чтобы ключи не сливались
        Assert.True((double)moves[0][1]! < 1 - GroupMove.Same);
        Assert.Equal([2.0], (double[])moves[0][2]!);
        Assert.Equal(Math.Round((double)moves[0][1]! - .6, 4), Math.Round((double)moves[1][1]! - .4, 4));     // оба уехали одинаково
        var back = move.To(dt: -5, dv: 0);                            // от начала, а не от того, где сейчас
        Assert.True((double)back[0][1]! > GroupMove.Same);
        Assert.Equal([4.0], (double[])back[0][2]!);
    }
}
