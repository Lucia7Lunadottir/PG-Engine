using System.Numerics;
using PG.Rendering;
using PG.Rendering.Views;

namespace PG.EditorHost;

/// <summary>Эффекты идущей игры слушаются кода.</summary>
public sealed class PlayVfx : IVfxControl
{
    private readonly SceneView view;

    public PlayVfx(World world, SceneView view, VfxView effects, bool inGame = true)
    {
        this.view = view;
        world.Vfx = this;
        effects.InGame = inGame;
    }

    private VfxEffect? Of(string id) => VfxView.EffectOf(view.Find(id));

    public void Play(string id) => Of(id)?.Play();

    public void Stop(string id) => Of(id)?.Stop();

    public void Send(string id, string name) => Of(id)?.Send(name);

    public void Set(string id, string name, Vector4 value) => Of(id)?.Set(name, value);
}
