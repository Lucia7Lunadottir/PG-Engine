using PG.Core;
using Stride.Core.Mathematics;

namespace PG.EditorHost;

/// <summary>Вкладка «Сцена»: камера редактора и сетка, игра стоит.</summary>
public sealed class EditorGame(Messages messages, FrameMemory memory) : HostGame(messages, memory)
{
    private EditorGrid? grid;
    private SelectionOutline? outline;
    private string[] selected = [];

    protected override void Selected(IEnumerable<string> ids)
    {
        selected = ids.ToArray();
        outline?.Select(selected);
    }

    protected override void Prepare(ComponentReader request)
    {
        Vector3 eye = ToVector(request, "eye"), target = ToVector(request, "target");
        Camera.VerticalFieldOfView = request.Float("fov", 60);
        Camera.ViewMatrix = Matrix.LookAtRH(eye, target, Vector3.UnitY);
        if (outline is null)
        {
            outline = new SelectionOutline(GraphicsDevice);
            outline.Select(selected);
        }
        outline.Update(SceneView);
        grid ??= new EditorGrid(GraphicsDevice, Scene);
        grid.Follow(target, (eye - target).Length(), request.Bool("grid", true));
    }

    private static Vector3 ToVector(ComponentReader c, string name)
    {
        var v = c.Vector(name, default);
        return new Vector3(v.X, v.Y, v.Z);
    }
}
