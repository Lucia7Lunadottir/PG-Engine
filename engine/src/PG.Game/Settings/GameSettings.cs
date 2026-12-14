using System.Numerics;

namespace PG.Settings;

/// <summary>
/// Страница «Game» настроек проекта (ProjectSettings).
/// </summary>
[SettingsPage("project/Game")]
public struct GameSettings
{
    public string Name;

    public string Company;

    [Default("1.0")]
    public string Version;

    [Asset("png", "jpg", "jpeg", "bmp")]
    public string Icon;
}
