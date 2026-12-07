using System.Reflection;
using Stride.Rendering;
using Stride.Shaders.Compiler;
using Stride.Shaders.Compilers;

namespace PG.Rendering;

/// <summary>
/// Добавляет исходники шейдеров во время работы. Шейдер с именем встроенного заменяет его.
/// У Stride для этого нет открытого пути, поэтому до менеджера исходников добираемся отражением;
/// при обновлении Stride проверить тестом test_light_does_not_burn_nearby_surface.
/// </summary>
public sealed class ShaderSources
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
    private readonly ShaderSourceManager? manager;

    public ShaderSources(EffectSystem effects)
    {
        object? compiler = effects.Compiler;
        for (int i = 0; i < 8 && compiler is not null and not EffectCompiler; i++)
            compiler = Get(compiler, "Compiler");
        if (compiler is EffectCompiler real)
        {
            var loader = typeof(EffectCompiler).GetMethod("GetFileShaderLoader", Any)?.Invoke(real, null);
            manager = loader is null ? null : Get(loader, "SourceManager") as ShaderSourceManager;
        }
        if (manager is null) Console.Error.WriteLine("PG: shader source manager not found, built-in shaders are used");
    }

    /// <summary>Подключить все .sdsl, вшитые в PG.Rendering.</summary>
    public void AddBuiltIn()
    {
        var home = typeof(ShaderSources).Assembly;
        foreach (var file in home.GetManifestResourceNames().Where(n => n.EndsWith(".sdsl", StringComparison.Ordinal)))
        {
            using var reader = new StreamReader(home.GetManifestResourceStream(file)!);
            Add(Path.GetFileNameWithoutExtension(file), reader.ReadToEnd());
        }
    }

    public void Add(string name, string source) => manager?.AddShaderSource(name, source, $"{name}.sdsl");

    private static object? Get(object from, string name)
    {
        for (var type = from.GetType(); type is not null; type = type.BaseType)
        {
            if (type.GetProperty(name, Any | BindingFlags.DeclaredOnly) is { } property) return property.GetValue(from);
            if (type.GetField(name, Any | BindingFlags.DeclaredOnly) is { } field) return field.GetValue(from);
        }
        return null;
    }
}
