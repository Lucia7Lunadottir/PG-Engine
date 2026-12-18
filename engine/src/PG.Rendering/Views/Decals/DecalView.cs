using PG.Core;
using PG.Core.Meshes;
using PG.Rendering.Assets;
using Stride.Core;
using Stride.Engine;
using Stride.Rendering;
using Matrix4x4 = System.Numerics.Matrix4x4;
using Vector3 = System.Numerics.Vector3;

namespace PG.Rendering.Views.Decals;

/// <summary>Отметка на объекте: у него декаль.</summary>
public sealed class DecalMark : ActivableEntityComponent
{
    [DataMemberIgnore] internal ComponentReader Values { get; set; }
}

/// <summary>
/// Компонент Decal: картинка ложится сверху вниз на неподвижное под коробкой объекта. Сетку декали режет
/// <see cref="DecalCutter"/> — один раз и заново, только когда сдвинули декаль или то, что под ней. Рисует её обычный материал.
/// </summary>
public sealed class DecalView(Stride.Graphics.GraphicsDevice device, Scene scene, AssetLibrary assets, TerrainView lands) : IComponentView
{
    private readonly List<DecalMark> live = [];
    private readonly Dictionary<DecalMark, DecalPiece> pieces = [];
    private readonly DecalReceivers receivers = new(assets, lands);

    public string Component => "Decal";

    /// <summary>Сцена, чьи объекты — поверхности для декалей (ставится, когда она собрана).</summary>
    public SceneView? View { get; set; }

    public void Show(Entity entity, ComponentReader values)
    {
        entity.Add(new DecalMark { Values = values });
        live.Add(entity.Get<DecalMark>());
    }

    /// <summary>Перед кадром: убрать ушедшие декали, перерезать сдвинутые.</summary>
    public void Update()
    {
        for (int i = live.Count - 1; i >= 0; i--)
        {
            var mark = live[i];
            if (mark.Entity is not { } entity)
            {
                Forget(mark);
                live.RemoveAt(i);
                continue;
            }
            bool shown = mark.Enabled && entity.InScene();
            if (!pieces.TryGetValue(mark, out var piece)) pieces[mark] = piece = new DecalPiece(device, scene, assets);
            if (!shown)
            {
                piece.Hide();
                continue;
            }
            entity.Transform.UpdateWorldMatrix();
            var box = Box(entity, mark.Values);
            int edits = View?.Edits ?? 0;
            if (piece.Fits(box, edits))
            {
                piece.Unhide();
                continue;
            }
            // сцену правили или декаль сдвинули: заново найти, что под ней; режется, только если это и правда другое
            var under = View is null ? [] : receivers.Under(View, box, entity);
            piece.Show(box, under, mark.Values, edits);
        }
    }

    private void Forget(DecalMark mark)
    {
        if (pieces.Remove(mark, out var piece)) piece.Dispose();
    }

    /// <summary>Коробка декали в мире: её размер, потом место и поворот объекта (и его масштаб).</summary>
    private static Matrix4x4 Box(Entity entity, ComponentReader values)
    {
        var size = values.Vector("Size", new Vector3(2, 1, 2));
        return Matrix4x4.CreateScale(Vector3.Max(size, new Vector3(.01f))) * entity.Transform.WorldMatrix.ToNumerics();
    }
}
