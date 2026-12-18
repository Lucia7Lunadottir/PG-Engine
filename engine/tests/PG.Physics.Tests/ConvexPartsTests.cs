using System.Numerics;
using Friflo.Engine.ECS;
using Xunit;

namespace PG.Simulation.Tests;

/// <summary>Подвижное тело по модели — из выпуклых частей: впадины у него остаются.</summary>
public sealed class ConvexPartsTests : IDisposable
{
    private readonly EntityStore store = new();
    private readonly PhysicsWorld physics = new();

    public void Dispose() => physics.Dispose();

    /// <summary>Закрытая модель из кубиков по метру: грань только там, где рядом нет соседа. Треугольники по часовой снаружи.</summary>
    private static SolidShape Blocks(params (int X, int Y, int Z)[] blocks)
    {
        var filled = blocks.ToHashSet();
        var points = new List<Vector3>();
        var indices = new List<int>();
        foreach (var block in blocks)
            foreach (var side in (Vector3[])[Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ])
            {
                if (filled.Contains((block.X + (int)side.X, block.Y + (int)side.Y, block.Z + (int)side.Z))) continue;
                var center = new Vector3(block.X, block.Y, block.Z) + side / 2;
                var across = MathF.Abs(side.Y) > .5f ? Vector3.UnitX : Vector3.UnitY;
                var along = Vector3.Cross(side, across);
                int first = points.Count;
                points.AddRange([center + (-across - along) / 2, center + (across - along) / 2, center + (across + along) / 2, center + (-across + along) / 2]);
                indices.AddRange([first, first + 2, first + 1, first, first + 3, first + 2]);
            }
        return new SolidShape([.. points], [.. indices]);
    }

    /// <summary>Чашка: дно 3×3 и стенки высотой 2, внутри пусто.</summary>
    private static SolidShape Cup()
    {
        var blocks = new List<(int, int, int)>();
        for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++)
                for (int y = 0; y < 3; y++)
                    if (y == 0 || Math.Abs(x) == 2 || Math.Abs(z) == 2) blocks.Add((x, y, z));
        return Blocks([.. blocks]);
    }

    [Fact]
    public void Cube_is_one_part()
    {
        Assert.Single(ConvexParts.Of(Blocks((0, 0, 0))));
        Assert.Single(ConvexParts.Of(Blocks((0, 0, 0), (1, 0, 0), (0, 1, 0), (1, 1, 0))));
    }

    [Fact]
    public void Separate_pieces_are_separate_parts() => Assert.Equal(2, ConvexParts.Of(Blocks((0, 0, 0), (3, 0, 0))).Length);

    [Fact]
    public void Concave_model_is_split()
    {
        int parts = ConvexParts.Of(Cup()).Length;
        Assert.InRange(parts, 2, ConvexParts.MostParts);
    }

    [Fact]
    public void Ball_falls_inside_a_moving_cup()
    {
        var floor = store.CreateEntity();
        floor.AddComponent(new Transform { Position = new(0, -.5f, 0), Rotation = Quaternion.Identity, Scale = Vector3.One });
        physics.Add(floor, new BodySetup { Position = new(0, -.5f, 0), Size = new(200, 1, 200) });
        var cup = store.CreateEntity();
        cup.AddComponent(new Transform { Position = new(0, .5f, 0), Rotation = Quaternion.Identity, Scale = Vector3.One });
        physics.Add(cup, new BodySetup { Motion = Motion.Dynamic, Shape = Shape.Mesh, Solid = Cup(), Position = new(0, .5f, 0), Mass = 50 });
        var ball = store.CreateEntity();
        ball.AddComponent(new Transform { Position = new(0, 6, 0), Rotation = Quaternion.Identity, Scale = Vector3.One });
        physics.Add(ball, new BodySetup { Motion = Motion.Dynamic, Shape = Shape.Sphere, Size = new(.8f, .8f, .8f), Position = new(0, 6, 0) });
        for (int frame = 0; frame < 240; frame++) physics.Step(1f / 60f);
        // дно чашки — от 0 до 1, крышка её единой оболочки была бы на 3: шарик лежит на дне
        Assert.InRange(ball.GetComponent<Transform>().Position.Y, 1.2f, 1.8f);
    }
}
