using System.Numerics;
using PG.Core.Baking;
using Xunit;

namespace PG.Core.Tests;

/// <summary>
/// Её профайлер 14.12, «Кто сорит»: 78 МБ из ~95 — перечислитель ламп (foreach по IReadOnlyList в LampShine.Direct).
/// Свет лампы в точке считается миллионы раз в секунду — мусора от него быть не должно вовсе.
/// </summary>
public sealed class LampShineGarbageTests
{
    [Fact]
    public void DirectLightMakesNoGarbage()
    {
        var floor = new[] { new Vector3(-10, 0, -10), new Vector3(10, 0, -10), new Vector3(0, 0, 10) };
        var tree = new RayTree(floor);
        IReadOnlyList<BakeLamp> lamps = new List<BakeLamp>
        {
            new(new Vector3(0, 2, 0), Vector3.Zero, Vector3.One, 10, -1, -1),
            new(new Vector3(1, 3, 0), Vector3.Zero, Vector3.One, 10, -1, -1),
        };
        var at = new Vector3(0, .01f, 0);
        var lit = LampShine.Direct(tree, lamps, at, Vector3.UnitY);           // первый вызов: JIT и прочее разовое
        Assert.True(lit.X > 0);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
            lit += LampShine.Direct(tree, lamps, at, Vector3.UnitY);
        long garbage = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, garbage);                                             // с foreach было бы ~40 байт на вызов: 40 000
    }
}
