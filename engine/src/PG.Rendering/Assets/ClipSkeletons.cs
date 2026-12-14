using PG.Core;
using PG.Core.Animation;

namespace PG.Rendering.Assets;

/// <summary>
/// Клип .anim из Unity не хранит скелет — только пути костей. Скелет ему находим сами: модель проекта, у которой больше всего
/// тех же костей (у неё — Пони). Тогда клип играет и на других скелетах (пони из Garry's Mod), переносом по цепочкам,
/// без настройки — как Avatar источника в Unity. Её жалоба 10.12: «Анимация для другого скелета, ни одна кость не совпала».
/// </summary>
public sealed class ClipSkeletons(ProjectFiles files, Func<string, ModelSettings> settings)
{
    private static readonly string[] Models = [".glb", ".gltf"];
    private Dictionary<string, Rig>? skeletons;

    public Clip Own(Clip clip)
    {
        if (!clip.FromUnity || clip.Source is not null) return clip;
        var bones = clip.Tracks.Select(t => t.Path.Split('/')[^1]).Where(n => n.Length > 0).ToHashSet();
        if (bones.Count == 0) return clip;
        var (best, most) = (default(Rig), 0);
        foreach (var rig in All().Values)
            if (rig.Nodes.Count(n => bones.Contains(n.Name)) is var found && found > most)
                (best, most) = (rig, found);
        return best is not null && most * 2 >= bones.Count ? clip with { Source = best } : clip;          // хотя бы половина костей клипа — её
    }

    /// <summary>Проект открыли заново или в нём новые модели: найти снова.</summary>
    public void Forget() => skeletons = null;

    private Dictionary<string, Rig> All()
    {
        if (skeletons is not null || files.Folder is not { } root) return skeletons ?? [];
        skeletons = [];
        foreach (var path in GameFiles.All(root).Where(p => Models.Contains(Path.GetExtension(p).ToLowerInvariant())))
        {
            var name = Path.GetRelativePath(root, path).Replace('\\', '/');
            if (name.StartsWith("Library/", StringComparison.Ordinal) || name.StartsWith(".pg/", StringComparison.Ordinal))
                continue;
            try
            {
                var file = ModelLoader.Open(path);
                if (file.LogicalSkins.Count == 0 || (file.DefaultScene ?? file.LogicalScenes.FirstOrDefault()) is not { } scene)
                    continue;
                var rig = RigReader.For(scene).Build(System.Numerics.Matrix4x4.Identity);
                if (settings(name).Chains is { Count: > 0 } chains) rig.Map = RigMap.Guess(rig.Nodes, chains);
                skeletons[name] = rig;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException or ArgumentException or SharpGLTF.Validation.SchemaException or SharpGLTF.Validation.DataException)
            {
                Console.Error.WriteLine($"{name}: {e.Message}");
            }
        }
        return skeletons;
    }
}
