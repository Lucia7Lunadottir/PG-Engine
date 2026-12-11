using PG.Rendering.Animation;
using PG.Rendering.Assets;
using Stride.Rendering;

namespace PG.EditorHost;

/// <summary>Показывает списки копий из кода игры (MeshInstances).</summary>
public sealed class PlayInstances(World world, ModelBatches batches, AssetLibrary assets, Action<string> missing)
{
    private sealed class Shown(ResidentSet? set)
    {
        public readonly ResidentSet? Set = set;
        public int Version = -1;
    }

    private readonly Dictionary<MeshInstances, Shown> shown = [];
    private readonly List<MeshInstances> gone = [];

    public IEnumerable<(string Model, string Material)> Used => shown.Keys.Select(o => (o.Model, o.Material));

    /// <summary>Игра кончилась или началась заново.</summary>
    public void Clear()
    {
        foreach (var seen in shown.Values) seen.Set?.Dispose();
        shown.Clear();
    }

    public void Step()
    {
        world.TakeInstances(one => shown[one] = new Shown(Make(one)));
        foreach (var (one, seen) in shown)
        {
            if (one.Gone)
            {
                seen.Set?.Dispose();
                gone.Add(one);
            }
            else if (seen.Set is { } set)
            {
                if (seen.Version != one.Version)
                {
                    seen.Version = one.Version;
                    one.Read(set.Replace);
                }
                set.Refresh();
            }
        }
        foreach (var one in gone) shown.Remove(one);
        gone.Clear();
    }

    private ResidentSet? Make(MeshInstances one)
    {
        // без расширения — встроенная форма (Plane, Cube…): подсветка клеток работает и без своей модели
        var file = Path.HasExtension(one.Model) ? assets.Model(one.Model) : assets.Primitive(one.Model);
        if (file is not { Poses: not null })
        {
            missing(one.Model);
            return null;
        }
        return batches.Instances(file, assets.MaterialsOf(one.Model, file, one.Material), one.Shadows);
    }
}
