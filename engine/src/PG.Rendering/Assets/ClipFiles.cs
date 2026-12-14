using PG.Core;
using PG.Core.Animation;
using SharpGLTF.Schema2;
using SharpGLTF.Validation;

namespace PG.Rendering.Assets;

/// <summary>Анимации из файлов: .anim (Unity) и .glb/.gltf.</summary>
public static class ClipFiles
{
    /// <summary>chains — правки карты скелета модели, из которой клипы (её настройки): с ними перенос на другие скелеты точнее.</summary>
    public static IReadOnlyList<Clip> Read(string path, IReadOnlyDictionary<string, string>? chains = null) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".anim" => [UnityClip.Read(Path.GetFileNameWithoutExtension(path), GameFiles.ReadLines(path))],
        ".pganim" => [ReadOwn(path)],
        _ => ReadGltf(path, chains),
    };

    private static Clip ReadOwn(string path)
    {
        using var json = System.Text.Json.JsonDocument.Parse(GameFiles.ReadAllBytes(path));
        return PgClip.Read(Path.GetFileNameWithoutExtension(path), json.RootElement);
    }

    private static List<Clip> ReadGltf(string path, IReadOnlyDictionary<string, string>? chains)
    {
        var file = ModelLoader.Open(path);
        var scene = file.DefaultScene ?? file.LogicalScenes.FirstOrDefault();
        var source = scene is null || file.LogicalSkins.Count == 0 ? null : RigReader.For(scene).Build(System.Numerics.Matrix4x4.Identity);       // для переноса на другие скелеты
        if (source is not null && chains is { Count: > 0 }) source.Map = RigMap.Guess(source.Nodes, chains);
        return file.LogicalAnimations.Select((animation, i) => new Clip(animation.Name ?? $"Clip {i + 1}", animation.Duration, true,
            file.LogicalNodes.Select(node => Track(node, animation)).OfType<ClipTrack>().ToList()) { Shapes = Shapes(file, animation), Source = source }).ToList();
    }

    private static Dictionary<string, float[]> Shapes(ModelRoot file, SharpGLTF.Schema2.Animation animation)
    {
        var result = new Dictionary<string, float[]>();
        foreach (var node in file.LogicalNodes)
        {
            if (node.Mesh is null || animation.FindMorphChannel(node)?.GetMorphSampler() is not { } sampler)
                continue;
            var curve = sampler.CreateCurveSampler(true);
            var frames = Enumerable.Range(0, Clip.FramesIn(animation.Duration)).Select(i => curve.GetPoint(Clip.TimeOf(i, animation.Duration)).ToArray()).ToArray();
            for (int n = 0; n < frames[0].Length; n++)
                result.TryAdd(MeshShape.NameOf(node.Mesh, n), frames.Select(f => f[n]).ToArray());
        }
        return result;
    }

    private static ClipTrack? Track(SharpGLTF.Schema2.Node node, SharpGLTF.Schema2.Animation animation)
    {
        float length = animation.Duration;
        T[]? All<T>(IAnimationSampler<T>? sampler)
        {
            if (sampler is null) return null;
            var curve = sampler.CreateCurveSampler(true);
            return Enumerable.Range(0, Clip.FramesIn(length)).Select(i => curve.GetPoint(Clip.TimeOf(i, length))).ToArray();
        }
        var rotations = All(animation.FindRotationChannel(node)?.GetRotationSampler());
        var positions = All(animation.FindTranslationChannel(node)?.GetTranslationSampler());
        var scales = All(animation.FindScaleChannel(node)?.GetScaleSampler());
        return rotations is null && positions is null && scales is null ? null
            : new ClipTrack(node.Name ?? "") { Rotations = rotations, Positions = positions, Scales = scales };
    }
}
