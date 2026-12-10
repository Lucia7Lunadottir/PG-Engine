using System.Numerics;
using System.Text.Json;
using PG.Core;
using Xunit;

namespace PG.Simulation.Tests;

/// <summary>Collider с Fit = Custom — как в Unity: центр и размер в метрах (капсула ствола её деревьев WWT, 10.12).</summary>
public sealed class ColliderFitTests
{
    private static BodySetup? Read(string collider, ModelBox? model)
    {
        var scene = new SceneRecords();
        var text = """{"tree": {"name": "Tree", "parent": null, "active": true, "components": {"Transform": {"Position": [10, 0, 0], "Rotation": [0, 0, 0], "Scale": [2, 2, 2]}, "Collider": COLLIDER}}}""";
        scene.Apply(JsonDocument.Parse(text.Replace("COLLIDER", collider)).RootElement);
        return BodyReader.Read(scene, "tree", _ => model);
    }

    [Fact]
    public void CustomFitUsesMetresNotTheModelBox()
    {
        var crown = new ModelBox(new Vector3(0, 6, 0), new Vector3(6, 12, 6));          // габариты дерева с кроной
        var trunk = Read("""{"Shape": "Capsule", "Fit": "Custom", "Center": [0, 4.7, 0], "Size": [1, 10.4, 1]}""", crown)!;
        Assert.Equal(new Vector3(2, 20.8f, 2), trunk.Size);          // в метрах, с масштабом объекта
        Assert.Equal(new Vector3(0, 9.4f, 0), trunk.Center);
        var fitted = Read("""{"Shape": "Capsule", "Size": [1, 1, 1]}""", crown)!;
        Assert.Equal(new Vector3(12, 24, 12), fitted.Size);          // по умолчанию — по модели, как было
    }
}
