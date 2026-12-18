namespace PG.Components;

/// <summary>
/// Свет 2D-игры (её 19.12: «свет 2д нужны»): освещает спрайты и плитки с галочкой Lit, вместе с их картами нормалей.
/// Global — ровный свет на всю сцену (день, ночь, подземелье); Point — круг света радиусом Radius (факел, костёр);
/// Spot — фонарик: пятно света вперёд по оси X объекта, шириной Angle. Рисует PG.Rendering/Views/Light2DView.cs.
/// </summary>
[AddComponentMenu("2d")]
public struct Light2D
{
    [Choice("Global", "Point", "Spot")]
    [Default("Point")]
    public string Type;

    [Default("#ffffff")]
    public Color Color;

    [Default(1f)]
    [Min(0f)]
    public float Intensity;

    /// <summary>Докуда в плоскости игры доходит свет, в метрах.</summary>
    [Default(4f)]
    [Min(.1f)]
    [ShowIf("Type", "Point", "Spot")]
    public float Radius;

    /// <summary>Ширина фонарика, в градусах.</summary>
    [Default(60f)]
    [Range(1f, 170f)]
    [ShowIf("Type", "Spot")]
    public float Angle;

    /// <summary>Как высоко над картинкой висит свет: ниже — выпуклости карт нормалей резче, выше — свет ровнее.</summary>
    [Default(1f)]
    [Min(.05f)]
    [ShowIf("Type", "Point", "Spot")]
    [Tooltip("ниже — выпуклости карт нормалей резче, выше — свет ровнее")]
    public float Height;
}
