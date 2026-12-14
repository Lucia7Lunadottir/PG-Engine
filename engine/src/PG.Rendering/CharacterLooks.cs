using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Materials;
using Stride.Rendering.Materials.ComputeColors;

namespace PG.Rendering;

/// <summary>Поля шейдера PgHairLight.</summary>
public static class PgHairLightKeys
{
    public static readonly ValueParameterKey<Vector4> PgHairShine = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> PgHairSecond = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> PgHairShape = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> PgHairMode = ParameterKeys.NewValue<Vector4>();
}

/// <summary>Поля шейдера PgEyeLight.</summary>
public static class PgEyeLightKeys
{
    public static readonly ValueParameterKey<Vector4> PgEyeLook = ParameterKeys.NewValue<Vector4>();
}

/// <summary>Поля шейдера PgEyeColor.</summary>
public static class PgEyeColorKeys
{
    public static readonly ValueParameterKey<Vector4> PgIrisShape = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> PgIrisTint = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Texture> PgIrisPicture = ParameterKeys.NewObject<Texture>();
}

/// <summary>Волосы: блики вдоль пряди и просвечивание. Значения по умолчанию — как в шейдере волос из World without Time.</summary>
public sealed record HairLook
{
    public Color3 ShineColor { get; init; } = new(1f, 1f, 1f);
    public float Shine { get; init; } = .25f;
    public float Shift { get; init; } = .1f;
    public float Sharpness { get; init; } = 120f;
    public Color3 SecondColor { get; init; } = new(.55f, .65f, 1f);
    public float SecondShine { get; init; } = .6f;
    public float SecondShift { get; init; } = -.25f;
    public float SecondSharpness { get; init; } = 40f;

    /// <summary>Сколько света проходит насквозь, когда свет сзади.</summary>
    public float Backlight { get; init; } = 1f;

    /// <summary>Пряди идут вдоль U развёртки; иначе вдоль V.</summary>
    public bool AlongU { get; init; }
}

/// <summary>Глаз: где радужка на развёртке, насколько она глубже роговицы, блик.</summary>
public sealed record EyeLook
{
    public System.Numerics.Vector2 IrisCenter { get; init; } = new(.5f, .5f);

    /// <summary>Радиус радужки в долях развёртки.</summary>
    public float IrisSize { get; init; } = .25f;

    /// <summary>Насколько радужка глубже роговицы: 0 — на поверхности.</summary>
    public float IrisDepth { get; init; } = .3f;

    /// <summary>Тёмное кольцо по краю радужки, 0…1.</summary>
    public float LimbalRing { get; init; } = .5f;

    public float Shine { get; init; } = 1f;
}

/// <summary>Стили Hair и Eye: читает их поля и отдаёт шейдерам. Realistic — как в жизни, Painted — как в Kingdom Hearts (тени не падают).</summary>
public static class CharacterLooks
{
    public static bool Painted(MaterialLook look) => look.Look == "Painted";

    /// <summary>number, color, text, flag — как прочитать поле материала (из .pgmat или из поверхности Shader Graph).</summary>
    public static (HairLook Hair, EyeLook Eye) Read(Func<string, float, float> number, Func<string, System.Numerics.Vector3, Color3> color, Func<string, string, string> text)
    {
        var hair = new HairLook();
        var eye = new EyeLook();
        return (new HairLook
        {
            ShineColor = color("HairShineColor", Vector(hair.ShineColor)),
            Shine = number("HairShine", hair.Shine),
            Shift = number("HairShift", hair.Shift),
            Sharpness = number("HairSharpness", hair.Sharpness),
            SecondColor = color("HairSecondColor", Vector(hair.SecondColor)),
            SecondShine = number("HairSecondShine", hair.SecondShine),
            SecondShift = number("HairSecondShift", hair.SecondShift),
            SecondSharpness = number("HairSecondSharpness", hair.SecondSharpness),
            Backlight = Math.Max(0, number("HairBacklight", hair.Backlight)),
            AlongU = text("HairStrands", "V") == "U",
        }, new EyeLook
        {
            IrisCenter = new(number("IrisCenterU", eye.IrisCenter.X), number("IrisCenterV", eye.IrisCenter.Y)),
            IrisSize = Math.Max(.001f, number("IrisSize", eye.IrisSize)),
            IrisDepth = Math.Max(0, number("IrisDepth", eye.IrisDepth)),
            LimbalRing = Math.Clamp(number("LimbalRing", eye.LimbalRing), 0, 1),
            Shine = Math.Max(0, number("EyeShine", eye.Shine)),
        });
    }

    private static System.Numerics.Vector3 Vector(Color3 c) => new(c.R, c.G, c.B);

    /// <summary>Свой свет для волос и глаз; у глаза с картинкой — ещё и радужка с глубиной.</summary>
    public static bool Describe(MaterialAttributes parts, MaterialLook look)
    {
        if (look.Style is not ("Hair" or "Eye")) return false;
        parts.DiffuseModel = new OwnLight { Shader = look.Style == "Hair" ? "PgHairLight" : "PgEyeLight" };
        if (look.Style == "Eye" && look.Texture is not null && look.Graph is null)
            parts.Diffuse = new MaterialDiffuseMapFeature(new ComputeShaderClassColor { MixinReference = "PgEyeColor" });
        return true;
    }

    public static void Fill(ParameterCollection to, MaterialLook look)
    {
        float painted = Painted(look) ? 1 : 0;
        if (look.Style == "Hair")
        {
            var (h, first, second) = (look.Hair, look.Hair.ShineColor.ToLinear(), look.Hair.SecondColor.ToLinear());
            to.Set(PgHairLightKeys.PgHairShine, new Vector4(first.R, first.G, first.B, Math.Max(0, h.Shine)));
            to.Set(PgHairLightKeys.PgHairSecond, new Vector4(second.R, second.G, second.B, Math.Max(0, h.SecondShine)));
            to.Set(PgHairLightKeys.PgHairShape, new Vector4(h.Shift, h.SecondShift, h.Sharpness, h.SecondSharpness));
            to.Set(PgHairLightKeys.PgHairMode, new Vector4(h.Backlight, painted, h.AlongU ? 1 : 0, 0));
        }
        if (look.Style != "Eye") return;
        var e = look.Eye;
        to.Set(PgEyeLightKeys.PgEyeLook, new Vector4(e.Shine, painted, 0, 0));
        var tint = look.Color.ToLinear();
        to.Set(PgEyeColorKeys.PgIrisShape, new Vector4(e.IrisCenter.X, e.IrisCenter.Y, e.IrisSize, e.IrisDepth));
        to.Set(PgEyeColorKeys.PgIrisTint, new Vector4(tint.R, tint.G, tint.B, e.LimbalRing));
        if (look.Texture is { } picture) to.Set(PgEyeColorKeys.PgIrisPicture, picture);
    }
}
