using System.Text.RegularExpressions;

namespace PG.Core.Animation;

/// <summary>
/// Карта скелета: какие кости образуют спину, шею, ноги, крылья. По ней анимация одного скелета играет на другом.
/// Цепочки сравниваются по доле длины: нога из трёх костей переносится на ногу из двух — бедро на бедро, копыто на копыто.
/// Руки человека и передние ноги пони — одна цепочка (LeftArm), ноги человека и задние ноги пони — другая (LeftLeg).
/// </summary>
public sealed partial class RigMap
{
    public static readonly string[] Chains =
    [
        "Spine", "Neck", "Head", "Jaw", "Tail", "Horn", "LeftEar", "RightEar", "LeftEye", "RightEye",
        "LeftArm", "RightArm", "LeftLeg", "RightLeg", "LeftWing", "RightWing",
    ];

    // и анатомия лошади (её просьба 10.12: чтобы подходили и чужие скелеты пони): передние — плечевая, лучевая, пясть; задние — бедро, голень, плюсна
    private static readonly string[] Front = ["f", "front", "fore", "arm", "shoulder", "clavicle", "hand", "forearm", "upperarm", "lowerarm", "elbow", "wrist",
        "forelimb", "scapula", "humerus", "radius", "ulna", "carpus", "metacarpus", "knee_f"];
    private static readonly string[] Back = ["b", "back", "hind", "h", "rear", "leg", "thigh", "shin", "calf", "foot", "toe", "toebase", "knee", "upleg", "upperleg", "lowerleg", "ankle",
        "hindlimb", "femur", "tibia", "fibula", "tarsus", "metatarsus", "hock", "stifle"];
    private static readonly string[] Limb = [.. Front, .. Back, "hoof", "hip", "limb", "cannon", "pastern", "fetlock", "coffin", "phalanx", "prima", "secunda"];

    private readonly Dictionary<string, int[]> chains;

    private RigMap(Dictionary<string, int[]> chains) => this.chains = chains;

    /// <summary>Цепочка → номера узлов скелета, от корня к концу. Чего у скелета нет (крыльев у земной пони), того и в карте нет.</summary>
    public IReadOnlyDictionary<string, int[]> Of => chains;

    /// <summary>
    /// Угадать по именам костей. own — что поправила она: цепочка → имена костей через запятую; пусто — угадывать.
    /// </summary>
    public static RigMap Guess(IReadOnlyList<RigNode> nodes, IReadOnlyDictionary<string, string>? own = null)
    {
        var found = new Dictionary<string, List<int>>();
        for (int i = 0; i < nodes.Count; i++)
            if (nodes[i].Joint && ChainOf(nodes[i].Name) is { } chain)
            {
                if (!found.TryGetValue(chain, out var list)) found[chain] = list = [];
                list.Add(i);
            }
        foreach (var chain in found.Keys.ToList()) found[chain] = Connected(nodes, found[chain]);
        foreach (var (chain, text) in own ?? new Dictionary<string, string>())
        {
            var names = text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (names.Length == 0) continue;
            found[chain] = [.. names.Select(n => IndexOf(nodes, n)).Where(i => i >= 0)];
        }
        // узлы идут так, что родитель раньше ребёнка: порядок номеров — уже от корня к концу
        return new RigMap(found.Where(p => p.Value.Count > 0).ToDictionary(p => p.Key, p => p.Value.Order().ToArray()));
    }

    /// <summary>
    /// Только кости, что продолжают друг друга от корня цепочки. У пони Garry's Mod кость «right_hand» висит на черепе (держать ртом),
    /// а три кости крыла — рядом на рёбрах: по имени они в цепочке, по месту — нет. Иначе конец ноги оказался бы у головы.
    /// </summary>
    private static List<int> Connected(IReadOnlyList<RigNode> nodes, List<int> bones)
    {
        bones.Sort();
        // начало цепочки — кость без предка среди своих. Таких несколько — у которой больше своих потомков (лопатка ноги, а не right_hand на черепе);
        // поровну (wing_r, wing_open_r — по одной кости) — с самым простым именем
        var roots = bones.Where(b => !Above(nodes, b).Any(bones.Contains)).ToList();
        int root = roots.OrderByDescending(r => bones.Count(b => Above(nodes, b).Contains(r))).ThenBy(b => Words(nodes[b].Name).Count).ThenBy(b => b).First();
        var kept = new List<int> { root };
        foreach (int bone in bones.Where(b => b > root))
            for (int up = nodes[bone].Parent; up >= 0; up = nodes[up].Parent)
                if (kept.Contains(up))
                {
                    kept.Add(bone);
                    break;
                }
        return kept;
    }

    private static IEnumerable<int> Above(IReadOnlyList<RigNode> nodes, int bone)
    {
        for (int up = nodes[bone].Parent; up >= 0; up = nodes[up].Parent) yield return up;
    }

    private static int IndexOf(IReadOnlyList<RigNode> nodes, string name)
    {
        for (int i = 0; i < nodes.Count; i++)
            if (nodes[i].Name == name) return i;
        return -1;
    }

    /// <summary>Какая цепочка у кости с таким именем; null — никакая (волосы, пальцы, концы «_end»).</summary>
    public static string? ChainOf(string name)
    {
        var words = Words(name);
        if (words.Count == 0 || words.Contains("end") || words.Contains("nub") || words.Any(w => w is "hair" or "mane" or "thumb" or "index" or "ring" or "pinky" or "finger"))
            return null;
        if (words.Contains("middle") && words.Any(w => w is "hand" or "finger")) return null;
        var side = Side(words);
        if (words.Contains("wing")) return side is null ? null : side + "Wing";
        if (words.Contains("tail")) return "Tail";
        if (words.Contains("ear")) return side is null ? null : side + "Ear";
        if (words.Contains("eye")) return side is null ? null : side + "Eye";
        if (words.Contains("jaw")) return "Jaw";
        if (words.Contains("horn")) return "Horn";
        if (words.Contains("neck")) return "Neck";
        if (words.Any(w => w is "head" or "skull" or "scull" or "cranium")) return "Head";
        if (side is not null && words.Any(w => Limb.Contains(w)))
            return side + (IsFront(words) ? "Arm" : "Leg");
        if (words.Any(w => w is "spine" or "chest" or "hips" or "hip" or "pelvis" or "torso" or "body" or "ribcage" or "ribs" or "withers" or "loin")) return "Spine";
        return null;
    }

    private static bool IsFront(List<string> words)
    {
        if (words.Any(w => w is "lf" or "rf" or "fl" or "fr")) return true;
        if (words.Any(w => w is "lb" or "rb" or "bl" or "br" or "lh" or "rh")) return false;
        if (words.Any(w => w is "front" or "fore" or "forelimb" or "humerus" or "radius" or "ulna" or "scapula" or "metacarpus" or "carpus")) return true;     // «Front Leg.L» у собаки — передняя, хоть и «leg»
        if (words.Any(w => w is "back" or "hind" or "rear" or "hindlimb" or "femur" or "tibia" or "metatarsus" or "tarsus" or "hock" or "stifle")) return false;
        return words.Any(w => Front.Contains(w)) && !words.Any(w => w is "leg" or "thigh" or "upleg" or "foot" or "hind" or "back");
    }

    private static string? Side(List<string> words)
    {
        bool left = words.Any(w => w is "l" or "left" or "lf" or "lb" or "lh" or "fl" or "bl");
        bool right = words.Any(w => w is "r" or "right" or "rf" or "rb" or "rh" or "fr" or "br");
        return left == right ? null : left ? "Left" : "Right";
    }

    /// <summary>«mixamorig:LeftUpLeg» → left, up, leg; «LF Upper Hoof» → lf, upper, hoof; «Wing.L.001» → wing, l, 001.</summary>
    private static List<string> Words(string name)
    {
        name = name.Replace("mixamorig", "", StringComparison.OrdinalIgnoreCase);
        name = Camel().Replace(name, " ");
        return [.. Splitter().Split(name.ToLowerInvariant()).Where(w => w.Length > 0)
            .Select(w => w switch { "upleg" => "upleg", "toebase" => "toe", _ => w })];
    }

    [GeneratedRegex(@"(?<=[a-z])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])|(?<=[A-Za-z])(?=[0-9])")]
    private static partial Regex Camel();

    [GeneratedRegex(@"[\s._:\-]+")]
    private static partial Regex Splitter();

    /// <summary>Пары «кость этого скелета ← кость того»: цепочки, которые есть у обоих, по доле длины.</summary>
    public Dictionary<int, int> PairsFrom(RigMap source)
    {
        var pairs = new Dictionary<int, int>();
        foreach (var (chain, mine) in chains)
        {
            if (!source.chains.TryGetValue(chain, out var theirs)) continue;
            for (int j = 0; j < mine.Length; j++)
                pairs[mine[j]] = theirs[mine.Length == 1 ? theirs.Length - 1 : (int)MathF.Round(j * (theirs.Length - 1f) / (mine.Length - 1))];
        }
        if (chains.TryGetValue("Spine", out var spine) && source.chains.TryGetValue("Spine", out var other)) pairs[spine[0]] = other[0];    // бёдра на бёдра
        return pairs;
    }
}
