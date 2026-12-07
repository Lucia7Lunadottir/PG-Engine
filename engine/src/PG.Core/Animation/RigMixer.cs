using System.Numerics;

namespace PG.Core.Animation;

/// <summary>Слой анимации для смешивания: клипы с весами, вес слоя и какие кости он трогает.</summary>
public sealed class MixLayer
{
    public float Weight = 1;
    public IReadOnlySet<string>? Mask;
    public readonly List<(Clip Clip, float Part, float Weight)> Clips = [];
}
