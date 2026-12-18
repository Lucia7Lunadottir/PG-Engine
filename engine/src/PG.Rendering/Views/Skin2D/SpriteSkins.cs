using System.Numerics;
using PG.Core;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;

namespace PG.Rendering.Views.Skin2D;

/// <summary>
/// Скиннинг спрайтов (SpriteSkin): перед кадром сетка каждого спрайта гнётся за костями Bone2D среди его потомков.
/// Сетка строится заново, только когда поменялись картинка, Detail, Influence или поза привязки костей; иначе — только
/// новые места точек одним буфером. Спрайт без костей остаётся прямоугольником SpriteView.
/// Сетку ставим своей моделью (те же материалы): подмену Mesh.Draw у уже показанной модели Stride не замечает.
/// Сняли SpriteSkin или кости — спрайту возвращается его модель от SpriteView.
/// </summary>
public sealed class SpriteSkins(GraphicsDevice device, SceneView view) : IDisposable
{
    private readonly Dictionary<string, Skinned> skins = [];
    private readonly List<(Entity Bone, BoneRest Pose)> found = [];
    private Matrix4x4[] matrices = new Matrix4x4[8];

    private sealed record Skinned(SkinGrid Grid, string Key, Model Ours, Model Original);

    /// <summary>Перед кадром.</summary>
    public void Update()
    {
        HashSet<string>? alive = null;
        foreach (var (id, record) in view.Records.With("SpriteSkin"))
        {
            if (!view.Records.IsActive(id) || view.Find(id) is not { } entity || entity.Get<SpriteMark>() is not { } mark
                || entity.Get<ModelComponent>() is not { Model: { } model } shown || model.Meshes.Count == 0) continue;
            found.Clear();
            Collect(entity);
            if (found.Count == 0) continue;
            var c = new ComponentReader(record.Components["SpriteSkin"]);
            int detail = Math.Clamp((int)c.Float("Detail", 12), 1, 64), influence = Math.Clamp((int)c.Float("Influence", 2), 1, 4);
            string key = string.Join(";", found.Select(bone => bone.Pose)) + $"|{mark.Shape}|{detail}|{influence}";
            skins.TryGetValue(id, out var skin);
            var original = skin is not null && model == skin.Ours ? skin.Original : model;      // не наша — SpriteView показал спрайт заново
            if (skin is null || skin.Key != key || model != skin.Ours)
            {
                var grid = skin?.Key == key ? skin.Grid : new SkinGrid(device, mark.Shape, detail, influence, [.. found.Select(bone => bone.Pose)]);
                if (skin is not null && skin.Grid != grid) skin.Grid.Dispose();
                skins[id] = skin = new Skinned(grid, key, Own(original, grid, found.Sum(bone => bone.Pose.Length) + Math.Max(mark.Shape.Size.X, mark.Shape.Size.Y)), original);
                shown.Model = skin.Ours;
            }
            skin.Grid.Bend(Matrices(entity), device);
            (alive ??= []).Add(id);
        }
        foreach (var id in skins.Keys.Where(id => alive?.Contains(id) != true).ToArray())
        {
            var gone = skins[id];
            if (view.Find(id)?.Get<ModelComponent>() is { } shown && shown.Model == gone.Ours) shown.Model = gone.Original;
            gone.Grid.Dispose();
            skins.Remove(id);
        }
    }

    /// <summary>Модель со своей сеткой и материалами спрайта; reach — докуда может достать согнутая сетка.</summary>
    private static Model Own(Model original, SkinGrid grid, float reach)
    {
        var box = new Stride.Core.Mathematics.BoundingBox(new(-reach, -reach, -1), new(reach, reach, 1));
        var ours = new Model();
        ours.Meshes.Add(new Mesh(original.Meshes[0]) { Draw = grid.Draw, BoundingBox = box, BoundingSphere = Stride.Core.Mathematics.BoundingSphere.FromBox(box) });
        foreach (var material in original.Materials) ours.Materials.Add(material);
        return ours;
    }

    /// <summary>Кости среди потомков: объекты сцены с Bone2D, по порядку обхода.</summary>
    private void Collect(Entity parent)
    {
        foreach (var child in parent.GetChildren())
        {
            if (view.Records.All.TryGetValue(child.Name, out var record) && record.Components.TryGetValue("Bone2D", out var json) && view.Records.IsActive(child.Name))
            {
                var c = new ComponentReader(json);
                found.Add((child, new BoneRest(c.Vector2("RestPosition", Vector2.Zero), c.Float("RestAngle", 0), Math.Max(.01f, c.Float("Length", 1)))));
            }
            Collect(child);
        }
    }

    /// <summary>Для каждой кости: из её покоя в её место сейчас, в координатах спрайта.</summary>
    private ReadOnlySpan<Matrix4x4> Matrices(Entity sprite)
    {
        if (matrices.Length < found.Count) matrices = new Matrix4x4[found.Count * 2];
        sprite.Transform.UpdateWorldMatrix();
        Matrix4x4.Invert(sprite.Transform.WorldMatrix.ToNumerics(), out var toSprite);
        for (int i = 0; i < found.Count; i++)
        {
            found[i].Bone.Transform.UpdateWorldMatrix();
            Matrix4x4.Invert(found[i].Pose.Matrix, out var fromRest);
            matrices[i] = fromRest * found[i].Bone.Transform.WorldMatrix.ToNumerics() * toSprite;
        }
        return matrices.AsSpan(0, found.Count);
    }

    public void Dispose()
    {
        foreach (var skin in skins.Values) skin.Grid.Dispose();
        skins.Clear();
    }
}
