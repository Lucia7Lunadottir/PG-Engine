using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент Terrain в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu]
public struct Terrain
{
    [Default(100f)]
    [Min(4f)]
    [Max(4000f)]
    public float Size;

    [Choice("129", "257", "513", "1025")]
    public string Resolution;

    [Asset("pgmat")]
    public string Material;

    [Default("#6f9a4e")]
    public Color Layer1;

    [Asset("png", "jpg", "jpeg", "bmp", "tga")]
    public string Texture1;

    [Default(4f)]
    [Min(0.05f)]
    [Max(1000f)]
    public float Tiling1;

    [Min(0f)]
    [Max(1f)]
    public float Softness1;

    [Default("#8a6a48")]
    public Color Layer2;

    [Asset("png", "jpg", "jpeg", "bmp", "tga")]
    public string Texture2;

    [Default(4f)]
    [Min(0.05f)]
    [Max(1000f)]
    public float Tiling2;

    [Min(0f)]
    [Max(1f)]
    public float Softness2;

    [Default("#8a8a92")]
    public Color Layer3;

    [Asset("png", "jpg", "jpeg", "bmp", "tga")]
    public string Texture3;

    [Default(4f)]
    [Min(0.05f)]
    [Max(1000f)]
    public float Tiling3;

    [Min(0f)]
    [Max(1f)]
    public float Softness3;

    [Default("#eef2f7")]
    public Color Layer4;

    [Asset("png", "jpg", "jpeg", "bmp", "tga")]
    public string Texture4;

    [Default(4f)]
    [Min(0.05f)]
    [Max(1000f)]
    public float Tiling4;

    [Min(0f)]
    [Max(1f)]
    public float Softness4;

    [Default("#c2b380")]
    public Color Layer5;

    [Asset("png", "jpg", "jpeg", "bmp", "tga")]
    public string Texture5;

    [Default(4f)]
    [Min(0.05f)]
    [Max(1000f)]
    public float Tiling5;

    [Min(0f)]
    [Max(1f)]
    public float Softness5;

    [Default("#4a6b3a")]
    public Color Layer6;

    [Asset("png", "jpg", "jpeg", "bmp", "tga")]
    public string Texture6;

    [Default(4f)]
    [Min(0.05f)]
    [Max(1000f)]
    public float Tiling6;

    [Min(0f)]
    [Max(1f)]
    public float Softness6;

    [Default("#6b5c4a")]
    public Color Layer7;

    [Asset("png", "jpg", "jpeg", "bmp", "tga")]
    public string Texture7;

    [Default(4f)]
    [Min(0.05f)]
    [Max(1000f)]
    public float Tiling7;

    [Min(0f)]
    [Max(1f)]
    public float Softness7;

    [Default("#404a59")]
    public Color Layer8;

    [Asset("png", "jpg", "jpeg", "bmp", "tga")]
    public string Texture8;

    [Default(4f)]
    [Min(0.05f)]
    [Max(1000f)]
    public float Tiling8;

    [Min(0f)]
    [Max(1f)]
    public float Softness8;

    [Min(0f)]
    [Max(3600f)]
    public float TracksFade;

    [Header("Paint Rules")]
    public RulesRow[] Rules;

    [Kind("hidden")]
    public string Heights;

    [Kind("hidden")]
    public string Paint;

    [Kind("hidden")]
    public string Paint2;

    [Kind("hidden")]
    [Default(4)]
    public int LayerCount;

    /// <summary>Строка списка Rules.</summary>
    public struct RulesRow
    {
        [Default(3)]
        [Min(1f)]
        [Max(8f)]
        public int Layer;

        [Default(-1000f)]
        [Min(-10000f)]
        [Max(10000f)]
        public float MinHeight;

        [Default(1000f)]
        [Min(-10000f)]
        [Max(10000f)]
        public float MaxHeight;

        [Default(35f)]
        [Min(0f)]
        [Max(90f)]
        public float MinSlope;

        [Default(90f)]
        [Min(0f)]
        [Max(90f)]
        public float MaxSlope;

        [Default(3f)]
        [Min(0f)]
        [Max(100f)]
        public float Blend;

        [Default(0.3f)]
        [Min(0f)]
        [Max(1f)]
        public float Noise;

        [Default(8f)]
        [Min(0.01f)]
        [Max(1000f)]
        public float NoiseScale;

        [Default(1f)]
        [Min(0f)]
        [Max(1f)]
        public float Strength;
    }
}
