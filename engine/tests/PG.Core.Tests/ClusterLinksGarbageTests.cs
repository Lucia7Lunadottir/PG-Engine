using System.Numerics;
using PG.Core.Baking;
using Xunit;

namespace PG.Core.Tests;

/// <summary>Набор, который идёт один: в нём считают память всего процесса, и соседние тесты портили бы счёт.</summary>
[CollectionDefinition("Alone", DisableParallelization = true)]
public sealed class AloneCollection;

/// <summary>
/// Её профайлер 15.12 («вместе трава и Terrain лагают»; «Кто сорит»: Entry, Int32[], Dictionary — десятки мегабайт).
/// Таблица кластеров живого света строится заново, когда камера уходит далеко, и на каждый кластер заводился свой
/// словарь. Замер на этой комнате (728 кластеров): было 5,5 МБ мусора при таблице 1,4 МБ, стало 1,5 МБ.
/// </summary>
[Collection("Alone")]
public sealed class ClusterLinksGarbageTests
{
    [Fact]
    public void RebuildingLinksLeavesOnlyTheTableAsGarbage()
    {
        var s = ClusterScene.Make(ClusterLightTests.Spot(1), new Vector3(-6), new Vector3(6), .75f);
        ClusterLinks.Between(s, 256);                               // первый раз: потоки заводят свои черновики
        ClusterLinks.Between(s, 256);
        long garbage = long.MaxValue;
        long table = 0;
        for (int attempt = 0; attempt < 5; attempt++)               // меньшее из пяти: рядом могут работать потоки других наборов
        {
            long before = GC.GetTotalAllocatedBytes(true);
            var links = ClusterLinks.Between(s, 256);
            garbage = Math.Min(garbage, GC.GetTotalAllocatedBytes(true) - before);
            table = links.Target.Length * (sizeof(int) + 16L) * 2 + s.Fine * 64L;       // строки (int, Vector4) и готовые массивы
        }
        Assert.True(garbage < table * 2, $"мусора {garbage / 1024} КБ при таблице {table / 1024} КБ на {s.Fine} кластеров");
    }

    /// <summary>
    /// Кубики сцены раскладывают заново каждые полсекунды полёта. Прежние отдали (Release) — новая раскладка того же размера
    /// берёт их массивы, а не заводит свои, и старого цвета в них нет.
    /// </summary>
    [Fact]
    public void ReleasedCubesAreUsedAgainAndClean()
    {
        var scene = ClusterLightTests.Spot(1);
        var first = ColorCells.Make(scene, new Vector3(-6), new Vector3(12), .5f);
        uint[] colors = [.. first.Cells];
        var (cells, glows) = (first.Cells, first.Glows);
        first.Release();
        var empty = scene with { Points = [.. scene.Points.Select(p => p + new Vector3(100))] };       // та же коробка, но сцена мимо неё
        var second = ColorCells.Make(empty, new Vector3(-6), new Vector3(12), .5f);
        Assert.True(ReferenceEquals(second.Cells, cells) || ReferenceEquals(second.Cells, glows), "массив взят новый, а не из запаса");
        Assert.All(second.Cells, c => Assert.Equal(0u, c));
        second.Release();
        var third = ColorCells.Make(scene, new Vector3(-6), new Vector3(12), .5f);
        Assert.Equal(colors, third.Cells);
    }

    /// <summary>
    /// Строки света для видеокарты пишут заново на каждый сдвиг слоя за камерой: массив той же длины берётся из запаса
    /// и приходит чистым; другой длины — новый; запас не растёт без конца.
    /// </summary>
    [Fact]
    public void StockGivesTheSameArrayBackClean()
    {
        var stock = new ArrayStock<Vector4>(2);
        var first = stock.Take(8);
        first[3] = Vector4.One;
        stock.Give(first);
        Assert.NotSame(first, stock.Take(9));                   // другой длины — не тот
        var again = stock.Take(8);
        Assert.Same(first, again);
        Assert.All(again, v => Assert.Equal(Vector4.Zero, v));
        Assert.NotSame(first, stock.Take(8));                   // взяли — в запасе его больше нет
        var (a, b, c) = (new Vector4[4], new Vector4[5], new Vector4[6]);
        stock.Give(a);
        stock.Give(b);
        stock.Give(c);                                          // запас на два: самый старый ушёл
        Assert.NotSame(a, stock.Take(4));
        Assert.Same(b, stock.Take(5));
        Assert.Same(c, stock.Take(6));
    }

    /// <summary>Шумоподавитель с соседями-структурой (живой свет, без мусора) считает то же, что с функцией (запекание).</summary>
    [Fact]
    public void DenoiseWithStructNeighboursMatchesTheFunction()
    {
        var mine = new Probe(new Vector4(1, 2, 3, 4), new Vector4(.5f), new Vector4(0, 1, 0, 2));
        Probe? Side(int axis, int sign) => axis == 1 && sign > 0 ? null : new Probe(new Vector4(axis + sign), new Vector4(sign * .25f), new Vector4(axis));
        var room = (new Vector3(5, .2f, 5), new Vector3(5, 5, .1f));          // вверх и назад — стена ближе соседа
        var asked = ProbeDenoise.Mix(mine, room, 1, 2, Side);
        var given = ProbeDenoise.Mix(mine, room, 1, 2, new Sides(Side));
        Assert.Equal(asked, given);
        Assert.NotEqual(mine, given);
        long before = GC.GetAllocatedBytesForCurrentThread();
        var sides = new Sides(Side);
        for (int i = 0; i < 1000; i++) given = ProbeDenoise.Mix(mine, room, 1, 2, sides);
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 200_000, "шумоподавитель сорит на каждую точку");
    }

    private readonly struct Sides(Func<int, int, Probe?> side) : ProbeDenoise.INeighbours
    {
        public Probe? At(int axis, int sign) => side(axis, sign);
    }
}
