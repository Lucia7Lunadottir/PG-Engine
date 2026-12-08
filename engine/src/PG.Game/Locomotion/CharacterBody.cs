using System.Numerics;

namespace PG;

/// <summary>Размеры персонажа, взятые с модели. Feet — где низ ног относительно точки объекта.</summary>
public struct CharacterBody : IComponent
{
    public float Feet, Height, Radius;

    /// <summary>На сколько радиан «перёд» модели повёрнут от «переда» движка. У файлов glTF — на пол-оборота.</summary>
    public float Front;

    /// <summary>Куда смотрит лицо, в радианах вокруг вертикали.</summary>
    public readonly float Facing(in Transform t)
    {
        var forward = t.Forward;
        return MathF.Atan2(-forward.X, -forward.Z) - Front;
    }

    /// <summary>Куда смотрит лицо, направлением.</summary>
    public readonly Vector3 Forward(in Transform t) => Angles.Way(Facing(t));

    /// <summary>Как повернуть объект, чтобы лицо смотрело туда.</summary>
    public readonly Quaternion Face(float yaw) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw + Front);
}
