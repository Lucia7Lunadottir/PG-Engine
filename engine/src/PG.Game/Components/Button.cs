using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент Button в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu]
public struct Button
{
    [Default(true)]
    public bool Interactable;

    [Choice("ColorTint", "SpriteSwap", "None")]
    [Tooltip("как кнопка показывает состояние: цветом, своей картинкой или никак")]
    public string Transition;

    [Default("#d9d9d9")]
    [ShowIf("Transition", "ColorTint")]
    [Tooltip("навели мышью")]
    public Color HoverColor;

    [Default("#d9d9d9")]
    [ShowIf("Transition", "ColorTint")]
    [Tooltip("выбрана геймпадом или стрелками")]
    public Color SelectedColor;

    [Default("#a6a6a6")]
    [ShowIf("Transition", "ColorTint")]
    public Color PressedColor;

    [Default("#808080")]
    [ShowIf("Transition", "ColorTint")]
    public Color DisabledColor;

    [Asset("png", "jpg", "jpeg", "bmp", "tga")]
    [ShowIf("Transition", "SpriteSwap")]
    public string HoverSprite;

    [Asset("png", "jpg", "jpeg", "bmp", "tga")]
    [ShowIf("Transition", "SpriteSwap")]
    public string SelectedSprite;

    [Asset("png", "jpg", "jpeg", "bmp", "tga")]
    [ShowIf("Transition", "SpriteSwap")]
    public string PressedSprite;

    [Asset("png", "jpg", "jpeg", "bmp", "tga")]
    [ShowIf("Transition", "SpriteSwap")]
    public string DisabledSprite;

    [Default(1f)]
    [Min(0.1f)]
    [Max(3f)]
    public float HoverScale;

    [Default(1f)]
    [Min(0.1f)]
    [Max(3f)]
    public float SelectedScale;

    [Default(0.1f)]
    [Min(0f)]
    [Max(5f)]
    public float FadeTime;

    [Header("Sound")]
    [Asset("wav", "ogg", "mp3", "flac")]
    [Tooltip("когда подсветили: мышью или геймпадом")]
    public string HoverSound;

    [Asset("wav", "ogg", "mp3", "flac")]
    public string ClickSound;

    [Header("Navigation")]
    [Tooltip("куда с геймпада вверх; пусто — ближайшая кнопка в ту сторону")]
    public ObjectLink NavUp;

    public ObjectLink NavDown;

    public ObjectLink NavLeft;

    public ObjectLink NavRight;

    public GameEvent OnClick;
}
