using System.Numerics;
using Friflo.Engine.ECS;
using PG.Rendering.Views;

namespace PG.EditorHost;

/// <summary>Кто идёт по мягкой земле, оставляет следы: компонент GroundTracks.</summary>
public sealed class PlayTracks
{
    private readonly World world;
    private readonly GroundMarks marks;
    private readonly TerrainView lands;
    private readonly ArchetypeQuery<GroundTracks> query;

    public PlayTracks(World world, GroundMarks marks, TerrainView lands)
    {
        (this.world, this.marks, this.lands) = (world, marks, lands);
        query = world.Store.Query<GroundTracks>();
        marks.Map.Clear();
        marks.Use();
    }

    /// <summary>eye — где камера, fade — за сколько секунд след исчезает.</summary>
    public void Step(Vector3 eye, float delta, float fade)
    {
        marks.Map.Step(eye.X, eye.Z, delta, fade);
        foreach (var entity in query.Entities)
        {
            ref var tracks = ref entity.GetComponent<GroundTracks>();
            var place = world.PlaceOf(entity).Translation;
            var (radius, depth) = (tracks.Radius, tracks.Depth);
            bool near = lands.HeightAt(place.X, place.Z) is { } ground && place.Y - ground <= tracks.Reach && (!entity.HasComponent<CharacterController>() || entity.GetComponent<CharacterController>().IsGrounded);
            tracks.Walk(place, at =>
            {
                if (near) marks.Map.Stamp(at.X, at.Z, radius, depth);
            });
        }
    }
}
