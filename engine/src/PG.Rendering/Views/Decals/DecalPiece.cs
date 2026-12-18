using PG.Core;
using PG.Core.Meshes;
using PG.Rendering.Assets;
using Stride.Engine;
using Stride.Rendering;
using Matrix4x4 = System.Numerics.Matrix4x4;

namespace PG.Rendering.Views.Decals;

/// <summary>
/// Сетка одной декали в мире: свой объект Stride (в мировых координатах) с моделью и материалом. Помнит, из чего вырезана,
/// и режет заново, только если декаль, её поля или поверхности под ней стали другими.
/// </summary>
internal sealed class DecalPiece(Stride.Graphics.GraphicsDevice device, Scene scene, AssetLibrary assets) : IDisposable
{
    private readonly Entity holder = new("decal");
    private Mesh? built;
    private Matrix4x4 box;
    private int edits = -1;
    private string surfaces = "";

    /// <summary>Ничего не поменялось: та же коробка, сцену не правили. Поля декали поменять нельзя: тогда приходит новая отметка.</summary>
    public bool Fits(Matrix4x4 at, int sceneEdits) => at == box && sceneEdits == edits;

    public void Show(Matrix4x4 at, List<(string Id, DecalReceiver Surface)> under, ComponentReader fields, int sceneEdits)
    {
        var signature = string.Join(";", under.Select(item => item.Id + "@" + item.Surface.World.GetHashCode()));
        bool same = at == box && signature == surfaces;
        (box, edits, surfaces) = (at, sceneEdits, signature);
        if (!same) Rebuild(under, fields);
        Unhide();
    }

    public void Unhide()
    {
        if (built is not null && holder.Scene is null) holder.Scene = scene;
    }

    public void Hide() => holder.Scene = null;

    private void Rebuild(List<(string Id, DecalReceiver Surface)> under, ComponentReader fields)
    {
        Free();
        if (DecalCutter.Cut(box, under.Select(item => item.Surface), fields.Float("AngleLimit", 70)) is not { } mesh)
        {
            Hide();
            return;
        }
        built = DecalMesh.Build(device, mesh, System.Numerics.Vector3.Normalize(System.Numerics.Vector3.TransformNormal(System.Numerics.Vector3.UnitX, box)));
        var model = new Model();
        model.Meshes.Add(built);
        model.Materials.Add(assets.Materials.Create(Look(fields)));
        holder.Add(new ModelComponent(model) { IsShadowCaster = false });
    }

    /// <summary>Материал декали: из файла или картинка с цветом; всегда полупрозрачный — края картинки прозрачны.</summary>
    private MaterialLook Look(ComponentReader fields)
    {
        var look = assets.Look(fields.Text("Material", "")) ?? new MaterialLook
        {
            Color = fields.Color("Color", System.Numerics.Vector3.One).ToColor(),
            Texture = assets.Picture(fields.Text("Texture", "")),
        };
        var blend = look.Blend == "Opaque" ? "Alpha" : look.Blend;
        return look with { Blend = blend, Opacity = look.Opacity * Math.Clamp(fields.Float("Opacity", 1), 0, 1) };
    }

    private void Free()
    {
        holder.Remove<ModelComponent>();
        if (built is not null) DecalMesh.Free(built);
        built = null;
    }

    public void Dispose()
    {
        Hide();
        Free();
    }
}
