using System.Numerics;
using PG.Core.Baking;
using Xunit;
using Xunit.Abstractions;

namespace PG.Core.Tests;

/// <summary>
/// Свет по кластерам (её идея 10.12, как Enlighten): совпадает с честным запеканием сотнями лучей, но без шума —
/// и после перемены лампы готов сразу.
/// </summary>
public sealed class ClusterLightTests(ITestOutputHelper output)
{
    /// <summary>Закрытая комната size, все грани смотрят внутрь.</summary>
    private static Vector3[] Room(Vector3 size)
    {
        var h = size / 2;
        var points = new List<Vector3>();
        Vector3[] corner(int axis, float sign)
        {
            var (u, v) = axis == 0 ? (Vector3.UnitY, Vector3.UnitZ) : axis == 1 ? (Vector3.UnitX, Vector3.UnitZ) : (Vector3.UnitX, Vector3.UnitY);
            var center = axis == 0 ? new Vector3(sign * h.X, 0, 0) : axis == 1 ? new Vector3(0, sign * h.Y, 0) : new Vector3(0, 0, sign * h.Z);
            float su = Vector3.Dot(u, h), sv = Vector3.Dot(v, h);
            return [center - u * su - v * sv, center + u * su - v * sv, center + u * su + v * sv, center - u * su + v * sv];
        }
        for (int axis = 0; axis < 3; axis++)
            foreach (float sign in (float[])[-1, 1])
            {
                var q = corner(axis, sign);
                var normal = Vector3.Cross(q[1] - q[0], q[2] - q[0]);
                if (Vector3.Dot(normal, -(q[0] + q[2]) / 2) < 0) (q[1], q[3]) = (q[3], q[1]);         // внутрь
                points.AddRange([q[0], q[1], q[2], q[0], q[2], q[3]]);
            }
        return [.. points];
    }

    /// <summary>Её комната: 10×4×10, прожектор с пола светит в потолок маленьким кругом — весь свет от него.</summary>
    internal static BakeScene Spot(float power) => new(Room(new(10, 4, 10)), Enumerable.Repeat(new Vector3(.7f), 12).ToArray(),
        [new BakeLamp(new(0, -1.8f, 0), Vector3.UnitY, new Vector3(power), 20, MathF.Cos(.35f), MathF.Cos(.2f))], _ => Vector3.Zero);

    private static readonly Vector3[] Line = [.. Enumerable.Range(0, 9).Select(i => new Vector3(-4 + i, -1, 3))];

    private static (ClusterSolver, ClusterLinks) Clusters(BakeScene scene)
    {
        var s = ClusterScene.Make(scene, new Vector3(-6), new Vector3(6), .75f);
        var solver = new ClusterSolver(s, ClusterLinks.Between(s, 256));
        return (solver, ClusterLinks.ForPoints(s, Line, 512));
    }

    [Fact]
    public void Matches_a_true_bake_and_has_no_blotches()
    {
        var scene = Spot(40);
        var (solver, points) = Clusters(scene);
        solver.Solve(scene.Lamps, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        var truth = new LightBaker(scene).Bake(new ProbeGrid(Line[0], 9, 1, 1, 1), 8192, 4);
        var mine = Enumerable.Range(0, Line.Length).Select(i => solver.Point(points, i).Light(-Vector3.UnitZ).X).ToArray();
        var real = truth.Select(p => p.Light(-Vector3.UnitZ).X).ToArray();
        output.WriteLine("clusters " + string.Join(" ", mine.Select(v => v.ToString("0.000"))));
        output.WriteLine("bake     " + string.Join(" ", real.Select(v => v.ToString("0.000"))));
        Assert.InRange(mine.Average() / real.Average(), .8f, 1.2f);                  // столько же света, как у честного запекания
        for (int i = 1; i + 1 < mine.Length; i++)                                   // вдоль стены свет меняется плавно: пятен нет
            Assert.True(MathF.Abs(mine[i] - (mine[i - 1] + mine[i + 1]) / 2) < .15f * mine.Average(), $"пятно у точки {i}: {mine[i]}");
    }

    [Fact]
    public void A_new_lamp_power_is_there_at_once()
    {
        var scene = Spot(40);
        var (solver, points) = Clusters(scene);
        solver.Solve(scene.Lamps, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        float before = solver.Point(points, 4).Light(-Vector3.UnitZ).X;
        solver.Solve(Spot(10).Lamps, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        Assert.Equal(before / 4, solver.Point(points, 4).Light(-Vector3.UnitZ).X, 3);      // вчетверо слабее — вчетверо темнее, с первого раза
    }

    /// <summary>Куб center±size/2, грани наружу: так сцену собирают из кубов.</summary>
    private static IEnumerable<Vector3> Cube(Vector3 center, Vector3 size)
    {
        var h = size / 2;
        for (int axis = 0; axis < 3; axis++)
            foreach (float sign in (float[])[-1, 1])
            {
                var n = axis == 0 ? Vector3.UnitX : axis == 1 ? Vector3.UnitY : Vector3.UnitZ;
                var (u, v) = axis == 0 ? (Vector3.UnitY, Vector3.UnitZ) : axis == 1 ? (Vector3.UnitZ, Vector3.UnitX) : (Vector3.UnitX, Vector3.UnitY);
                var c = center + n * sign * Vector3.Dot(n, h);
                var (du, dv) = (u * Vector3.Dot(u, h), v * Vector3.Dot(v, h));
                Vector3[] q = [c - du - dv, c + du - dv, c + du + dv, c - du + dv];
                if (Vector3.Dot(Vector3.Cross(q[1] - q[0], q[2] - q[0]), n * sign) < 0) (q[1], q[3]) = (q[3], q[1]);
                foreach (var p in (Vector3[])[q[0], q[1], q[2], q[0], q[2], q[3]]) yield return p;
            }
    }

    /// <summary>
    /// Её комната 10.12 из кубов: пол (верх 1,1 м) на земле (верх 0,67 м), стены в метр, потолок 0,27 м; ламп нет, снаружи яркое небо.
    /// Внутри должно быть темно. Было: пол комнаты и земля за стеной («вверх», одна клетка 1,5 м) — один кластер, и он светил
    /// в комнату небом с улицы. Без потолка внутри светло — тест умеет видеть свет.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_closed_room_of_cubes_lets_no_sky_in(bool roofed)
    {
        var parts = new List<Vector3>();
        parts.AddRange(Cube(new(0, .165f, 0), new(14.3f, 1, 14.3f)));         // земля
        parts.AddRange(Cube(new(0, .6f, 0), new(10.8f, 1, 10.8f)));           // пол комнаты
        parts.AddRange(Cube(new(0, 3.06f, -4.17f), new(7.65f, 4.27f, 1)));
        parts.AddRange(Cube(new(0, 3.06f, 4.17f), new(7.65f, 4.27f, 1)));
        parts.AddRange(Cube(new(-3.74f, 3.06f, 0), new(1, 4.27f, 10.2f)));
        parts.AddRange(Cube(new(3.74f, 3.06f, 0), new(1, 4.27f, 10.2f)));
        if (roofed) parts.AddRange(Cube(new(0, 4.93f, 0), new(10.06f, .27f, 10.06f)));
        var points = parts.ToArray();
        var scene = new BakeScene(points, Enumerable.Repeat(new Vector3(.7f), points.Length / 3).ToArray(), [], _ => Vector3.One);
        var s = ClusterScene.Make(scene, new Vector3(-12, -3, -12), new Vector3(12, 9, 12), 1.5f);
        var solver = new ClusterSolver(s, ClusterLinks.Between(s, 128));
        Vector3[] inside = [new(0, 2, 0), new(-2.5f, 1.4f, -2.5f), new(2.5f, 4.4f, 2.5f), new(0, 1.3f, 3.2f)];
        var links = ClusterLinks.ForPoints(s, inside, 256);
        solver.Solve([], new Vector3(3), new Vector3(2), new Vector3(1));
        float light = Enumerable.Range(0, inside.Length).Max(i => solver.Point(links, i).Light(Vector3.UnitY).X + solver.Point(links, i).Light(-Vector3.UnitY).X);
        output.WriteLine($"roofed {roofed}: brightest {light:0.0000}");
        if (roofed) Assert.True(light < .01f, $"в закрытую комнату протекает {light}");
        else Assert.True(light > .3f, $"без потолка внутри темно: {light}");
    }

    /// <summary>
    /// Её профайлер 16.12 («трава и Terrain лагают»): камера едет, таблица кластеров строится заново, и каждый раз заново
    /// строилось дерево лучей по всем треугольникам сцены. Геометрия та же — дерево одно.
    /// </summary>
    [Fact]
    public void The_ray_tree_is_built_once_for_a_scene()
    {
        var scene = Spot(1);
        var first = ClusterScene.Make(scene, new Vector3(-6), new Vector3(6), .75f);
        var second = ClusterScene.Make(scene, new Vector3(-3), new Vector3(6), .75f, threads: 2);
        Assert.Same(first.Tree, second.Tree);
        Assert.Same(first.Tree, (scene with { Lamps = [] }).Tree);              // лампы дереву безразличны
        var moved = scene with { Points = [.. scene.Points.Select(p => p + Vector3.UnitX)] };
        Assert.NotSame(first.Tree, moved.Tree);                                  // другие точки — другое дерево
        Assert.Same(first.Tree, scene.Tree);                                     // и прежняя сцена своё не потеряла
    }

    /// <summary>Пересборка на части ядер (камера улетела, кадр важнее) даёт ту же таблицу, что на всех.</summary>
    [Fact]
    public void Fewer_threads_give_the_same_table()
    {
        var scene = Spot(1);
        var all = ClusterScene.Make(scene, new Vector3(-6), new Vector3(6), .75f);
        var few = ClusterScene.Make(scene, new Vector3(-6), new Vector3(6), .75f, threads: 2);
        Assert.Equal(all.Points, few.Points);
        Assert.Equal(all.Parent, few.Parent);
        var (wide, narrow) = (ClusterLinks.Between(all, 128), ClusterLinks.Between(few, 128, threads: 2));
        Assert.Equal(wide.Target, narrow.Target);
        Assert.Equal(wide.Weight, narrow.Weight);
    }

    /// <summary>
    /// Те же лампы и небо — свет не считается заново (в полёте пересчёт зовут на каждую порцию новых точек), но перемену
    /// ламп, неба или шумоподавителя он не пропускает.
    /// </summary>
    [Fact]
    public void Solving_again_follows_every_change()
    {
        var scene = Spot(1);
        var (solver, _) = Clusters(scene);
        solver.Solve(scene.Lamps, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        Vector3[] first = [.. solver.Light];
        solver.Solve(scene.Lamps, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        Assert.Equal(first, solver.Light);
        solver.Solve(scene.Lamps, Vector3.One, Vector3.Zero, Vector3.Zero);
        Assert.NotEqual(first, solver.Light);                                    // небо
        solver.Solve(scene.Lamps, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        Assert.Equal(first, solver.Light);
        solver.Solve(Spot(10).Lamps, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        Assert.NotEqual(first, solver.Light);                                    // лампы
        solver.Solve(scene.Lamps, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        solver.Denoise = 0;
        solver.Solve(scene.Lamps, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        Assert.NotEqual(first, solver.Light);                                    // шумоподавитель
    }
}
