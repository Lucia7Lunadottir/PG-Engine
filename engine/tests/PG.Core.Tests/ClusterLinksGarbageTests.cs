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
}
