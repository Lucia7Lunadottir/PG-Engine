using System.Numerics;
using Friflo.Engine.ECS;
using Xunit;

namespace PG.Simulation.Tests;

/// <summary>Тряпичная кукла: человечек из семи капсул падает и ложится, суставы не рвутся.</summary>
public sealed class RagdollTests : IDisposable
{
    private readonly EntityStore store = new();
    private readonly PhysicsWorld physics = new();

    public void Dispose() => physics.Dispose();

    /// <summary>Таз, спина, голова, две ноги по две кости — стоит, ноги внизу.</summary>
    private static RagdollPart[] Person(float height) =>
    [
        new(new(0, height + 1, 0), new(0, height + 1.3f, 0), .15f, -1),             // таз
        new(new(0, height + 1.3f, 0), new(0, height + 1.6f, 0), .15f, 0),           // спина
        new(new(0, height + 1.6f, 0), new(0, height + 1.85f, 0), .1f, 1),           // голова
        new(new(-.15f, height + 1, 0), new(-.15f, height + .5f, 0), .07f, 0),       // бёдра и голени
        new(new(-.15f, height + .5f, 0), new(-.15f, height + .05f, 0), .06f, 3),
        new(new(.15f, height + 1, 0), new(.15f, height + .5f, 0), .07f, 0),
        new(new(.15f, height + .5f, 0), new(.15f, height + .05f, 0), .06f, 5),
    ];

    [Fact]
    public void Falls_lies_down_and_keeps_its_joints()
    {
        var floor = store.CreateEntity();
        floor.AddComponent(new Transform { Position = new(0, -.5f, 0), Rotation = Quaternion.Identity, Scale = Vector3.One });
        physics.Add(floor, new BodySetup { Position = new(0, -.5f, 0), Size = new(200, 1, 200) });
        var owner = store.CreateEntity();
        var parts = Person(2);
        physics.MakeRagdoll(owner, parts, 60, new Vector3(1, 0, 0));
        for (int frame = 0; frame < 300; frame++) physics.Step(1f / 60);
        var poses = new (Vector3 Position, Quaternion Rotation)[parts.Length];
        Assert.True(physics.RagdollPoses(owner, poses));
        // голова ниже, чем у стоящего (1,7): кукла лежит, а не стоит и не провалилась
        Assert.InRange(poses[2].Position.Y, 0, .6f);
        Assert.All(poses, pose => Assert.True(pose.Position.Y > -.05f, $"провалилась: {pose.Position}"));
        // каждый сустав держит: начало части рядом с концом родителя
        for (int i = 1; i < parts.Length; i++)
        {
            var part = parts[i];
            var parent = parts[part.Parent];
            Vector3 Point(int index, Vector3 local) => poses[index].Position + Vector3.Transform(local, poses[index].Rotation);
            float half = Vector3.Distance(part.From, part.To) / 2;
            var joint = Point(i, new(0, -half, 0));
            var hold = Point(part.Parent, Vector3.Transform(part.From - (parent.From + parent.To) / 2, Quaternion.Inverse(PhysicsWorld.RagdollTurn(parent))));
            Assert.True(Vector3.Distance(joint, hold) < .05f, $"сустав {i} разошёлся на {Vector3.Distance(joint, hold)}");
        }
        physics.RemoveRagdoll(owner);
        Assert.False(physics.HasRagdoll(owner));
    }
}
