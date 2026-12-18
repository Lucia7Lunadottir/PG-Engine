namespace PG.Components;

/// <summary>
/// Скиннинг спрайта: картинка делится на сетку, и каждая точка сетки идёт за ближайшими костями Bone2D среди потомков
/// объекта (как сильно — считается само, по расстоянию до кости). Гнёт сетку PG.Rendering/Views/Skin2D/SpriteSkins.cs.
/// </summary>
[AddComponentMenu("2d")]
public struct SpriteSkin
{
    /// <summary>Сколько клеток сетки по длинной стороне картинки: больше — плавнее изгиб.</summary>
    [Default(12)]
    [Min(1f)]
    [Max(64f)]
    public int Detail;

    /// <summary>Сколько костей ведут одну точку: 1 — жёстко, как куски; 2–4 — мягкий изгиб на суставах.</summary>
    [Default(2)]
    [Range(1f, 4f)]
    public int Influence;

    [InspectorButton("bones_open")]
    [Tooltip("Окно, где кости рисуют мышью прямо по картинке")]
    public string Bones;
}
