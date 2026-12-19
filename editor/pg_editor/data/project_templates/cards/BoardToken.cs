using System;
using System.Numerics;
using PG;

/// <summary>Фишка на картах со связями: плавно идёт к карте, где она стоит (CardTable.TokenAt).</summary>
public partial struct BoardToken : IComponent
{
    public float Speed = 8f;

    void Update(ref Transform transform, in Time time)
    {
        if (CardTable.TokenAt is null)
            return;
        float step = 1 - MathF.Exp(-Speed * time.Delta);
        transform.Position = Vector3.Lerp(transform.Position, CardTable.TokenPlace, step);
    }
}
