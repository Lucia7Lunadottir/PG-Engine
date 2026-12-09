namespace PG.Core.Timeline;

/// <summary>Как идёт движение от начала к концу: t от 0 до 1 превращается в долю пути. Имена — как в DOTween и на easings.net.</summary>
public static class Easing
{
    public static readonly string[] Names =
    [
        "Linear", "InSine", "OutSine", "InOutSine", "InQuad", "OutQuad", "InOutQuad", "InCubic", "OutCubic", "InOutCubic",
        "InQuart", "OutQuart", "InOutQuart", "InExpo", "OutExpo", "InOutExpo", "InBack", "OutBack", "InOutBack",
        "InElastic", "OutElastic", "InOutElastic", "InBounce", "OutBounce", "InOutBounce", "Step",
    ];

    public static float Apply(string name, float t)
    {
        t = Math.Clamp(t, 0, 1);
        const float back = 1.70158f, backInOut = back * 1.525f, tau = MathF.Tau;
        return name switch
        {
            "InSine" => 1 - MathF.Cos(t * MathF.PI / 2),
            "OutSine" => MathF.Sin(t * MathF.PI / 2),
            "InOutSine" => -(MathF.Cos(MathF.PI * t) - 1) / 2,
            "InQuad" => t * t,
            "OutQuad" => 1 - (1 - t) * (1 - t),
            "InOutQuad" => t < .5f ? 2 * t * t : 1 - MathF.Pow(-2 * t + 2, 2) / 2,
            "InCubic" => t * t * t,
            "OutCubic" => 1 - MathF.Pow(1 - t, 3),
            "InOutCubic" => t < .5f ? 4 * t * t * t : 1 - MathF.Pow(-2 * t + 2, 3) / 2,
            "InQuart" => t * t * t * t,
            "OutQuart" => 1 - MathF.Pow(1 - t, 4),
            "InOutQuart" => t < .5f ? 8 * t * t * t * t : 1 - MathF.Pow(-2 * t + 2, 4) / 2,
            "InExpo" => t <= 0 ? 0 : MathF.Pow(2, 10 * t - 10),
            "OutExpo" => t >= 1 ? 1 : 1 - MathF.Pow(2, -10 * t),
            "InOutExpo" => t <= 0 ? 0 : t >= 1 ? 1 : t < .5f ? MathF.Pow(2, 20 * t - 10) / 2 : (2 - MathF.Pow(2, -20 * t + 10)) / 2,
            "InBack" => (back + 1) * t * t * t - back * t * t,
            "OutBack" => 1 + (back + 1) * MathF.Pow(t - 1, 3) + back * MathF.Pow(t - 1, 2),
            "InOutBack" => t < .5f
                ? MathF.Pow(2 * t, 2) * ((backInOut + 1) * 2 * t - backInOut) / 2
                : (MathF.Pow(2 * t - 2, 2) * ((backInOut + 1) * (t * 2 - 2) + backInOut) + 2) / 2,
            "InElastic" => t <= 0 ? 0 : t >= 1 ? 1 : -MathF.Pow(2, 10 * t - 10) * MathF.Sin((t * 10 - 10.75f) * tau / 3),
            "OutElastic" => t <= 0 ? 0 : t >= 1 ? 1 : MathF.Pow(2, -10 * t) * MathF.Sin((t * 10 - .75f) * tau / 3) + 1,
            "InOutElastic" => t <= 0 ? 0 : t >= 1 ? 1 : t < .5f
                ? -(MathF.Pow(2, 20 * t - 10) * MathF.Sin((20 * t - 11.125f) * tau / 4.5f)) / 2
                : MathF.Pow(2, -20 * t + 10) * MathF.Sin((20 * t - 11.125f) * tau / 4.5f) / 2 + 1,
            "InBounce" => 1 - OutBounce(1 - t),
            "OutBounce" => OutBounce(t),
            "InOutBounce" => t < .5f ? (1 - OutBounce(1 - 2 * t)) / 2 : (1 + OutBounce(2 * t - 1)) / 2,
            "Step" => t < 1 ? 0 : 1,
            _ => t,
        };
    }

    private static float OutBounce(float t)
    {
        const float n = 7.5625f, d = 2.75f;
        if (t < 1 / d) return n * t * t;
        if (t < 2 / d) return n * (t -= 1.5f / d) * t + .75f;
        if (t < 2.5 / d) return n * (t -= 2.25f / d) * t + .9375f;
        return n * (t -= 2.625f / d) * t + .984375f;
    }
}
