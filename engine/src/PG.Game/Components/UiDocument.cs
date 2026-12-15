using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент UiDocument в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("interface")]
public struct UiDocument
{
    public UiPageLink Page;

    public int Order;

    [Tooltip("Что вызвать, когда на странице что-то сделали: нажали кнопку, поменяли значение поля, нажали «Назад». Как OnClick у кнопки холста, только кнопка — элемент страницы (её id).")]
    public PageEvent[] Events;
}

/// <summary>Что случилось с элементом страницы.</summary>
public enum PageEventKind
{
    /// <summary>Нажали (кнопка, любой элемент).</summary>
    Click,

    /// <summary>Поменяли значение (поле ввода, галочка, ползунок, список): метод получает новое значение.</summary>
    Change,

    /// <summary>Нажали «Назад» (B / ○ / Esc), пока элемент или его содержимое в фокусе; у всей страницы — где бы фокус ни был.</summary>
    Back,
}

/// <summary>
/// Событие страницы на компоненте UiDocument: у какого элемента — что случилось — что вызвать.
/// Element — id элемента в HTML (<c>&lt;button id="play"&gt;</c>); «*» — вся страница.
/// </summary>
public struct PageEvent
{
    /// <summary>Вся страница вместо одного элемента.</summary>
    public const string WholePage = "*";

    [Kind("page_element")]
    [Tooltip("Элемент страницы: его id в HTML. «Вся страница» — событие любого элемента.")]
    public string Element;

    public PageEventKind On;

    public GameEvent Call;
}
