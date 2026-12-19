using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace PG.Generators
{
    /// <summary>Компонент, описанный в коде игры.</summary>
    internal sealed class ComponentModel
    {
        private static readonly Dictionary<string, string> Readers = new Dictionary<string, string>
        {
            ["float"] = "Float", ["bool"] = "Bool", ["System.Numerics.Vector3"] = "Vector",
        };

        /// <summary>Массив в поле: тип элемента -> как прочитать Value одной строки списка.</summary>
        private static readonly Dictionary<string, string> Elements = new Dictionary<string, string>
        {
            ["float"] = "v.Float(\"Value\", 0)", ["int"] = "(int)v.Float(\"Value\", 0)", ["bool"] = "v.Bool(\"Value\", false)",
            ["string"] = "v.Text(\"Value\", \"\")", ["System.Numerics.Vector3"] = "v.Vector(\"Value\", default)",
            ["PG.ObjectLink"] = "new global::PG.ObjectLink(v.Text(\"Value\", \"\"))",
        };

        /// <summary>Что метод ждёт от события -> вид поля в редакторе и как его прочитать.</summary>
        private static readonly Dictionary<string, (string Kind, string Read)> Arguments = new Dictionary<string, (string, string)>
        {
            ["float"] = ("float", "a.Float"), ["int"] = ("int", "a.Int"), ["bool"] = ("bool", "a.Bool"), ["string"] = ("str", "a.Text"), ["PG.ObjectLink"] = ("entity", "a.Link"),
        };

        /// <summary>Открытые методы компонента, которые можно выбрать в событии. Параметр ObjectLink self — сам объект.</summary>
        /// <summary>Свои интерфейсы компонента (как IInteractable): ObjectLink.Implements и Send находят его по имени.</summary>
        private static string Interfaces(INamedTypeSymbol type, string fullName)
        {
            var result = "";
            foreach (var face in type.AllInterfaces)
            {
                var space = face.ContainingNamespace?.ToDisplayString() ?? "";
                if (space == "PG" || space.StartsWith("PG.", System.StringComparison.Ordinal) || space.StartsWith("System", System.StringComparison.Ordinal)
                    || space.StartsWith("Friflo", System.StringComparison.Ordinal)) continue;
                result += $"        code.AddInterface(\"{face.Name}\", \"{type.Name}\", static e => e.HasComponent<{fullName}>());\n";
            }
            return result;
        }

        private static string Calls(INamedTypeSymbol type, string fullName)
        {
            var result = "";
            foreach (var m in type.GetMembers().OfType<IMethodSymbol>())
            {
                if (m.IsStatic || !m.ReturnsVoid || m.IsGenericMethod || m.MethodKind != MethodKind.Ordinary || m.DeclaredAccessibility != Accessibility.Public || SystemModel.Calls.ContainsKey(m.Name))
                    continue;
                if (type.GetMembers(m.Name).Length > 1) continue;       // у двух одноимённых не понять, какой выбрали
                var (kind, words, fits) = ("", new List<string>(), true);
                foreach (var p in m.Parameters)
                {
                    var name = p.Type.ToDisplayString();
                    if (name == "PG.ObjectLink" && p.Name == "self")
                        words.Add("new global::PG.ObjectLink(e)");
                    else if (kind == "" && p.RefKind == RefKind.None && Arguments.TryGetValue(name, out var argument)) { kind = argument.Kind; words.Add(argument.Read); }
                    else if (kind == "" && p.RefKind == RefKind.None && p.Type is INamedTypeSymbol { IsGenericType: false } asset
                             && asset.AllInterfaces.Any(i => i.ToDisplayString() == "PG.IAssetLink"))
                    {
                        kind = "asset:" + asset.Name.Replace("Link", "");           // ассет: в событии — выбор файла (как Assets.KindOf)
                        words.Add($"new {asset.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}(a.Text)");
                    }
                    else fits = false;
                }
                if (fits)
                    result += $"        code.AddCall(\"{type.Name}\", \"{m.Name}\", \"{kind}\", static (e, a) => {{ if (e.HasComponent<{fullName}>()) e.GetComponent<{fullName}>().{m.Name}({string.Join(", ", words)}); }});\n";
            }
            return result;
        }

        private ComponentModel(string name, string fullName, string body, string calls)
        {
            // по маленькому классу на компонент: один метод на все тысячи компонентов компилируется очень долго
            var className = "Component_" + new string(fullName.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
            Registration = $"        code.AddComponent<{fullName}>(\"{name}\", {className}.Read);\n" + calls;
            Source = $"internal static class {className}\n{{\n    public static {fullName} Read(global::PG.Core.ComponentReader r)\n    {{\n"
                   + $"        var c = new {fullName}();\n{body}        return c;\n    }}\n}}\n";
        }

        public string Registration { get; }
        public string Source { get; }

        public static ComponentModel? From(INamedTypeSymbol type, ICollection<Diagnostic> problems)
        {
            if (!IsPublic(type))
            {
                problems.Add(Diagnostic.Create(Problems.Hidden, type.Locations[0], type.Name));
                return null;
            }
            var body = "";
            foreach (var field in type.GetMembers().OfType<IFieldSymbol>())
            {
                if (field.IsStatic || field.IsConst || field.IsReadOnly || field.DeclaredAccessibility != Accessibility.Public)
                    continue;
                var kind = field.Type.ToDisplayString();
                if (field.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "PG.HideInInspectorAttribute"))
                    continue;
                if (kind is "string" or "string?")
                    body += $"        c.{field.Name} = r.Text(\"{field.Name}\", c.{field.Name} ?? \"\");\n";
                else if (kind == "PG.ObjectLink")
                    body += $"        c.{field.Name} = new global::PG.ObjectLink(r.Text(\"{field.Name}\", \"\"));\n";
                else if (field.Type is IArrayTypeSymbol array && Elements.TryGetValue(array.ElementType.ToDisplayString(), out var element))
                    body += $"        c.{field.Name} = r.List(\"{field.Name}\", static v => {element});\n";
                else if (field.Type is IArrayTypeSymbol assets && assets.ElementType.AllInterfaces.Any(i => i.ToDisplayString() == "PG.IAssetLink"))     // PrefabLink[] и другие ассеты списком
                    body += $"        c.{field.Name} = r.List(\"{field.Name}\", static v => new {assets.ElementType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}(v.Text(\"Value\", \"\")));\n";
                else if (kind == "PG.GameEvent")
                    body += $"        c.{field.Name} = global::PG.GameEvent.Read(r.Json(\"{field.Name}\"));\n";
                else if (field.Type.AllInterfaces.Any(i => i.ToDisplayString() == "PG.IAssetLink"))      // любой ассет: путь к файлу
                    body += $"        c.{field.Name} = new {field.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}(r.Text(\"{field.Name}\", \"\"));\n";
                else if (field.Type.TypeKind == TypeKind.Enum)
                {
                    var type_ = field.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                    body += $"        if (global::System.Enum.TryParse<{type_}>(r.Text(\"{field.Name}\", \"\"), out var v_{field.Name})) c.{field.Name} = v_{field.Name};\n";
                }
                else if (kind == "PG.Color")
                    body += $"        c.{field.Name} = new global::PG.Color(r.Color(\"{field.Name}\", c.{field.Name}.RGB), c.{field.Name}.a);\n";
                else if (kind == "int")
                    body += $"        c.{field.Name} = (int)r.Float(\"{field.Name}\", c.{field.Name});\n";
                else if (Readers.TryGetValue(kind, out var reader))
                    body += $"        c.{field.Name} = r.{reader}(\"{field.Name}\", c.{field.Name});\n";
                else problems.Add(Diagnostic.Create(Problems.BadField, field.Locations[0], field.Name));
            }
            var full = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            return new ComponentModel(type.Name, full, body, Calls(type, full) + Interfaces(type, full));
        }

        public static bool IsComponent(ITypeSymbol type) =>
            type.TypeKind == TypeKind.Struct
            && type.AllInterfaces.Any(i => i.ToDisplayString() == "PG.IComponent");

        /// <summary>Управление игры: struct, который написал редактор.</summary>
        public static bool IsInput(ITypeSymbol type) =>
            type.TypeKind == TypeKind.Struct
            && type.AllInterfaces.Any(i => i.OriginalDefinition.ToDisplayString() == "PG.IGameInput<TSelf>");

        public static bool IsPublic(INamedTypeSymbol? type)
        {
            for (; type != null; type = type.ContainingType)
                if (type.DeclaredAccessibility != Accessibility.Public) return false;
            return true;
        }
    }
}
