namespace PG.Core;

/// <summary>
/// Правила уровней качества, общие для рисования (PG.Rendering/Quality.cs) и тестов: что получит картинка, когда сцена
/// просит одно, а игрок в «Настройках» выбрал другое.
/// </summary>
public static class QualityLevels
{
    /// <summary>Уровни отражений по возрастанию: так же их называет Post Processing камеры.</summary>
    public static readonly IReadOnlyList<string> ReflectionSteps = ["Off", "Low", "Half", "Full"];

    /// <summary>
    /// Отражения на самом деле: сцена просит свои (scene), игрок ограничивает сверху (most); on — отражения и
    /// постобработка включены. Неизвестный уровень сцены — нет отражений; неизвестный предел — без предела.
    /// </summary>
    public static string Reflections(string scene, string most, bool on)
    {
        int wanted = IndexOf(scene);
        if (!on || wanted <= 0) return "Off";
        int limit = IndexOf(most);
        return ReflectionSteps[Math.Min(wanted, limit < 0 ? ReflectionSteps.Count - 1 : limit)];
    }

    /// <summary>Шагов света по лучу в тумане: 0 — лучей нет.</summary>
    public static int FogSteps(string fogRays, bool postProcessing) => !postProcessing ? 0 : fogRays switch { "Off" => 0, "Low" => 8, _ => 16 };

    /// <summary>Вода: Low — гладкая, Medium — рябь, High — рябь, брызги и пузыри.</summary>
    public static (bool Ripples, bool Splashes) Water(string level) => (level != "Low", level == "High");

    private static int IndexOf(string step)
    {
        for (int index = 0; index < ReflectionSteps.Count; index++)
            if (ReflectionSteps[index] == step) return index;
        return -1;
    }
}
