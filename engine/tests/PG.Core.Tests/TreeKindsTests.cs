using System.Text.Json;
using PG.Core;
using PG.Core.Terrains;
using Xunit;

namespace PG.Core.Tests;

/// <summary>Её 16.12: у Trees несколько видов деревьев, у вида — модель или префаб.</summary>
public class TreeKindsTests
{
    private static ComponentReader Trees(string json) => new(JsonDocument.Parse(json).RootElement.Clone());

    [Fact]
    public void Old_forest_without_kinds_reads_as_first_kind()
    {
        var old = Convert.ToBase64String(Zip([1, 2, 3, 4]));
        var all = TreeData.Read(old);
        Assert.Single(all);
        Assert.Equal(0, all[0].KindIndex);
        Assert.Equal(4, all[0].Scale);
    }

    [Fact]
    public void New_forest_keeps_kind_of_each_tree()
    {
        var text = TreeData.Write([new(1, 2, 0, 1, 0), new(3, 4, 0, 1, 2)]);
        Assert.StartsWith(TreeData.Version, text);
        Assert.Equal([0, 2], TreeData.Read(text).Select(t => t.KindIndex));
    }

    [Fact]
    public void Prefab_kind_takes_its_mesh_renderer()
    {
        var prefab = JsonDocument.Parse("""{"root":"a","items":{"a":{"components":{}},"b":{"components":{"MeshRenderer":{"Model":"Pine.glb","Material":"Bark.pgmat"}}}}}""").RootElement;
        var kinds = TreeKinds.Of(Trees("""{"Kinds":[{"Model":"Oak.glb","Weight":2},{"Model":"Pine.pgprefab","Materials":{"#1":"Mine.pgmat"},"Weight":1}]}"""),
            name => name == "Pine.pgprefab" ? prefab : null);
        Assert.Equal(["Oak.glb", "Pine.glb"], kinds.Select(k => k.Model));
        Assert.Equal("Bark.pgmat", kinds[1].Material);
        Assert.Equal([2f, 1f], kinds.Select(k => k.Weight));
        Assert.Equal("Mine.pgmat", kinds[1].Materials.GetProperty("#1").GetString());
    }

    [Fact]
    public void No_kinds_means_the_old_model()
    {
        var kinds = TreeKinds.Of(Trees("""{"Model":"Oak.glb","Material":"Leaf.pgmat"}"""), _ => null);
        Assert.Equal("Oak.glb", Assert.Single(kinds).Model);
    }

    [Fact]
    public void Pick_follows_weights()
    {
        Assert.Equal(0, TreeKinds.Pick([1, 3], .2f));
        Assert.Equal(1, TreeKinds.Pick([1, 3], .3f));
        Assert.Equal(0, TreeKinds.Pick([0, 0], .9f));
    }

    private static byte[] Zip(float[] numbers)
    {
        using var result = new MemoryStream();
        using (var zip = new System.IO.Compression.ZLibStream(result, System.IO.Compression.CompressionLevel.Fastest))
            zip.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(numbers.AsSpan()));
        return result.ToArray();
    }

    /// <summary>Перенос с editor trees.planted (кисть леса теперь в движке): вид — по весам, не ближе gap, размер в пределах.</summary>
    [Fact]
    public void Brush_plants_every_kind_by_weight_keeping_the_gap()
    {
        var all = new List<TreePlace>();
        int planted = TreeData.Plant(all, System.Numerics.Vector2.Zero, 50, .5f, 200, new System.Numerics.Vector2(.8f, 1.2f), [1, 3], new System.Random(1));
        Assert.Equal(200, planted);
        Assert.Contains(all, t => t.KindIndex == 0);
        Assert.True(all.Count(t => t.KindIndex == 1) > all.Count(t => t.KindIndex == 0) * 2);
        Assert.All(all, t => Assert.InRange(t.Scale, .8f, 1.2f));
        for (int a = 0; a < all.Count; a++)
            for (int b = a + 1; b < all.Count; b++)
                Assert.True(new System.Numerics.Vector2(all[a].X - all[b].X, all[a].Z - all[b].Z).Length() >= .5f);
        Assert.Equal(200, TreeData.RemoveNear(all, System.Numerics.Vector2.Zero, 100));
        Assert.Empty(all);
    }
}
