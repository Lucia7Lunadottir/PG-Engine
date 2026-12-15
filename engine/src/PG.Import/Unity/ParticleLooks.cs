using System.Text.Json.Nodes;

namespace PG.Import.Unity;

/// <summary>
/// Материал частиц: картинка, цвет, как накладывается. Картинка копируется в проект (Textures/Particles); картинка без
/// прозрачности, которую Unity вырезала шейдером, получает прозрачность по яркости. Python-предшественник: unity_prefab.Look.
/// </summary>
public sealed class ParticleLooks(UnityFiles files, string project, ISet<string> lost)
{
    private static readonly string[] Plain = [".png", ".jpg", ".jpeg", ".tga", ".bmp"];
    private readonly Dictionary<string, ParticleLook> known = [];

    public ISet<string> Lost => lost;

    public ParticleLook Of(JsonObject renderer)
    {
        var guid = renderer["m_Materials"] is JsonArray { Count: > 0 } materials ? UnityYaml.Link(materials[0]).Guid : "";
        if (!known.TryGetValue(guid, out var look)) known[guid] = look = Read(guid);
        return look;
    }

    private ParticleLook Read(string guid)
    {
        if (guid.Length == 0 || files.Find(guid) is not { } path) return ParticleLook.Plain;
        Dictionary<string, UnityYaml.Document> documents;
        try
        {
            documents = UnityYaml.Documents(File.ReadAllText(path), "21");
        }
        catch (IOException)
        {
            return ParticleLook.Plain;
        }
        if (documents.Count == 0 || documents.Values.First().Body is not JsonObject raw) return ParticleLook.Plain;
        var props = raw["m_SavedProperties"] as JsonObject ?? [];
        JsonObject Table(string name)
        {
            var result = new JsonObject();
            foreach (var item in (props[name] as JsonArray ?? []).OfType<JsonObject>())
                foreach (var (k, v) in item) result[k] = v?.DeepClone();
            return result;
        }
        var (pictures, floats, tints) = (Table("m_TexEnvs"), Table("m_Floats"), Table("m_Colors"));
        string[] names = ["_BaseMap", "_MainTex", "_MainTexture", "_BaseColorMap", "_Texture", .. pictures.Select(p => p.Key)];
        var texture = names.Select(n => pictures[n] is JsonObject slot ? UnityYaml.Link(slot["m_Texture"]).Guid : "").FirstOrDefault(g => g.Length > 0) ?? "";
        var tint = new[] { "_BaseColor", "_TintColor", "_Color" }.Where(n => tints[n] is not null).Select(n => UnityYaml.Vector(tints[n], "rgba", 1)).FirstOrDefault() ?? [1, 1, 1, 1];
        var source = texture.Length > 0 ? files.Find(texture) : null;
        bool solid = source is not null && !Pictures.Transparent(source);
        bool add = floats["_DstBlend"] is not null || floats["_Blend"] is not null
            ? UnityYaml.Number(floats["_DstBlend"], 10) == 1 || UnityYaml.Number(floats["_Blend"]) == 2
            : solid || Path.GetFileNameWithoutExtension(path).Contains("add", StringComparison.OrdinalIgnoreCase);   // картинка на чёрном — значит, светится
        double[] color = tint[..3].Max() > 1 ? tint[..3] : [.. tint[..3].Select(UnityParticles.Linear)];
        return new ParticleLook(Bring(source, solid && !add), add, [.. color, tint[3]]);
    }

    /// <summary>Копия картинки в проекте. cut — чёрное сделать прозрачным: такие картинки Unity вырезала шейдером.</summary>
    private string Bring(string? path, bool cut)
    {
        if (path is null) return "";
        var home = Path.Combine(project, "Textures", "Particles");
        bool plain = Plain.Contains(Path.GetExtension(path).ToLowerInvariant()) && !cut;
        var name = plain ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path) + (cut ? " cut.png" : ".png");
        var target = Path.Combine(home, name);
        try
        {
            Directory.CreateDirectory(home);
            if (!File.Exists(target))
            {
                if (plain) File.Copy(path, target);
                else if (Pictures.Read(path) is { } picture) Pictures.WritePng(target, cut ? Pictures.CutBlack(picture) : picture);
                else
                {
                    lost.Add(Path.GetFileName(path));
                    return "";
                }
            }
        }
        catch (IOException)
        {
            lost.Add(Path.GetFileName(path));
            return "";
        }
        return "Textures/Particles/" + name;
    }
}
