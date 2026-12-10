using System.Numerics;
using PG.Core;
using Xunit;

namespace PG.Core.Tests;

/// <summary>Её 11.12: свечение шейдера кодом должен видеть живой свет — оценка Emission на процессоре (CodeGlow).</summary>
public class CodeGlowTests
{
    private static Vector3 Glow(string surface, params Vector3[] values) =>
        CodeGlow.For(surface, [("Tint", true, 0), ("Power", false, 1)])(values.Length > 0 ? values : [new(1, .5f, 0), new(2)]);

    [Fact]
    public void ConstantsPropertiesAndLocals()
    {
        Assert.Equal(new Vector3(1, 0, 0), Glow("Emission = float3(1, 0, 0);"));
        Assert.Equal(new Vector3(2, 1, 0), Glow("Emission = Tint * Power;"));
        Assert.Equal(new Vector3(.5f, .25f, 0), Glow("float3 lava = Tint * 0.5;\nColor = lava;\nEmission = lava;"));
        Assert.Equal(new Vector3(1, .5f, 0), Glow("Emission = saturate(Tint * 3) * float3(1, .5, 0);"));
        Assert.Equal(new Vector3(.5f, .5f, .5f), Glow("Emission = lerp(float3(0,0,0), float3(1,1,1), 0.5);"));
    }

    [Fact]
    public void UnknownThingsCountAsAverageAndNothingIsNegative()
    {
        Assert.Equal(new Vector3(.5f, .25f, 0), Glow("Emission = Tint * Noise(UV * 4);"));          // шум — в среднем 0,5
        Assert.Equal(new Vector3(.5f), Glow("Emission = Main.Sample(UV).rgb;"));                     // текстура — в среднем
        Assert.Equal(Vector3.Zero, Glow("Emission = -Tint;"));
        Assert.Equal(Vector3.Zero, Glow("Color = Tint;"));                                           // не светится
        Assert.Equal(new Vector3(1, .5f, 0), Glow("// свет\nif (Power > 1) Emission = Tint; else Emission = float3(0,0,0);"));     // условие: берём последнее присваивание
    }
}
