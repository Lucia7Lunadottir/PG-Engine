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
            Registration = $"        code.AddComponent<{fullName}>(\"{name}\", static r =>\n        {{\n            var c = new {fullName}();\n{body}            return c;\n        }});\n";
        }

        public string Registration { get; }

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
                if (kind == "int") body += $"            c.{field.Name} = (int)r.Float(\"{field.Name}\", c.{field.Name});\n";
                else if (Readers.TryGetValue(kind, out var reader)) body += $"            c.{field.Name} = r.{reader}(\"{field.Name}\", c.{field.Name});\n";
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
