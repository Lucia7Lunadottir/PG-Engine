namespace PG.Import;

/// <summary>
/// Модель .fbx, .obj или .blend → .glb. Двоичный FBX и OBJ переводит свой код (<see cref="Fbx.FbxToGlb"/>,
/// <see cref="ObjModels.ObjToGlb"/>; её решение 16.12: без Blender) — сетки, материалы, кости, скин, анимации.
/// Blender (<see cref="Blender"/>) — только .blend (его внутренний формат), текстовый FBX и то, что свой код не прочёл.
/// .blend — всегда Blender: это его внутренний формат.
/// </summary>
public static class Models
{
    /// <summary>Чем переведена модель: own — своим кодом, blender — Blender, "" — не вышло.</summary>
    public static string Convert(string source, string target)
    {
        if (Path.GetExtension(source).Equals(".fbx", StringComparison.OrdinalIgnoreCase) && Fbx.FbxToGlb.CanConvert(source))
        {
            try
            {
                Fbx.FbxToGlb.Convert(source, target);
                return "own";
            }
            catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or InvalidOperationException)
            {
                Console.Error.WriteLine($"{source}: {e.Message} — пробую Blender");
            }
        }
        if (Path.GetExtension(source).Equals(".obj", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                ObjModels.ObjToGlb.Convert(source, target);
                return "own";
            }
            catch (Exception e) when (e is IOException or ArgumentException or InvalidOperationException)
            {
                Console.Error.WriteLine($"{source}: {e.Message} — пробую Blender");
            }
        }
        var made = Blender.ConvertTo(source, target);
        return made is null ? "" : "blender";
    }

    /// <summary>.glb рядом с моделью (как раньше у Blender): готовый новее исходника — берётся готовый. null — не вышло.</summary>
    public static string? ConvertNow(string source)
    {
        var target = Path.ChangeExtension(source, ".glb");
        if (File.Exists(target) && File.GetLastWriteTimeUtc(target) >= File.GetLastWriteTimeUtc(source)) return target;
        var draft = Path.Combine(Path.GetDirectoryName(source)!, $".{Path.GetFileNameWithoutExtension(source)}.new.glb");
        if (Convert(source, draft).Length == 0 || !File.Exists(draft)) return null;
        File.Move(draft, target, overwrite: true);
        return target;
    }
}
