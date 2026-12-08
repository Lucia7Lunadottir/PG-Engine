using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;

namespace PG.Rendering.Mirrors;

/// <summary>Поля шейдера PgPanes.</summary>
public static class PgPanesKeys
{
    public static readonly ValueParameterKey<Vector4> PgPane0 = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> PgPane1 = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> PgPane2 = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> PgPaneOn = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> PgPaneTexel = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Texture> PgPaneSharp0 = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> PgPaneSharp1 = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> PgPaneSharp2 = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> PgPaneSoft0 = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> PgPaneSoft1 = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> PgPaneSoft2 = ParameterKeys.NewObject<Texture>();
}

/// <summary>Рассказывает сборке отражений о матовых плоскостях. Идеальное зеркало рисует своё стекло, а матовое подмешивается к самой поверхности: сколько — решают её Metallic и Roughness.</summary>
public sealed class SoftPanes
{
    public const int Most = 3;

    private readonly Vector4[] planes = new Vector4[Most];
    private readonly MirrorPass?[] passes = new MirrorPass?[Most];

    /// <summary>pass — null: в этом месте матовой плоскости нет.</summary>
    public void Use(int index, MirrorPass? pass, Vector3 point = default, Vector3 normal = default) =>
        (passes[index], planes[index]) = (pass, new Vector4(normal, Vector3.Dot(normal, point)));

    public void Tell(ParameterCollection to, Texture blank, float verticalFieldOfView, int width, int height)
    {
        to.Set(PgPanesKeys.PgPane0, planes[0]);
        to.Set(PgPanesKeys.PgPane1, planes[1]);
        to.Set(PgPanesKeys.PgPane2, planes[2]);
        float On(int i) => passes[i] is { Soft: not null } ? 1 : 0;
        to.Set(PgPanesKeys.PgPaneOn, new Vector4(On(0), On(1), On(2), height / 2f / MathF.Tan(MathUtil.DegreesToRadians(verticalFieldOfView) / 2)));
        to.Set(PgPanesKeys.PgPaneTexel, new Vector4(1f / width, 1f / height, 0, 0));
        Texture Sharp(int i) => On(i) > 0 ? passes[i]!.Picture : blank;
        Texture Soft(int i) => On(i) > 0 ? passes[i]!.Soft! : blank;
        to.Set(PgPanesKeys.PgPaneSharp0, Sharp(0));
        to.Set(PgPanesKeys.PgPaneSharp1, Sharp(1));
        to.Set(PgPanesKeys.PgPaneSharp2, Sharp(2));
        to.Set(PgPanesKeys.PgPaneSoft0, Soft(0));
        to.Set(PgPanesKeys.PgPaneSoft1, Soft(1));
        to.Set(PgPanesKeys.PgPaneSoft2, Soft(2));
    }
}
