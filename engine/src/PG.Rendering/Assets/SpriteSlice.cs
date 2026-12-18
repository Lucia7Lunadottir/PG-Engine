using System.Numerics;
using PG.Core;

namespace PG.Rendering.Assets;

/// <summary>Спрайт, вырезанный из картинки: кусок в пикселях (угол слева сверху, размер) и опора в долях куска.</summary>
public readonly record struct SpriteSlice(Vector2 Position, Vector2 Size, Vector2 Pivot)
{
    /// <summary>Спрайты картинки по именам — из её настроек («import» → Sprites). Кусок без размера пропускается.</summary>
    public static IReadOnlyDictionary<string, SpriteSlice> ReadAll(ComponentReader values)
    {
        var found = new Dictionary<string, SpriteSlice>();
        foreach (var (name, slice) in values.List("Sprites", Read))
            if (name.Length > 0 && slice.Size.X > 0 && slice.Size.Y > 0) found.TryAdd(name, slice);
        return found;
    }

    private static (string Name, SpriteSlice Slice) Read(ComponentReader row) =>
        (row.Text("Name", ""), new SpriteSlice(row.Vector2("Position", Vector2.Zero), row.Vector2("Size", Vector2.Zero), row.Vector2("Pivot", new Vector2(.5f))));
}
