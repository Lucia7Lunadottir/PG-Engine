namespace PG.Core.Animation;

/// <summary>
/// Какой это скелет: пони, человек, четвероногое, птица — угадывается по найденным цепочкам и именам костей, как Avatar
/// при импорте. Нужен, чтобы знать, какие цепочки у него должны быть и какие ноги ставить на землю.
/// </summary>
public sealed partial class RigMap
{
    public const string Auto = "Auto", Pony = "Pony", Humanoid = "Humanoid", Quadruped = "Quadruped", Bird = "Bird", Generic = "Generic";

    private static readonly string[] Body = ["Spine", "Neck", "Head"], Four = ["LeftArm", "RightArm", "LeftLeg", "RightLeg"], Two = ["LeftLeg", "RightLeg"];

    /// <summary>Какие цепочки у такого скелета должны найтись.</summary>
    public static string[] Needs(string kind) => kind switch
    {
        Pony or Quadruped => [.. Body, "Tail", .. Four],
        Humanoid => [.. Body, .. Four],
        Bird => [.. Body, "LeftWing", "RightWing", .. Two],
        _ => [],
    };

    /// <summary>Какие цепочки — ноги, которые стоят на земле (FootIK у Rig).</summary>
    public static string[] Feet(string kind) => kind is Pony or Quadruped ? Four : kind is Humanoid or Bird ? Two : [];

    /// <summary>Тип по скелету: у кого крылья без рук — птица; копыта, рог, грива — пони; кисти и пальцы — человек; иначе четвероногое.</summary>
    public string KindOf(IReadOnlyList<RigNode> nodes)
    {
        bool Has(string chain) => chains.ContainsKey(chain);
        var words = string.Join(' ', nodes.Select(n => n.Name)).ToLowerInvariant();
        if (!Has("LeftLeg") && !Has("RightLeg")) return Generic;
        if (Has("LeftWing") && !Has("LeftArm")) return Bird;
        if (!Has("LeftArm")) return Generic;
        if (words.Contains("hoof") || words.Contains("mane") || Has("Horn")) return Pony;
        return new[] { "hand", "finger", "thumb", "clavicle", "forearm", "wrist" }.Any(words.Contains) ? Humanoid : Quadruped;
    }
}
