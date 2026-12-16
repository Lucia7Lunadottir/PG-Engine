using System.Numerics;
using PG.Core.Baking;
using Xunit;

namespace PG.Core.Tests;

/// <summary>Таблица живого света на диске (16.12): прочитанная — та же до бита, что построенная; другие стены — другой ключ.</summary>
public sealed class ClusterCacheTests
{
    [Fact]
    public void Saved_table_reads_back_the_same()
    {
        var folder = Directory.CreateTempSubdirectory("pg-light-cache").FullName;
        var was = ClusterCache.Folder;
        try
        {
            ClusterCache.Folder = folder;
            var scene = ClusterLightTests.Spot(50);
            var (low, high) = (new Vector3(-6), new Vector3(6));
            var made = ClusterScene.Make(scene, low, high, .75f);
            var links = ClusterLinks.Between(made, 32);
            var key = ClusterCache.Key(scene, low, high, .75f, 32);
            ClusterCache.Save(key, made, links);
            var (read, readLinks) = ClusterCache.Load(scene, key)!.Value;
            Assert.Equal(made.Count, read.Count);
            Assert.Equal(made.Points, read.Points);
            Assert.Equal(made.LightPoints, read.LightPoints);
            Assert.Equal(made.Albedo, read.Albedo);
            Assert.Equal(made.Parent, read.Parent);
            Assert.Equal(made.Neighbours.SelectMany(n => n), read.Neighbours.SelectMany(n => n));
            Assert.Equal(links.Start, readLinks.Start);
            Assert.Equal(links.Target, readLinks.Target);
            Assert.Equal(links.Weight, readLinks.Weight);
            Assert.Equal(links.Open, readLinks.Open);
            for (int t = 0; t < scene.Points.Length / 3; t++)      // кластер по месту попадания на каждом треугольнике — тот же
            {
                var middle = (scene.Points[t * 3] + scene.Points[t * 3 + 1] + scene.Points[t * 3 + 2]) / 3;
                Assert.Equal(made.At(middle, t), read.At(middle, t));
            }
            var moved = scene with { Points = [.. scene.Points.Select(p => p + Vector3.UnitX)] };
            Assert.NotEqual(key, ClusterCache.Key(moved, low, high, .75f, 32));      // стены другие — строить заново
            Assert.Null(ClusterCache.Load(moved, ClusterCache.Key(moved, low, high, .75f, 32)));
        }
        finally
        {
            ClusterCache.Folder = was;
            Directory.Delete(folder, true);
        }
    }
}
