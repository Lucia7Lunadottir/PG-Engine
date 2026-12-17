using Stride.Core.Mathematics;

namespace PG.Rendering.Water;

/// <summary>
/// Брызги воды — два исполнения с одним поведением: <see cref="SplashSpray"/> (капли считает процессор; до 8192, у каждой
/// упавшей капли — круг на воде) и <see cref="GpuSplash"/> (капли считает видеокарта; до 131 072). Какое — поле SplashOnGpu
/// у воды (её 17.12: «вариант и на CPU и GPU»).
/// </summary>
public interface ISplash
{
    /// <summary>Всплеск в place на поверхности высотой surface; strength — м/с поперёк воды; size — ширина вошедшего;
    /// many — поле SplashDrops (1 — обычно).</summary>
    void Burst(Vector3 place, float surface, float strength, float size, float many);

    /// <summary>Перед кадром: капли летят.</summary>
    void Step(float delta);
}

/// <summary>Сколько капель какого вида в всплеске — общее для обоих исполнений.</summary>
public static class SplashShape
{
    /// <summary>
    /// Венец, столб и водяная пыль. Больше капель (many) — это в основном больше мелкой пыли: в настоящем всплеске тысячи
    /// капель, почти все крошечные; крупных — десятки. Если размножить крупные, выйдет «снегопад», а не вода.
    /// </summary>
    public static (int Crown, int Column, int Mist) Counts(float strength, float many)
    {
        many = Math.Max(0, many);
        if (many <= 0) return (0, 0, 0);
        float baseCount = Math.Clamp(strength * 14, 10, 120);
        int crown = (int)(baseCount * Math.Min(many, 1 + (many - 1) * .25f));
        int column = (int)(baseCount * .2f * Math.Min(many, 1 + (many - 1) * .15f));
        int mist = (int)(baseCount * many * 1.5f);
        return (crown, column, mist);
    }

    /// <summary>Поле SplashDrops — капель в самом сильном всплеске — в долю обычного (у обычного их <see cref="Full"/>).</summary>
    public static float Many(float drops)
    {
        if (drops <= 0) return 0;
        float low = 0, high = 1000;
        for (int k = 0; k < 40; k++)
        {
            float mid = (low + high) / 2;
            var (a, b, c) = Counts(9, mid);
            if (a + b + c < drops) low = mid; else high = mid;
        }
        return high;
    }

    /// <summary>Капель в самом сильном обычном всплеске.</summary>
    public static int Full => Counts(9, 1) is var (a, b, c) ? a + b + c : 0;

    /// <summary>Как высоко летят: от силы входа.</summary>
    public static float Up(float strength) => Math.Clamp(strength * .9f, 1.5f, 7f);
}
