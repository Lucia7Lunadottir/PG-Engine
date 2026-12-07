namespace PG.Editor;

/// <summary>Пункт меню редактора: <c>[MenuItem("Мои/Расставить деревья")]</c> над static-методом.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class MenuItemAttribute(string path, string shortcut = "") : Attribute
{
    public string Path => path;

    /// <summary>Клавиши: «Ctrl+Shift+T».</summary>
    public string Shortcut => shortcut;
}

/// <summary>Свой редактор компонента: <c>[CustomEditor("Chaser")]</c> над классом <see cref="ComponentEditor"/>.</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class CustomEditorAttribute(string component) : Attribute
{
    public string Component => component;
}
