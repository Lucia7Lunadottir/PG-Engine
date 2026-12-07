using System.Numerics;
using PG.Cameras;
using Xunit;

namespace PG.Game.Tests;

public class CameraTests
{
    private readonly Dictionary<string, Place> places = new()
    {
        ["cam"] = new(new(0, 2, 10), Quaternion.Identity),
        ["cam2"] = new(new(50, 2, 10), Quaternion.Identity),
        ["pony"] = new(Vector3.Zero, Quaternion.Identity),
    };

    private CameraDirector Director(params VirtualCamera[] cameras)
    {
        var director = new CameraDirector(id => places.TryGetValue(id, out var p) ? p : null);
        director.Use(cameras);
        return director;
    }

    private static Vector3 Forward(CameraPose pose) => Vector3.Transform(-Vector3.UnitZ, pose.Rotation);

    [Fact]
    public void NoCamerasNoPose() => Assert.Null(Director().Step(.1f));

    [Fact]
    public void FollowsAndLooks()
    {
        places["pony"] = new(new(5, 0, 5), Quaternion.Identity);
        var pose = Director(new VirtualCamera("cam") { Follow = "pony", LookAt = "pony", Offset = new(0, 3, 6) }).Step(.1f)!.Value;
        Assert.Equal(new Vector3(5, 3, 11), pose.Position);
        Assert.True(Vector3.Dot(Forward(pose), Vector3.Normalize(new Vector3(0, -3, -6))) > .9999f);
    }

    [Fact]
    public void TurnsBehindTargetButStaysUpright()
    {
        // пони смотрит вправо (+X) и кувыркается: камера должна быть слева за ней и стоять ровно
        var right = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.PI / 2);
        places["pony"] = new(Vector3.Zero, right * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 1f));
        var pose = Director(new VirtualCamera("cam") { Follow = "pony", LookAt = "pony", Offset = new(0, 3, 6), TurnWithTarget = true }).Step(.1f)!.Value;
        Assert.Equal(-6f, pose.Position.X, 3);
        Assert.Equal(3f, pose.Position.Y, 3);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(100)]
    public void DampingDoesNotDependOnFrameRate(int frames)
    {
        var director = Director(new VirtualCamera("cam") { Follow = "pony", Offset = Vector3.Zero, Damping = .5f });
        director.Step(.01f);
        places["pony"] = new(new(10, 0, 0), Quaternion.Identity);
        CameraPose pose = default;
        for (int i = 0; i < frames; i++) pose = director.Step(1f / frames)!.Value;
        Assert.Equal(10 * (1 - MathF.Exp(-2)), pose.Position.X, 2);
    }

    [Fact]
    public void HigherPriorityTakesOverSmoothly()
    {
        var low = new VirtualCamera("cam") { Priority = 1, FieldOfView = 40 };
        var high = new VirtualCamera("cam2") { Priority = 0, FieldOfView = 80, BlendTime = 1 };
        var director = Director(low, high);
        Assert.Equal(0f, director.Step(.1f)!.Value.Position.X);
        director.Use([low, high with { Priority = 5 }]);
        var half = director.Step(.5f)!.Value;
        Assert.Equal(25f, half.Position.X, 2);
        Assert.Equal(60f, half.FieldOfView, 2);
        Assert.Equal(50f, director.Step(.6f)!.Value.Position.X, 3);
    }

    [Fact]
    public void MissingTargetsAndStraightDownAreSafe()
    {
        var pose = Director(new VirtualCamera("cam") { Follow = "none", LookAt = "none" }).Step(.1f)!.Value;
        Assert.Equal(new Vector3(0, 2, 10), pose.Position);
        foreach (var offset in new[] { new Vector3(0, 5, 0), Vector3.Zero })
        {
            pose = Director(new VirtualCamera("cam") { Follow = "pony", LookAt = "pony", Offset = offset }).Step(.1f)!.Value;
            Assert.True(float.IsFinite(pose.Rotation.X) && MathF.Abs(pose.Rotation.Length() - 1) < .01f);
        }
        Assert.Null(Director(new VirtualCamera("nobody")).Step(.1f));
    }

    [Fact]
    public void ShakeMovesALittle()
    {
        var director = Director(new VirtualCamera("cam") { Shake = 1 });
        director.Step(.1f);
        var distance = (director.Step(.1f)!.Value.Position - places["cam"].Position).Length();
        Assert.InRange(distance, .0001f, .3f);
    }
}
