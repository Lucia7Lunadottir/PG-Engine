namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Поверхность, выход.</summary>
    [Node(Category = "Output")]
    public sealed class Surface : GraphNode
    {
        [Choice("Lit", "Toon", "Skin", "Cloth", "Hair", "Eye", "Unlit")]
        public string Style = "Lit";

        [Choice("Realistic", "Painted")]
        [ShowIf("Style", "Hair", "Eye")]
        public string Look = "Realistic";

        [Input<ShaderVector3>]
        [Default("#ffffff")]
        public Color Color;

        [Input]
        public ShaderVector3 Normal;

        [Input<float>]
        [Min(0f)]
        [Max(1f)]
        public float Metallic;

        [Input<float>]
        [Min(0f)]
        [Max(1f)]
        public float Roughness = 0.6f;

        [Input<ShaderVector3>]
        [Default("#ffffff")]
        public Color Emission;

        [Min(0f)]
        public float EmissionPower;

        [Input<float>]
        [Min(0f)]
        [Max(1f)]
        public float Alpha = 1f;

        [Input]
        public ShaderVector3 VertexOffset;

        [Choice("Opaque", "Cutout", "Transparent", "Additive")]
        public string Blend = "Opaque";

        [Min(0f)]
        [Max(1f)]
        [ShowIf("Blend", "Cutout")]
        public float Cutoff = 0.5f;

        public bool TwoSided;

        [ShowIf("Style", "Skin", "Cloth")]
        [Default("#ff4d33")]
        public Color ScatterColor;

        [Min(0f)]
        [Max(1f)]
        [ShowIf("Style", "Skin", "Cloth")]
        public float ScatterPower = 0.5f;

        [ShowIf("Style", "Hair")]
        [Default("#ffffff")]
        public Color HairShineColor;

        [Min(0f)]
        [Max(4f)]
        [ShowIf("Style", "Hair")]
        public float HairShine = 0.25f;

        [Min(-1f)]
        [Max(1f)]
        [ShowIf("Style", "Hair")]
        public float HairShift = 0.1f;

        [Min(1f)]
        [Max(512f)]
        [ShowIf("Style", "Hair")]
        public float HairSharpness = 120f;

        [ShowIf("Style", "Hair")]
        [Default("#8ca6ff")]
        public Color HairSecondColor;

        [Min(0f)]
        [Max(4f)]
        [ShowIf("Style", "Hair")]
        public float HairSecondShine = 0.6f;

        [Min(-1f)]
        [Max(1f)]
        [ShowIf("Style", "Hair")]
        public float HairSecondShift = -0.25f;

        [Min(1f)]
        [Max(512f)]
        [ShowIf("Style", "Hair")]
        public float HairSecondSharpness = 40f;

        [Min(0f)]
        [Max(20f)]
        [ShowIf("Style", "Hair")]
        public float HairBacklight = 1f;

        [Choice("V", "U")]
        [ShowIf("Style", "Hair")]
        public string HairStrands = "V";

        [Min(0f)]
        [Max(1f)]
        [ShowIf("Style", "Eye")]
        public float IrisCenterU = 0.5f;

        [Min(0f)]
        [Max(1f)]
        [ShowIf("Style", "Eye")]
        public float IrisCenterV = 0.5f;

        [Min(0.001f)]
        [Max(1f)]
        [ShowIf("Style", "Eye")]
        public float IrisSize = 0.25f;

        [Min(0f)]
        [Max(2f)]
        [ShowIf("Style", "Eye")]
        public float IrisDepth = 0.3f;

        [Min(0f)]
        [Max(1f)]
        [ShowIf("Style", "Eye")]
        public float LimbalRing = 0.5f;

        [Min(0f)]
        [Max(10f)]
        [ShowIf("Style", "Eye")]
        public float EyeShine = 1f;

        [Min(0f)]
        public float Outline;

        [Default("#000000")]
        public Color OutlineColor;

        [Choice("None", "Write", "Inside", "Outside")]
        public string Stencil = "None";

        [Min(0f)]
        [Max(7f)]
        [ShowIf("Stencil", "Write", "Inside", "Outside")]
        public int StencilNumber;

        [Min(0f)]
        [Max(200f)]
        public float Tessellation;
    }
}
