using System.Numerics;
using Friflo.Engine.ECS;

namespace PG.Sounds;

/// <summary>Зоны музыки и эха: коробки размером с объект.</summary>
internal sealed class AudioZones(World world, Func<string, Matrix4x4?> where)
{
    private readonly ArchetypeQuery<MusicZone> music = world.Store.Query<MusicZone>();
    private readonly ArchetypeQuery<ReverbZone> rooms = world.Store.Query<ReverbZone>();

    public bool Any => music.Count > 0;

    /// <summary>Сколько метров до коробки; 0 — внутри.</summary>
    private float Away(Entity zone, Vector3 at)
    {
        if (where(world.IdOf(zone)) is not { } m || !Matrix4x4.Decompose(m, out var size, out var turn, out var center))
            return float.MaxValue;
        var local = Vector3.Abs(Vector3.Transform(at - center, Quaternion.Inverse(turn))) - Vector3.Abs(size) / 2;
        return Vector3.Max(local, Vector3.Zero).Length();
    }

    /// <summary>Музыка зоны, где мы стоим. Зон несколько — побеждает меньшая по списку.</summary>
    public MusicZone? Music(Vector3 at)
    {
        foreach (var zone in music.Entities)
            if (!string.IsNullOrEmpty(zone.GetComponent<MusicZone>().Clip) && Away(zone, at) <= 0)
                return zone.GetComponent<MusicZone>();
        return null;
    }

    public (float Reverb, float Size, float Lowpass) Room(Vector3 at)
    {
        (float Reverb, float Size, float Lowpass) result = default;
        foreach (var zone in rooms.Entities)
        {
            var r = zone.GetComponent<ReverbZone>();
            float part = 1 - Math.Clamp(Away(zone, at) / Math.Max(.01f, r.Blend), 0, 1);
            if (part <= 0) continue;
            if (r.Reverb * part > result.Reverb) (result.Reverb, result.Size) = (r.Reverb * part, r.RoomSize);
            // слух привыкает к частоте неравномерно: от 20 кГц к нужной идём по степеням
            if (r.Lowpass > 0)
                result.Lowpass = 20000 * MathF.Pow(Math.Clamp(r.Lowpass, 50, 20000) / 20000, part);
        }
        return result;
    }
}
