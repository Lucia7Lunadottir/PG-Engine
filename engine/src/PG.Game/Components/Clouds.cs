namespace PG.Components;

/// <summary>
/// Компонент Clouds в «Свойствах»: объёмные облака одним слоем на всю сцену (как туман — берётся с первого включённого объекта).
/// Работает с любым небом. Слой лежит между высотами Bottom и Top мира: облака бывают и над головой, и внизу, в долине.
/// Движок читает компонент по именам полей (Views/CloudsView.cs).
/// </summary>
[AddComponentMenu("render")]
public struct Clouds
{
    /// <summary>Сколько неба закрыто: 0 — облаков нет, 0.2 — кучевые, 0.5 — почти пасмурно, 1 — пасмурно.</summary>
    [Default(.3f)]
    [Min(0f)]
    [Max(1f)]
    public float Coverage;

    /// <summary>Нижний край слоя, метров по высоте мира.</summary>
    [Default(1500f)]
    public float Bottom;

    /// <summary>Верхний край слоя, метров по высоте мира.</summary>
    [Default(4000f)]
    public float Top;

    /// <summary>Густота: 1 — обычные облака, меньше — прозрачнее, больше — плотнее и темнее внизу.</summary>
    [Default(1f)]
    [Min(0f)]
    [Max(4f)]
    public float Density;

    /// <summary>Размер облаков: 1 — обычные (около 14 км на узор), меньше — мельче (низкие клочья в долине).</summary>
    [Default(1f)]
    [Min(.02f)]
    [Max(10f)]
    public float Size;

    /// <summary>Ветер, метров в секунду.</summary>
    [Default(10f)]
    [Min(0f)]
    [Max(100f)]
    public float Wind;

    /// <summary>Куда дует ветер, градусов вокруг вертикали.</summary>
    [Min(-360f)]
    [Max(360f)]
    public float WindDirection;
}
