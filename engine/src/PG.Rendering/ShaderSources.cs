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
    private readonly EffectCompiler? compiler;

    public ShaderSources(EffectSystem effects)
    {
        object? compiler = effects.Compiler;
        for (int i = 0; i < 8 && compiler is not null and not EffectCompiler; i++)
            compiler = Get(compiler, "Compiler");
        if (compiler is EffectCompiler real)
        {
            this.compiler = real;
            var loader = typeof(EffectCompiler).GetMethod("GetFileShaderLoader", Any)?.Invoke(real, null);
            manager = loader is null ? null : Get(loader, "SourceManager") as ShaderSourceManager;
        }
        if (manager is null)
            Console.Error.WriteLine("PG: shader source manager not found, built-in shaders are used");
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

    /// <summary>
    /// Собирается ли шейдер name сам по себе. null — да (или проверить нечем); иначе ошибки из его файла.
    /// Нужна для шейдеров кодом: ошибка в них ронял бы Stride посреди кадра.
    /// </summary>
    public string? Check(string name)
    {
        if (compiler is null) return null;
        var mixin = new Stride.Shaders.ShaderMixinSource { Name = name };
        mixin.Mixins.Add(new Stride.Shaders.ShaderClassSource(name));
        var parameters = new CompilerParameters();
        try
        {
            var log = compiler.Compile(mixin, parameters.EffectParameters, parameters, Stride.Core.Storage.ObjectId.FromBytes(System.Text.Encoding.UTF8.GetBytes(name))).WaitForResult().CompilationLog;
            var mine = log.Messages.Where(m => m.Type >= Stride.Core.Diagnostics.LogMessageType.Error && m.Text.Contains($"{name}.sdsl(", StringComparison.Ordinal)).Select(m => m.Text).ToList();
            return mine.Count == 0 ? null : string.Join("\n", mine);
        }
        catch (Exception e)              // сама проверка не должна ронять движок: не смогли — значит, не знаем
        {
            return e.Message.Contains($"{name}.sdsl(", StringComparison.Ordinal) ? e.Message : null;
        }
    }

    private static object? Get(object from, string name)
    {
        for (var type = from.GetType(); type is not null; type = type.BaseType)
        {
            if (type.GetProperty(name, Any | BindingFlags.DeclaredOnly) is { } property)
                return property.GetValue(from);
            if (type.GetField(name, Any | BindingFlags.DeclaredOnly) is { } field)
                return field.GetValue(from);
        }
        return null;
    }
}
