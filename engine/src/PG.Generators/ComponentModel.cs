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

        private ComponentModel(string name, string fullName, string body)
        {
            // по маленькому классу на компонент: один метод на все тысячи компонентов компилируется очень долго
            var className = "Component_" + new string(fullName.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
            Registration = $"        code.AddComponent<{fullName}>(\"{name}\", {className}.Read);\n";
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
                if (field.IsStatic || field.IsConst || field.IsReadOnly || field.DeclaredAccessibility != Accessibility.Public) continue;
                var kind = field.Type.ToDisplayString();
                if (field.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "PG.HideInInspectorAttribute")) continue;
                if (kind is "string" or "string?") body += $"        c.{field.Name} = r.Text(\"{field.Name}\", c.{field.Name} ?? \"\");\n";
                else if (kind == "PG.ObjectLink") body += $"        c.{field.Name} = new global::PG.ObjectLink(r.Text(\"{field.Name}\", \"\"));\n";
                else if (kind.StartsWith("PG.DataLink<", System.StringComparison.Ordinal))
                    body += $"        c.{field.Name} = new {field.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}(r.Text(\"{field.Name}\", \"\"));\n";
                else if (kind == "PG.PrefabLink") body += $"        c.{field.Name} = new global::PG.PrefabLink(r.Text(\"{field.Name}\", \"\"));\n";
                else if (field.Type.TypeKind == TypeKind.Enum)
                {
                    var type_ = field.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                    body += $"        if (global::System.Enum.TryParse<{type_}>(r.Text(\"{field.Name}\", \"\"), out var v_{field.Name})) c.{field.Name} = v_{field.Name};\n";
                }
                else if (kind == "int") body += $"        c.{field.Name} = (int)r.Float(\"{field.Name}\", c.{field.Name});\n";
                else if (Readers.TryGetValue(kind, out var reader)) body += $"        c.{field.Name} = r.{reader}(\"{field.Name}\", c.{field.Name});\n";
                else problems.Add(Diagnostic.Create(Problems.BadField, field.Locations[0], field.Name));
            }
            return new ComponentModel(type.Name, type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), body);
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
