using System.Numerics;
using System.Text.Json;

namespace PG.Core;

/// <summary>Когда и сколько рождается. Every — залп повторяется с этим промежутком; 0 — один раз.</summary>
public sealed record VfxSpawn(int Capacity, bool Loop, float Duration, int Burst, float Every, bool Local, float Bounds, string Event);

/// <summary>Как рисовать одну систему частиц. Body — тело шейдера.</summary>
public sealed record VfxOutput(string Id, string Body, bool IsMesh, string Texture, string Model, bool Additive, bool Horizontal, float Stretch);

/// <summary>Одна система: свой источник и свои частицы. Body — тело шейдера, который их рождает и двигает. Rate — сколько в секунду, по числам графа и времени.</summary>
public sealed record VfxSystem(string Id, string Body, VfxSpawn Spawn, Func<IReadOnlyList<Vector4>, float, float> Rate, IReadOnlyList<VfxOutput> Outputs);

/// <summary>VFX Graph, переведённый в программы для видеокарты. Values — числа графа, за ними таблицы кривых и градиентов.</summary>
public sealed record VfxGraph(IReadOnlyList<VfxSystem> Systems, IReadOnlyList<GraphValue> Values, IReadOnlyList<Vector4[]> Ramps)
{
    public const int MostValues = 96, MostRamps = 16, RampSteps = 64, MostParticles = 500_000;

    /// <summary>ramp — прочитать кривую или градиент: RampSteps строк.</summary>
    public static VfxGraph Read(JsonElement nodes, Func<JsonElement, bool, Vector4[]> ramp) => new VfxWriter(nodes, ramp).Write();

    /// <summary>Всё, что нужно шейдеру, одной таблицей. own — числа с правками объекта.</summary>
    public Vector4[] Table(IReadOnlyList<Vector4> own)
    {
        var all = new Vector4[MostValues + Math.Max(1, Ramps.Count) * RampSteps];
        for (int i = 0; i < own.Count; i++) all[i] = own[i];
        for (int i = 0; i < Ramps.Count; i++) Ramps[i].CopyTo(all, MostValues + i * RampSteps);
        return all;
    }
}
