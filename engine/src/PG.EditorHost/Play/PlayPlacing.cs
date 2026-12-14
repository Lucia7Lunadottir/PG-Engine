using Friflo.Engine.ECS;
using PG.Rendering;
using PG.Rendering.Animation;
using Shown = Stride.Engine.Entity;

namespace PG.EditorHost;

/// <summary>Каждый кадр ставит картинку туда, где игра держит объекты. На всех ядрах и без мусора.</summary>
public sealed class PlayPlacing
{
    private readonly World world;
    private readonly SceneView view;
    private readonly QueryJob<Transform> job;
    private Shown?[] shown = new Shown?[256];       // номер объекта игры -> его картинка
    private (int World, int View) version = (-1, -1);

    public PlayPlacing(World world, SceneView view)
    {
        (this.world, this.view) = (world, view);
        job = world.Store.Query<Transform>().ForEach((places, entities) =>
        {
            var all = places.Span;
            for (int i = 0; i < all.Length; i++)
                if ((uint)entities[i] < (uint)shown.Length && shown[entities[i]] is { } one)
                    Place(one, all[i]);
        });
    }

    public void Run()
    {
        if (version != (world.Version, view.Version)) Find();
        job.RunParallel();
        for (var all = world.Walk(); heroes > 0 && all.MoveNext();)
            if (!all.Current.Value.IsNull && all.Current.Value.HasComponent<HeroView>())
                Hide(all.Current.Value);
    }

    private int heroes;

    private void Find()
    {
        version = (world.Version, view.Version);
        Array.Clear(shown);
        heroes = 0;
        for (var all = world.Walk(); all.MoveNext();)
        {
            var (id, entity) = all.Current;
            if (entity.IsNull) continue;
            if (entity.Id >= shown.Length) Array.Resize(ref shown, Math.Max(entity.Id + 1, shown.Length * 2));
            shown[entity.Id] = view.Find(id);
            if (entity.HasComponent<HeroView>()) heroes++;
        }
    }

    /// <summary>От первого лица своё тело не видно.</summary>
    private void Hide(Entity entity)
    {
        if (shown[entity.Id] is not { } body) return;
        bool seen = !Characters.HidesBody(entity);
        if (body.Get<Stride.Engine.ModelComponent>() is { } model) model.Enabled = seen;
        if (body.Get<BatchedModel>() is { } batched) batched.Visible = seen;
    }

    private static void Place(Shown shown, in Transform t)
    {
        var at = shown.Transform;
        if (at.Position.X == t.Position.X && at.Position.Y == t.Position.Y && at.Position.Z == t.Position.Z
            && at.Rotation.X == t.Rotation.X && at.Rotation.Y == t.Rotation.Y && at.Rotation.Z == t.Rotation.Z && at.Rotation.W == t.Rotation.W
            && at.Scale.X == t.Scale.X && at.Scale.Y == t.Scale.Y && at.Scale.Z == t.Scale.Z) return;
        shown.Get<BatchedModel>()?.Stir();
        shown.Transform.Position = new(t.Position.X, t.Position.Y, t.Position.Z);
        shown.Transform.Rotation = new(t.Rotation.X, t.Rotation.Y, t.Rotation.Z, t.Rotation.W);
        shown.Transform.Scale = new(t.Scale.X, t.Scale.Y, t.Scale.Z);
    }
}
