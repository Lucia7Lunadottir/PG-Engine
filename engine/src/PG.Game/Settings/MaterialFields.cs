using System.Numerics;

namespace PG.Settings;

/// <summary>
/// Поля материала (файл .pgmat) в «Свойствах».
/// </summary>
[SettingsPage("material")]
public struct MaterialFields
{
    [Asset("pgshader")]
    public string Shader;

    [Choice("Lit", "Toon", "Skin", "Cloth", "Hair", "Eye", "Fur", "Unlit")]
    [ShowIf("Shader", "")]
    public string Style;

    [Choice("Realistic", "Painted")]
    [ShowIf("Shader", "")]
    [ShowIf("Style", "Hair", "Eye")]
    public string Look;

    [ShowIf("Shader", "")]
    public Color Color;

    [Asset("png", "jpg", "jpeg", "bmp", "tga", "mp4", "webm", "mkv", "mov", "ogv")]
    [ShowIf("Shader", "")]
    public string Texture;

    [Default(1f)]
    [Min(0.01f)]
    [Max(1000f)]
    [ShowIf("Shader", "")]
    public float Tiling;

    [Asset("png", "jpg", "jpeg", "bmp", "tga")]
    [ShowIf("Shader", "")]
    public string NormalMap;

    [Default(1f)]
    [Min(0f)]
    [Max(1f)]
    [ShowIf("Shader", "")]
    public float NormalStrength;

    [Min(0f)]
    [Max(1f)]
    [ShowIf("Shader", "")]
    public float Metallic;

    [Default(0.6f)]
    [Min(0f)]
    [Max(1f)]
    [ShowIf("Shader", "")]
    public float Roughness;

    [ShowIf("Shader", "")]
    public Color Emission;

    [Min(0f)]
    [ShowIf("Shader", "")]
    public float EmissionPower;

    [Asset("png", "jpg", "jpeg", "bmp", "tga")]
    [ShowIf("Shader", "")]
    [Tooltip("картинка свечения: светится светлое на ней, цвета Emission и с силой EmissionPower")]
    public string EmissionMap;

    [Choice("Opaque", "Cutout", "Transparent", "Additive")]
    [ShowIf("Shader", "")]
    public string Blend;

    [Default(1f)]
    [Min(0f)]
    [Max(1f)]
    [ShowIf("Shader", "")]
    public float Opacity;

    [Default(0.5f)]
    [Min(0f)]
    [Max(1f)]
    [ShowIf("Shader", "")]
    [ShowIf("Blend", "Cutout")]
    public float Cutoff;

    [ShowIf("Shader", "")]
    public bool TwoSided;

    [Default("#ff4d33")]
    [ShowIf("Shader", "")]
    [ShowIf("Style", "Skin", "Cloth")]
    public Color ScatterColor;

    [Default(0.5f)]
    [Min(0f)]
    [Max(1f)]
    [ShowIf("Shader", "")]
    [ShowIf("Style", "Skin", "Cloth")]
    public float ScatterPower;

    [ShowIf("Shader", "")]
    [ShowIf("Style", "Hair")]
    public Color HairShineColor;

    [Default(0.25f)]
    [Min(0f)]
    [Max(4f)]
    [ShowIf("Shader", "")]
    [ShowIf("Style", "Hair")]
    public float HairShine;

    [Default(0.1f)]
    [Min(-1f)]
    [Max(1f)]
    [ShowIf("Shader", "")]
    [ShowIf("Style", "Hair")]
    public float HairShift;

    [Default(120f)]
    [Min(1f)]
    [Max(512f)]
    [ShowIf("Shader", "")]
    [ShowIf("Style", "Hair")]
    public float HairSharpness;

    [Default("#8ca6ff")]
    [ShowIf("Shader", "")]
    [ShowIf("Style", "Hair")]
    public Color HairSecondColor;

    [Default(0.6f)]
    [Min(0f)]
    [Max(4f)]
    [ShowIf("Shader", "")]
    [ShowIf("Style", "Hair")]
    public float HairSecondShine;

    [Default(-0.25f)]
    [Min(-1f)]
    [Max(1f)]
    [ShowIf("Shader", "")]
    [ShowIf("Style", "Hair")]
    public float HairSecondShift;

    [Default(40f)]
    [Min(1f)]
    [Max(512f)]
    [ShowIf("Shader", "")]
    [ShowIf("Style", "Hair")]
    public float HairSecondSharpness;

    [Default(1f)]
    [Min(0f)]
    [Max(20f)]
    [ShowIf("Shader", "")]
    [ShowIf("Style", "Hair")]
    public float HairBacklight;

    [Choice("V", "U")]
    [ShowIf("Shader", "")]
    [ShowIf("Style", "Hair")]
    public string HairStrands;

    [Default(0.5f)]
    [Min(0f)]
    [Max(1f)]
    [ShowIf("Shader", "")]
    [ShowIf("Style", "Eye")]
    public float IrisCenterU;

    [Default(0.5f)]
    [Min(0f)]
    [Max(1f)]
    [ShowIf("Shader", "")]
    [ShowIf("Style", "Eye")]
    public float IrisCenterV;

    [Default(0.25f)]
    [Min(0.001f)]
    [Max(1f)]
    [ShowIf("Shader", "")]
    [ShowIf("Style", "Eye")]
    public float IrisSize;

    [Default(0.3f)]
    [Min(0f)]
    [Max(2f)]
    [ShowIf("Shader", "")]
    [ShowIf("Style", "Eye")]
    public float IrisDepth;

    [Default(0.5f)]
    [Min(0f)]
    [Max(1f)]
    [ShowIf("Shader", "")]
    [ShowIf("Style", "Eye")]
    public float LimbalRing;

    [Default(1f)]
    [Min(0f)]
    [Max(10f)]
    [ShowIf("Shader", "")]
    [ShowIf("Style", "Eye")]
    public float EyeShine;

    [Kind("header")]
    [ShowIf("Shader", "")]
    [ShowIf("Style", "Fur")]
    public string Fur;

    [Asset("png", "jpg", "jpeg", "tga", "bmp")]
    [ShowIf("Shader", "")]
    [ShowIf("Style", "Fur")]
    [Tooltip("маска меха: белое — полная длина, серое — короче, чёрное — без меха (копыта, нос). Пусто — мех везде")]
    public string FurMask;

    [Default(0.08f)]
    [Min(0f)]
    [Max(2f)]
    [ShowIf("Shader", "")]
    [ShowIf("Style", "Fur")]
    [Tooltip("длина меха, метры. Модель рисуется ещё FurShells раз чуть раздутой: волоски")]
    public float FurLength;

    [Default(400f)]
    [Min(1f)]
    [Max(5000f)]
    [ShowIf("Shader", "")]
    [ShowIf("Style", "Fur")]
    [Tooltip("волосков на развёртку: больше — тоньше и гуще")]
    public float FurDensity;

    [Default(16)]
    [Min(1f)]
    [Max(64f)]
    [ShowIf("Shader", "")]
    [ShowIf("Style", "Fur")]
    [Tooltip("сколько оболочек: больше — плавнее волоски, но дороже")]
    public int FurShells;

    [Default(0.8f)]
    [Min(0.05f)]
    [Max(1f)]
    [ShowIf("Shader", "")]
    [ShowIf("Style", "Fur")]
    public float FurThickness;

    [Default(0.5f)]
    [Min(0f)]
    [Max(1f)]
    [ShowIf("Shader", "")]
    [ShowIf("Style", "Fur")]
    [Tooltip("насколько мех темнее у корня")]
    public float FurShade;

    [Default(0.3f)]
    [Min(-1f)]
    [Max(2f)]
    [ShowIf("Shader", "")]
    [ShowIf("Style", "Fur")]
    [Tooltip("насколько кончики провисают вниз")]
    public float FurGravity;

    [Min(0f)]
    [ShowIf("Shader", "")]
    public float Outline;

    [Default("#000000")]
    [ShowIf("Shader", "")]
    public Color OutlineColor;

    [Choice("None", "Write", "Inside", "Outside")]
    [ShowIf("Shader", "")]
    public string Stencil;

    [Min(0f)]
    [Max(7f)]
    [ShowIf("Shader", "")]
    [ShowIf("Stencil", "Write", "Inside", "Outside")]
    public int StencilNumber;
}
