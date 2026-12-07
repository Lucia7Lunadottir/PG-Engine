using PG.Core.Animation;
using SharpGLTF.Schema2;
using SharpGLTF.Validation;

namespace PG.Rendering.Assets;

/// <summary>Анимации из файлов: .anim (Unity) и .glb/.gltf.</summary>
public static class ClipFiles
{
    public static IReadOnlyList<Clip> Read(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".anim" => [UnityClip.Read(Path.GetFileNameWithoutExtension(path), File.ReadLines(path))],
        _ => ReadGltf(path),
    };

    private static List<Clip> ReadGltf(string path)
    {
        var file = ModelRoot.Load(path, new ReadSettings { Validation = ValidationMode.TryFix });
        return file.LogicalAnimations.Select((animation, i) => new Clip(animation.Name ?? $"Clip {i + 1}", animation.Duration, true,
            file.LogicalNodes.Select(node => Track(node, animation)).OfType<ClipTrack>().ToList())).ToList();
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
