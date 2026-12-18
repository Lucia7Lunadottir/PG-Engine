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
        var pose = Director(new VirtualCamera("cam") { Follow = "pony", LookAt = "pony", Offset = new(0, 3, 6), Binding = Binding.LockToTargetNoRoll }).Step(.1f)!.Value;
        Assert.Equal(-6f, pose.Position.X, 3);
        Assert.Equal(3f, pose.Position.Y, 3);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(100)]
    public void DampingDoesNotDependOnFrameRate(int frames)
    {
        var director = Director(new VirtualCamera("cam") { Follow = "pony", Offset = Vector3.Zero, Damping = new(.5f) });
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
        var director = Director(new VirtualCamera("cam") { Noise = NoiseKind.Shake });
        director.Step(.1f);
        var distance = (director.Step(.1f)!.Value.Position - places["cam"].Position).Length();
        Assert.InRange(distance, .0001f, .3f);
    }

    // --- как у Cinemachine ---------------------------------------------------------------------------
    private CameraWorld World() => new(id => places.TryGetValue(id, out var p) ? p : null);

    private static CameraPose Run(CameraDirector director, float seconds, Action<float>? each = null)
    {
        CameraPose pose = default;
        for (float t = 0; t < seconds; t += 1f / 60)
        {
            each?.Invoke(t);
            pose = director.Step(1f / 60)!.Value;
        }
        return pose;
    }

    /// <summary>Где цель на экране: 0 — середина, ±0.5 — край.</summary>
    private static Vector2 OnScreen(CameraPose pose, Vector3 target, float aspect = 16f / 9f)
    {
        var v = Vector3.Transform(target - pose.Position, Quaternion.Inverse(pose.Rotation));
        float tan = MathF.Tan(pose.FieldOfView * MathF.PI / 360);
        return new Vector2(v.X / -v.Z / tan / aspect, v.Y / -v.Z / tan) / 2;
    }

    private static CameraDirector With(CameraWorld world, params VirtualCamera[] cameras)
    {
        var director = new CameraDirector(world);
        director.Use(cameras);
        return director;
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(.25f, 0)]
    [InlineData(-.3f, .2f)]
    public void ComposerKeepsTargetAtScreenPoint(float x, float y)
    {
        var pose = Run(With(World(), new VirtualCamera("cam") { Position = PositionControl.None, LookAt = "pony", Screen = new(x, y) }), 1);
        var at = OnScreen(pose, Vector3.Zero);
        Assert.Equal(x, at.X, .06f);
        Assert.Equal(y, at.Y, .06f);
    }

    [Fact]
    public void DeadZoneHoldsStillAndSoftZoneNeverLosesTarget()
    {
        var director = With(World(), new VirtualCamera("cam") { Position = PositionControl.None, LookAt = "pony", DeadZone = new(.3f, .3f), SoftZone = new(.6f, .6f), AimDamping = 50 });
        var still = Run(director, .5f);
        places["pony"] = new(new(1, 0, 0), Quaternion.Identity);
        Assert.True(Quaternion.Dot(still.Rotation, Run(director, 1).Rotation) > .99999f);        // внутри мёртвой зоны
        places["pony"] = new(new(30, 0, 0), Quaternion.Identity);
        Assert.InRange(MathF.Abs(OnScreen(Run(director, .1f), new(30, 0, 0)).X), 0, .36f);       // убежать за мягкую нельзя
    }

    [Theory]
    [InlineData(OrbitStyle.Sphere)]
    [InlineData(OrbitStyle.ThreeRing)]
    public void OrbitIsTurnedByMouseAndLooksAtTarget(OrbitStyle style)
    {
        var world = World();
        var director = With(world, new VirtualCamera("cam") { Position = PositionControl.OrbitalFollow, Follow = "pony", Orbit = style });
        var first = Run(director, .2f);
        world.Look = new(90, 0);
        director.Step(1f / 60);
        world.Look = default;
        var after = Run(director, .2f);
        Assert.Equal(first.Position.Z, -after.Position.X, .05f);        // взгляд вправо — камера слева
        Assert.True(Vector3.Dot(Forward(after), Vector3.Normalize(-after.Position)) > .99f);
        world.Look = new(0, -500);
        director.Step(1f / 60);
        Assert.True(director.Step(1f / 60)!.Value.Position.Y > first.Position.Y);       // взгляд вниз — камера выше
    }

    [Fact]
    public void OrbitReturnsBehindTarget()
    {
        var world = World();
        var director = With(world, new VirtualCamera("cam") { Position = PositionControl.OrbitalFollow, Follow = "pony", RecenterWait = .5f, RecenterTime = .5f });
        world.Look = new(120, 0);
        director.Step(1f / 60);
        world.Look = default;
        var late = Run(director, 4);
        Assert.Equal(0, late.Position.X, .1f);
        Assert.True(late.Position.Z > 4);
    }

    [Fact]
    public void ThirdPersonIsOverTheShoulder()
    {
        var right = Run(With(World(), new VirtualCamera("cam") { Position = PositionControl.ThirdPersonFollow, Rotation = RotationControl.None, Follow = "pony", CameraSide = 1 }), .2f);
        var left = Run(With(World(), new VirtualCamera("cam") { Position = PositionControl.ThirdPersonFollow, Rotation = RotationControl.None, Follow = "pony", CameraSide = 0 }), .2f);
        Assert.True(right.Position.X > .3f && left.Position.X < -.3f && right.Position.Z > 4);
    }

    [Fact]
    public void PositionComposerMovesWithoutTurning()
    {
        var director = With(World(), new VirtualCamera("cam") { Position = PositionControl.PositionComposer, Rotation = RotationControl.None, Follow = "pony", Distance = 8 });
        Run(director, .1f);
        places["pony"] = new(new(7, 2, 1), Quaternion.Identity);
        var pose = Run(director, 1);
        Assert.True(Vector3.Distance(pose.Position, new(7, 2, 9)) < .05f, $"{pose.Position}");
        Assert.Equal(Quaternion.Identity, pose.Rotation);
    }

    [Fact]
    public void ObstaclePullsCameraForward()
    {
        var world = new CameraWorld(id => places.TryGetValue(id, out var p) ? p : null) { Sweep = (_, self, _, _) => self == "pony" ? .5f : 1f };
        var pose = Run(With(world, new VirtualCamera("cam") { Follow = "pony", LookAt = "pony", Offset = new(0, 0, 8), AvoidObstacles = true }), .2f);
        Assert.Equal(4, pose.Position.Z, 2);
    }

    [Fact]
    public void DollyRidesNearTargetAndConfinerHolds()
    {
        places["a"] = new(new(-10, 5, 5), Quaternion.Identity);
        places["b"] = new(new(0, 5, 5), Quaternion.Identity);
        places["c"] = new(new(10, 5, 5), Quaternion.Identity);
        places["rail"] = new(default, Quaternion.Identity);
        places["pony"] = new(new(6, 0, 0), Quaternion.Identity);
        var world = new CameraWorld(id => places.TryGetValue(id, out var p) ? p : null) { Children = id => id == "rail" ? ["a", "b", "c"] : [], Size = _ => new(4, 100, 100) };
        var rail = new VirtualCamera("cam") { Position = PositionControl.SplineDolly, Spline = "rail", Follow = "pony" };
        Assert.Equal(6, Run(With(world, rail), .2f).Position.X, .5f);
        Assert.Equal(2, Run(With(world, rail with { ConfineTo = "rail" }), .2f).Position.X, .01f);
    }

    [Fact]
    public void GroupIsSeenInTheMiddle()
    {
        places["a"] = new(new(-4, 0, 0), Quaternion.Identity);
        places["b"] = new(new(8, 0, 0), Quaternion.Identity);
        places["g"] = new(new(99, 0, 0), Quaternion.Identity);
        var world = new CameraWorld(id => places.TryGetValue(id, out var p) ? p : null) { Children = _ => ["a", "b"], Groups = new HashSet<string> { "g" } };
        Assert.Equal(2, Run(With(world, new VirtualCamera("cam") { Follow = "g", Offset = new(0, 0, 5) }), .2f).Position.X, 2);
    }

    [Fact]
    public void BlendFollowsBothLivingCameras()
    {
        var a = new VirtualCamera("cam") { Priority = 5, Position = PositionControl.None, Blend = BlendStyle.Linear };
        var b = new VirtualCamera("cam2") { Priority = 0, Position = PositionControl.None, Blend = BlendStyle.Linear, BlendTime = 1 };
        var director = Director(a, b);
        director.Step(.1f);
        director.Use([a with { Priority = -1 }, b]);
        places["cam"] = new(new(-100, 2, 10), Quaternion.Identity);     // прежняя камера уехала уже во время перехода
        Assert.Equal(-25, director.Step(.5f)!.Value.Position.X, 1);
    }

    [Fact]
    public void CutIsInstantAndEveryModeSurvivesNonsense()
    {
        foreach (var position in Enum.GetValues<PositionControl>())
            foreach (var rotation in Enum.GetValues<RotationControl>())
                foreach (var target in new[] { "", "pony", "none", "cam" })
                {
                    var pose = Run(With(World(), new VirtualCamera("cam") { Position = position, Rotation = rotation, Follow = target, LookAt = target, Noise = NoiseKind.Shake, FollowZoom = true, Lookahead = 1 }), .1f);
                    Assert.True(float.IsFinite(pose.Position.LengthSquared()) && MathF.Abs(pose.Rotation.Length() - 1) < .01f && float.IsFinite(pose.FieldOfView), $"{position} {rotation} {target}");
                }
    }

    // --- управляющие ------------------------------------------------------------------------------------
    private static VirtualCamera Child(string id, int priority = 0, float hold = 1) => new(id) { Manager = "m", Position = PositionControl.None, Rotation = RotationControl.None, LookAt = "pony", Priority = priority, Hold = hold, Blend = BlendStyle.Cut };

    private CameraDirector Managed(CameraWorld world, CameraManager manager, params VirtualCamera[] cameras)
    {
        var director = new CameraDirector(world);
        director.Use(cameras, [manager]);
        return director;
    }

    private static CameraManager Manager(ManagerMode mode, bool loop = true, float min = 0) => new("m", mode, 10, "pony", loop, min);

    [Fact]
    public void ClearShotTakesCameraThatSeesTarget()
    {
        bool blocked = true;
        var world = new CameraWorld(id => places.TryGetValue(id, out var p) ? p : null) { Sweep = (_, _, way, _) => blocked && way.X < 1 ? .4f : 1f };
        var director = Managed(world, Manager(ManagerMode.ClearShot, min: .5f), Child("cam", 5), Child("cam2", 1));
        Assert.Equal(50, Run(director, .2f).Position.X, 1);      // главной мешает стена
        blocked = false;
        Assert.Equal(50, Run(director, .1f).Position.X, 1);      // не мельтешит
        Assert.Equal(0, Run(director, .6f).Position.X, 1);       // стену убрали
    }

    [Fact]
    public void StateDrivenFollowsAnimator()
    {
        var state = "Idle";
        var world = new CameraWorld(id => places.TryGetValue(id, out var p) ? p : null) { StateOf = _ => state, NameOf = id => id == "cam2" ? "Run" : "Обычная" };
        var director = Managed(world, Manager(ManagerMode.StateDriven), Child("cam"), Child("cam2"));
        Assert.Equal(0, Run(director, .1f).Position.X, 1);
        state = "Run";
        Assert.Equal(50, Run(director, .1f).Position.X, 1);
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 50)]
    public void SequencePlaysInTurn(bool loop, float end)
    {
        var director = Managed(World(), Manager(ManagerMode.Sequencer, loop), Child("cam", hold: .5f), Child("cam2", hold: .5f));
        Assert.Equal(0, Run(director, .3f).Position.X, 1);
        Assert.Equal(50, Run(director, .5f).Position.X, 1);
        Assert.Equal(end, Run(director, .4f).Position.X, 1);
    }

    [Fact]
    public void ManagerCompetesByItsOwnPriority()
    {
        var other = new VirtualCamera("pony") { Priority = 11, Position = PositionControl.None, Rotation = RotationControl.None };
        var director = Managed(World(), Manager(ManagerMode.ClearShot), Child("cam", 999), other);
        director.Step(.1f);
        Assert.Equal("pony", director.Main!.Id);                 // важность ребёнка снаружи не видна
        director.Use([Child("cam", 999), other with { Priority = 9 }], [Manager(ManagerMode.ClearShot)]);
        director.Step(.1f);
        Assert.Equal("cam", director.Main!.Id);
    }

    [Theory]
    [InlineData(GroupFraming.Dolly)]
    [InlineData(GroupFraming.Zoom)]
    public void GroupFitsTheFrame(GroupFraming framing)
    {
        places["a"] = new(new(-1, 0, 0), Quaternion.Identity);
        places["b"] = new(new(1, 0, 0), Quaternion.Identity);
        places["g"] = new(default, Quaternion.Identity);
        var world = new CameraWorld(id => places.TryGetValue(id, out var p) ? p : null) { Children = id => id == "g" ? ["a", "b"] : [], Groups = new HashSet<string> { "g" } };
        var director = With(world, new VirtualCamera("cam") { Follow = "g", LookAt = "g", Offset = new(0, 0, 10), LookOffset = default, Framing = framing });
        Run(director, 1);
        (places["a"], places["b"]) = (new(new(-15, 0, 0), Quaternion.Identity), new(new(15, 0, 0), Quaternion.Identity));
        var pose = Run(director, 4);
        Assert.InRange(MathF.Abs(OnScreen(pose, new(15, 0, 0)).X), .1f, .45f);
    }

    [Fact]
    public void SoloImpulseAndHero()
    {
        var director = With(World(), new VirtualCamera("cam") { Priority = 1, Position = PositionControl.None, Rotation = RotationControl.None }, new VirtualCamera("cam2") { Priority = 9, Position = PositionControl.None, Rotation = RotationControl.None });
        director.Solo = "cam";
        Assert.Equal(0, director.Step(.1f)!.Value.Position.X, 2);
        director.Solo = "";
        Assert.Equal(50, Run(director, 2).Position.X, 2);
        CameraImpulse.At(new(50, 2, 10), 2);
        float far = 0;
        for (int i = 0; i < 20; i++) far = Math.Max(far, (director.Step(1f / 60)!.Value.Position - new Vector3(50, 2, 10)).Length());
        Assert.True(far > .02f);
        Assert.Equal(50, Run(director, 1).Position.X, 4);        // утихло
        CameraImpulse.At(new(900, 0, 0), 9);
        Assert.Equal(50, director.Step(.02f)!.Value.Position.X, 4);      // далёкий взрыв не виден
        var hero = new HeroCamera(new CameraPose(new(-7, 0, 0), Quaternion.Identity, 60), 0, 0);
        Assert.Equal("cam2", StepMain(director, hero));          // виртуальная важнее своей камеры героя
        director.PriorityOf = (_, _) => -1;
        Assert.Equal(HeroCamera.Id, StepMain(director, hero));   // усыпили кодом — снимает героиня
    }

    private static string StepMain(CameraDirector director, HeroCamera hero)
    {
        director.Step(.1f, hero);
        return director.Main!.Id;
    }

    [Fact]
    public void BlendFromOneCameraIsSpecial()
    {
        var a = new VirtualCamera("cam") { Priority = 5, Position = PositionControl.None };
        var b = new VirtualCamera("cam2") { Priority = 0, Position = PositionControl.None, BlendTime = 9, BlendFrom = "cam", BlendFromStyle = BlendStyle.Cut };
        var director = Director(a, b);
        director.Step(.1f);
        director.Use([a with { Priority = -1 }, b]);
        Assert.Equal(50, director.Step(.01f)!.Value.Position.X, 2);
    }

    [Fact]
    public void EmptyLookAtLooksAtFollow()
    {
        places["pony"] = new(new(30, 0, 5), Quaternion.CreateFromAxisAngle(Vector3.UnitY, 2));
        var pose = Run(Director(new VirtualCamera("cam") { Follow = "pony", Offset = new(0, 3, 6), Binding = Binding.LockToTargetNoRoll }), 2);
        Assert.InRange(OnScreen(pose, new(30, 0, 5)).Length(), 0, .2f);
    }

    /// <summary>Мышью камеру крутят вокруг героя: она едет по кругу и не срезает угол, даже если за героем запаздывает.</summary>
    [Theory]
    [InlineData(PositionControl.PositionComposer, RotationControl.PanTilt)]
    [InlineData(PositionControl.OrbitalFollow, RotationControl.RotationComposer)]
    [InlineData(PositionControl.ThirdPersonFollow, RotationControl.None)]
    public void MouseMovesCameraInCircle(PositionControl position, RotationControl rotation)
    {
        var world = new CameraWorld(id => places.TryGetValue(id, out var p) ? p : null);
        var director = new CameraDirector(world);
        director.Use([new VirtualCamera("cam") { Follow = "pony", Position = position, Rotation = rotation, Damping = new(.5f), AimDamping = .5f, Distance = 3, Radius = 3, Shoulder = Vector3.Zero, VerticalArm = 0 }]);
        for (int i = 0; i < 600; i++) director.Step(1f / 60);
        var start = director.Step(1f / 60)!.Value;
        world.Look = new(5, 0);
        for (int i = 0; i < 36; i++)
        {
            var pose = director.Step(1f / 60)!.Value;
            Assert.Equal(start.Position.Length(), pose.Position.Length(), 1);
            Assert.True(Vector3.Dot(Forward(pose), Vector3.Normalize(-pose.Position)) > .99f, $"{i}: {pose}");
        }
        var end = director.Step(1f / 60)!.Value;
        Assert.True(Vector3.Dot(Vector3.Normalize(start.Position with { Y = 0 }), Vector3.Normalize(end.Position with { Y = 0 })) < -.95f);      // полкруга
    }

    [Fact]
    public void MixingBlendsChildrenByWeight()
    {
        var director = Managed(World(), Manager(ManagerMode.Mixing), Child("cam") with { Weight = 1 }, Child("cam2") with { Weight = 3 });
        Assert.Equal(37.5f, Run(director, .1f).Position.X, 2);
        Assert.Equal("m", director.Main?.Id);
    }

    [Fact]
    public void OrbitHeightChangesLensAndShake()
    {
        var world = World();
        var orbit = new VirtualCamera("cam") { Follow = "pony", Position = PositionControl.OrbitalFollow, Orbit = OrbitStyle.ThreeRing, ModifyByHeight = true, HeightFieldOfView = new(30, 90) };
        var director = With(world, orbit);
        world.Look = new Vector2(0, -1000);         // взгляд вниз до упора — камера наверху
        Assert.Equal(30, Run(director, .1f).FieldOfView, 1);
        world.Look = new Vector2(0, 1000);
        Assert.Equal(90, Run(director, .1f).FieldOfView, 1);
    }

    [Theory]
    [InlineData(false, 20)]
    [InlineData(true, 9.74f)]
    public void ConfineScreenKeepsTheWholeFrameInside(bool screen, float edge)
    {
        places["pony"] = new(new(30, 0, 0), Quaternion.Identity);
        places["box"] = new(Vector3.Zero, Quaternion.Identity);
        var world = new CameraWorld(id => places.TryGetValue(id, out var p) ? p : null) { Size = id => id == "box" ? new(40, 40, 100) : null };
        var side = new VirtualCamera("cam") { Follow = "pony", Offset = new(0, 0, 10), Rotation = RotationControl.None, ConfineTo = "box", ConfineScreen = screen };
        Assert.Equal(edge, Run(With(world, side), .1f).Position.X, 1);
    }
}
