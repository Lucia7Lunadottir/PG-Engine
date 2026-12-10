using PG.Core;
using PG.Navigation;
using PG.Rendering;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Buffer = Stride.Graphics.Buffer;

namespace PG.EditorHost;

/// <summary>Показывает в сцене, где можно ходить: голубым по полу. Включается галочкой у компонента NavMesh.</summary>
public sealed class NavPreview(GraphicsDevice device, Scene scene, SceneView view, Materials materials, string? folder)
{
    private const double Quiet = .5;

    private readonly MaterialLook look = new() { Style = "Unlit", Color = new Color3(.2f, .65f, 1f), Opacity = .35f, Blend = "Transparent", TwoSided = true };
    private Task<List<System.Numerics.Vector3>>? building;
    private CancellationTokenSource? stop;
    private Entity? shown;
    private Buffer? buffer;
    private double changed = -1;

    /// <summary>Сцену поправили.</summary>
    public void Changed(double now) => changed = now;

    /// <summary>true — на экране должно появиться новое.</summary>
    public bool Step(double now, bool visible)
    {
        bool on = visible && view.Records.First(NavScene.Settings) is { } c && c.Bool("ShowInScene", true);
        if (!on)
        {
            bool had = shown is not null;
            Hide();
            changed = Math.Max(changed, 0);
            return had;
        }
        if (changed >= 0 && now - changed > Quiet)
        {
            changed = -1;
            stop?.Cancel();
            var mine = stop = new CancellationTokenSource();
            // «Обновлять сама» выключено — показываем запечённую карту, а правки сцены её не трогают, пока не нажмут «Запечь»
            if (view.Records.First(NavScene.Settings) is { } nav && !nav.Bool("AutoUpdate", true))
                building = Task.Run(() => NavBaking.Baked(view, folder)?.Triangles() ?? [], mine.Token);
            else
            {
                var (geometry, settings) = (NavScene.Collect(view), NavScene.SettingsOf(view.Records));
                building = Task.Run(() => NavMap.Build(geometry, settings, Jobs.Threads, mine.Token)?.Triangles() ?? [], mine.Token);
            }
        }
        if (building is not { IsCompleted: true } done) return building is not null || changed >= 0;
        building = null;
        if (done.IsCompletedSuccessfully) Show(done.Result);
        return true;
    }

    private void Hide()
    {
        if (shown is not null) shown.Scene = null;
        shown = null;
        buffer?.Dispose();
        buffer = null;
    }

    private void Show(List<System.Numerics.Vector3> points)
    {
        Hide();
        if (points.Count == 0) return;
        var vertices = points.Select(p => new VertexPositionNormalTexture(new Vector3(p.X, p.Y + .04f, p.Z), Vector3.UnitY, Vector2.Zero)).ToArray();
        var box = BoundingBox.FromPoints(vertices.Select(v => v.Position).ToArray());
        buffer = Buffer.Vertex.New(device, vertices);
        var model = new Model { new Mesh { Draw = new MeshDraw { PrimitiveType = PrimitiveType.TriangleList, VertexBuffers = [new VertexBufferBinding(buffer, VertexPositionNormalTexture.Layout, vertices.Length)], DrawCount = vertices.Length }, BoundingBox = box, BoundingSphere = BoundingSphere.FromBox(box) } };
        model.Materials.Add(materials.Create(look));
        shown = new Entity("Navigation") { new ModelComponent(model) { IsShadowCaster = false, RenderGroup = GizmoLayer.Group } };
        shown.Scene = scene;
    }
}
