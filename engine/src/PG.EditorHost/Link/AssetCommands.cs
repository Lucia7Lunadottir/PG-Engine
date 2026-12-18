using System.Text.Json;
using PG.Core;
using PG.Rendering;
using PG.Rendering.Assets;

namespace PG.EditorHost;

/// <summary>Файлы, которые правят в редакторе, хотя на диск они ещё не записаны: материалы, шейдеры, модели, клипы.</summary>
public sealed class AssetCommands(AssetLibrary assets, SceneView view, SceneDrawing drawing, Messages messages)
{
    public void AddTo(Commands commands)
    {
        commands.On("shaders", m => Edit(m, "shaders", assets.EditGraph));
        commands.On("vfx", m =>
        {
            Edit(m, "vfx", assets.Vfx.Edit);
            view.Refresh("VisualEffect");
        });
        commands.On("materials", m =>
        {
            drawing.ForgetMirrors();
            Edit(m, "materials", assets.Edit);
        });
        commands.On("models", m => Edit(m, "models", assets.EditModel));
        commands.On("textures", m =>
        {
            Edit(m, "textures", assets.EditTexture);
            view.Refresh("SpriteRenderer");            // нарезку картинки поменяли в «Редакторе спрайтов»: спрайты берут новые куски
        });
        foreach (var look in (string[])["shaders", "materials", "models", "textures"]) commands.On(look, _ => Repaint());
        commands.On("clips", m => Edit(m, "clips", assets.EditClip));
        commands.On("controllers", m => Edit(m, "controllers", assets.EditController));
        commands.On("clip", m => Tell(new ComponentReader(m)));
    }

    private static void Edit(JsonElement message, string part, Action<string, JsonElement> change)
    {
        if (message.TryGetProperty(part, out var all) && all.ValueKind == JsonValueKind.Object)
            foreach (var one in all.EnumerateObject()) change(one.Name, one.Value);
    }

    private void Repaint()
    {
        drawing.Light.SceneChanged();
        view.Refresh("MeshRenderer");
    }

    /// <summary>Рассказать редактору о клипе: длина и что в нём движется.</summary>
    private void Tell(ComponentReader request)
    {
        var name = request.Text("name", "");
        var clip = assets.Clip(name);
        var joints = assets.Model(request.Text("model", ""))?.Poses?.Joints ?? [];
        messages.Send(new
        {
            type = "clip", name, found = clip is not null, length = clip?.Length ?? 0, loop = clip?.Loop ?? false, joints,
            tracks = clip?.Tracks.Select(t => t.Path.Split('/')[^1]).Concat(clip.Shapes.Keys) ?? [],
        });
    }
}
