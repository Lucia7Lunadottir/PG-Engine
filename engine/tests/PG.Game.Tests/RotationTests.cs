using System.Numerics;
using PG;
using Xunit;
using Transform = PG.Transform;

namespace PG.Game.Tests;

/// <summary>Повороты как в Unity и ровно как в «Свойствах».</summary>
public class RotationTests
{
    [Fact]
    public void EulerIsWhatTheInspectorShows()
    {
        var degrees = new Vector3(20, 75, -10);
        var editor = PG.Core.Transform.Read(new PG.Core.ComponentReader(System.Text.Json.JsonDocument.Parse("{\"Rotation\": [20, 75, -10]}").RootElement)).Rotation;
        Assert.True(Quaternion.Angle(Quaternion.Euler(degrees), editor) < .01f);
        var back = Quaternion.Euler(degrees).eulerAngles;
        Assert.True(Vector3.Distance(degrees, back) < .01f, back.ToString());
    }

    [Fact]
    public void LookRotationTurnsForwardThere()
    {
        foreach (var way in new[] { new Vector3(1, 0, 0), new Vector3(0, 0, 1), new Vector3(1, 2, -3), Vector3.up })
        {
            var t = new Transform { Rotation = Quaternion.LookRotation(way), Scale = Vector3.One };
            Assert.True(Vector3.Distance(t.Forward, way.normalized) < 1e-4f, $"{way} -> {t.Forward}");
        }
        var me = new Transform { Position = new Vector3(1, 0, 1), Rotation = Quaternion.identity, Scale = Vector3.one };
        me.LookAt(new Vector3(1, 0, 5));
        Assert.True(Vector3.Distance(me.Forward, Vector3.back) < 1e-4f);
        Assert.True(Vector3.Distance(me.Up, Vector3.up) < 1e-4f);
    }

    [Fact]
    public void RotateTranslateAndHelpers()
    {
        var t = new Transform { Rotation = Quaternion.identity, Scale = Vector3.one };
        t.Rotate(0, 90, 0);
        Assert.True(Vector3.Distance(t.Forward, Quaternion.Euler(0, 90, 0) is var q ? Vector3.Transform(Vector3.forward, q) : default) < 1e-5f);
        t.Translate(Vector3.forward * 2);
        Assert.True(Vector3.Distance(t.Position, t.Forward * 2) < 1e-5f);
        Assert.Equal(90f, Vector3.Angle(Vector3.up, Vector3.right), 3);
        Assert.Equal(-90f, Vector3.SignedAngle(Vector3.right, Vector3.back, Vector3.up), 3);
        Assert.Equal(Vector3.Zero, Vector3.zero.normalized);
        Assert.Equal(5f, new Vector3(3, 4, 0).magnitude);
        Assert.True(Vector3.Distance(Vector3.Transform(Vector3.up, Quaternion.FromToRotation(Vector3.up, Vector3.right)), Vector3.right) < 1e-5f);
        Assert.True(Vector3.Distance(Vector3.Transform(Vector3.up, Quaternion.AngleAxis(90, Vector3.forward)), Vector3.right) < 1e-5f);
        Assert.Equal(new Vector3(0, 0, 1), Vector3.MoveTowards(Vector3.zero, new Vector3(0, 0, 10), 1));
    }
}
