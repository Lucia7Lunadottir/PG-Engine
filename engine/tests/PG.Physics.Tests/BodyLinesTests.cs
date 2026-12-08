using System.Numerics;
using Xunit;

namespace PG.Simulation.Tests;

/// <summary>Контур гизмо совпадает с телом, которое на самом деле построила физика: проверяем лучами снаружи.</summary>
[Collection("World")]         // World.Current один на всех: вместе эти тесты мешали бы друг другу
public sealed class BodyLinesTests
{
    private static readonly SolidShape Wedge = new([new(0, 0, 0), new(2, 0, 0), new(0, 1, 0), new(0, 0, 3)], [0, 2, 1, 0, 1, 3, 0, 3, 2, 1, 2, 3]);

    public static TheoryData<Shape, float, float, float> Shapes => new()
    {
        { Shape.Box, 2, 1, 3 }, { Shape.Sphere, 2, 1, 1 }, { Shape.Capsule, 1, 4, 1 }, { Shape.Capsule, 2, 1, 1 }, { Shape.Cylinder, 2, 3, 2 }, { Shape.Box, -2, 1, 1 },
    };

    private static (Vector3 Low, Vector3 High) Bounds(List<Vector3> lines) => (lines.Aggregate(Vector3.Min), lines.Aggregate(Vector3.Max));

    private static float? Hit(BodySetup setup, Vector3 from, Vector3 way)
    {
        var world = new World(new GameCode());
        var physics = new PhysicsWorld();
        world.Physics = physics;
        var entity = world.Store.CreateEntity();
        entity.AddComponent(new Transform { Position = setup.Position, Rotation = setup.Rotation, Scale = Vector3.One });
        physics.Add(entity, setup);
        world.Step(1f / 60);
        World.Current = world;
        return Physics.Raycast(from, way, out var hit, 100) ? hit.Distance : null;
    }

    private static void SameAsPhysics(BodySetup setup)
    {
        var lines = BodyLines.Of(setup);
        Assert.True(lines.Count > 0 && lines.Count % 2 == 0);
        var (low, high) = Bounds(lines);
        var middle = (low + high) / 2;
        for (int axis = 0; axis < 3; axis++)
        {
            var way = axis == 0 ? Vector3.UnitX : axis == 1 ? Vector3.UnitY : Vector3.UnitZ;
            float? far = Hit(setup, middle - way * 50, way);
            Assert.NotNull(far);
            float edge = Vector3.Dot(middle, way) - 50 + far.Value;
            Assert.Equal(Vector3.Dot(low, way), edge, .05f);
        }
    }

    [Theory, MemberData(nameof(Shapes))]
    public void Contour_is_the_body(Shape shape, float x, float y, float z) =>
        SameAsPhysics(new BodySetup { Shape = shape, Size = new(x, y, z), Center = new(.5f, 1, -.25f) });

    [Fact]
    public void Model_has_every_edge_once() => Assert.Equal(6 * 2, BodyLines.Of(new BodySetup { Shape = Shape.Mesh, Solid = Wedge, SolidScale = new(2, 1, 1) }).Count);

    [Theory, InlineData(Motion.Dynamic, false), InlineData(Motion.Static, true)]
    public void Moving_model_and_trigger_are_hulls(Motion motion, bool sensor)
    {
        var points = Wedge.Points.Append(new Vector3(.2f, .2f, .2f)).ToArray();         // точка внутри: у оболочки её нет
        var lines = BodyLines.Of(new BodySetup { Shape = Shape.Mesh, Motion = motion, Sensor = sensor, Solid = new(points, [.. Wedge.Indices, 0, 1, 4]), SolidScale = new(2, 1, 1) });
        Assert.Equal(6 * 2, lines.Count);
        Assert.Equal((Vector3.Zero, new Vector3(4, 1, 3)), Bounds(lines));
    }

    [Fact]
    public void Broken_model_is_a_box_and_land_has_no_contour()
    {
        Assert.Equal(24, BodyLines.Of(new BodySetup { Shape = Shape.Mesh, Solid = new([], []) }).Count);
        Assert.Equal(24, BodyLines.Of(new BodySetup { Shape = Shape.Mesh }).Count);
        Assert.Empty(BodyLines.Of(new BodySetup { Shape = Shape.Land }));
    }
}
