using PG.Rendering;
using PG.Rendering.Views;

namespace PG.EditorHost;

/// <summary>Анимация кадрами (SpriteAnimation): раз в кадр шаг времени и клетка листа — виду спрайта.</summary>
public sealed class PlaySprites(World world, SceneView view, SpriteView sprites)
{
    private readonly Friflo.Engine.ECS.ArchetypeQuery<SpriteAnimation> query = world.Store.Query<SpriteAnimation>();

    public void Step(float delta, bool runs)
    {
        foreach (var entity in query.Entities)
        {
            ref var frames = ref entity.GetComponent<SpriteAnimation>();
            if (runs) frames.Advance(delta);
            if (view.Find(world.IdOf(entity)) is not { } shown) continue;
            int columns = Math.Max(1, frames.Columns);
            sprites.ShowFrame(shown, frames.Frame % columns, frames.Row, columns, Math.Max(1, frames.Rows));
        }
    }
}
