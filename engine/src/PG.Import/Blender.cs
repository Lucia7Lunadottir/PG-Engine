using System.Diagnostics;

namespace PG.Import;

/// <summary>
/// Модель .fbx, .obj или .blend → .glb через установленный Blender, без окна и сразу (для перевода сцен Unity).
/// Готовый .glb кладётся рядом; если он новее исходника — берётся готовый. Python-предшественник: engine/blender.py (convert_now).
/// </summary>
public static class Blender
{
    private const string Script = """
        import bpy, sys
        source, target = sys.argv[sys.argv.index("--") + 1:]
        if not source.lower().endswith(".blend"):
            bpy.ops.wm.read_factory_settings(use_empty=True)
            if source.lower().endswith(".fbx"):
                if "fbx_import" in dir(bpy.ops.wm):
                    bpy.ops.wm.fbx_import(filepath=source)
                else:
                    bpy.ops.import_scene.fbx(filepath=source)
            else:
                bpy.ops.wm.obj_import(filepath=source)
        bpy.ops.export_scene.gltf(filepath=target, export_format="GLB", export_apply=True)
        """;

    /// <summary>Где Blender; null — не установлен.</summary>
    public static string? Program() =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Select(dir => Path.Combine(dir, OperatingSystem.IsWindows() ? "blender.exe" : "blender")).FirstOrDefault(File.Exists);

    /// <summary>Перевести в target через Blender; target или null — Blender нет или не вышло.</summary>
    public static string? ConvertTo(string source, string target, int timeoutSeconds = 600)
    {
        var draft = target;
        if (Program() is not { } program) return null;
        var start = new ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        // --disable-autoexec: чужой .blend не запустит свои скрипты; .blend открывается сам, остальное импортируется
        string[] opened = Path.GetExtension(source).Equals(".blend", StringComparison.OrdinalIgnoreCase) ? [source] : [];
        string[] arguments = ["--background", "--disable-autoexec", .. opened, "--python-exit-code", "1", "--python-expr", Script, "--", source, draft];
        foreach (var a in arguments) start.ArgumentList.Add(a);
        try
        {
            using var process = System.Diagnostics.Process.Start(start)!;
            process.StandardOutput.ReadToEndAsync();
            process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(timeoutSeconds * 1000))
            {
                process.Kill(true);
                return null;
            }
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
        return File.Exists(draft) ? target : null;
    }
}
