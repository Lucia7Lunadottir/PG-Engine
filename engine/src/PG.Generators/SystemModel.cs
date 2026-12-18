using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace PG.Generators
{
    /// <summary>Система, описанная в коде игры, и класс, который её вызывает.</summary>
    internal sealed class SystemModel
    {
        private const int MaxComponents = 5;
        private const int HeavyChunk = 8;       // тяжёлой системе хватит стольких объектов на ядро
        private const string Animation = "animation", Life = "life", Gizmo = "gizmo", GizmoSelected = "gizmo selected";

        /// <summary>Методы компонента, которые зовёт движок -> чьё касание или событие; у Update его нет.</summary>
        public static readonly Dictionary<string, string> Calls = new Dictionary<string, string>
        {
            ["Update"] = "",
            ["OnTriggerEnter"] = "Enter, true", ["OnTriggerStay"] = "Stay, true", ["OnTriggerExit"] = "Exit, true",
            ["OnCollisionEnter"] = "Enter, false", ["OnCollisionStay"] = "Stay, false", ["OnCollisionExit"] = "Exit, false",
            ["OnAnimationEvent"] = Animation,
            ["Awake"] = Life, ["OnEnable"] = Life, ["Start"] = Life, ["OnDisable"] = Life, ["OnDestroy"] = Life,
            ["OnDrawGizmos"] = Gizmo,
            ["OnDrawGizmosSelected"] = GizmoSelected,
        };

        private SystemModel(string className, string source)
        {
            ClassName = className;
            Source = source;
        }

        public string ClassName { get; }
        public string Source { get; }

        /// <summary>owner — компонент, внутри которого лежит Update; у обычной системы его нет.</summary>
        public static SystemModel? From(IMethodSymbol method, ICollection<Diagnostic> problems, string? owner = null)
        {
            var where = method.Locations[0];
            if (owner is null && (!method.IsStatic || !method.ReturnsVoid || method.IsGenericMethod || method.DeclaredAccessibility != Accessibility.Public))
            {
                problems.Add(Diagnostic.Create(Problems.NotStatic, where, method.Name));
                return null;
            }
            if (owner is null && !ComponentModel.IsPublic(method.ContainingType))
            {
                problems.Add(Diagnostic.Create(Problems.Hidden, where, method.ContainingType.Name));
                return null;
            }

            var contact = owner is null ? "" : Calls[method.Name];
            bool isGizmo = contact == Gizmo || contact == GizmoSelected;
            bool onlySelected = contact == GizmoSelected;
            if (isGizmo) contact = "";                     // зовётся как Update: для всех объектов с компонентом (Selected — только выделенным)
            bool isEvent = contact.Length > 0, isAnimation = contact == Animation, isLife = contact == Life;
            var components = new List<string>();
            var arguments = new List<string>();
            if (owner is not null)
            {
                components.Add(owner);
                arguments.Add(isEvent ? $"ref self.GetComponent<{owner}>()" : "ref s0[i]");
            }
            foreach (var p in method.Parameters)
            {
                var kind = p.Type.ToDisplayString();
                if (kind == "PG.Contact" && (!isEvent || isAnimation || isLife) || kind == "PG.AnimationEvent" && !isAnimation)
                {
                    problems.Add(Diagnostic.Create(Problems.OnlyContact, p.Locations[0]));
                    return null;
                }
                if (kind is "PG.Contact" or "PG.ObjectLink" or "PG.AnimationEvent")
                {
                    if (p.RefKind == RefKind.Ref)
                    {
                        problems.Add(Diagnostic.Create(Problems.NoRef, p.Locations[0], p.Type.Name));
                        return null;
                    }
                    arguments.Add(kind == "PG.AnimationEvent" ? "new global::PG.AnimationEvent(e.Name)" : kind == "PG.Contact" ? "new global::PG.Contact(new global::PG.ObjectLink(e.Other), e.Point, e.Normal, e.Speed)"
                        : isEvent ? "new global::PG.ObjectLink(self)" : "new global::PG.ObjectLink(entities.EntityAt(i))");
                    continue;
                }
                bool isTime = p.Type.ToDisplayString() == "PG.Time", isInput = ComponentModel.IsInput(p.Type);
                if (!isTime && !isInput && !ComponentModel.IsComponent(p.Type))
                {
                    problems.Add(Diagnostic.Create(Problems.NotComponent, p.Locations[0], p.Type.Name));
                    return null;
                }
                if (p.RefKind != RefKind.Ref && p.RefKind != RefKind.In)
                {
                    problems.Add(Diagnostic.Create(Problems.NoRef, p.Locations[0], p.Type.Name));
                    return null;
                }
                var word = p.RefKind == RefKind.Ref ? "ref" : "in";
                if (isTime) arguments.Add("in world.Time");
                else if (isInput && p.RefKind == RefKind.Ref)
                {
                    problems.Add(Diagnostic.Create(Problems.NoRef, p.Locations[0], p.Type.Name));
                    return null;
                }
                else if (isInput)
                    arguments.Add($"in global::PG.InputValue<{p.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}>.Current");
                else
                {
                    var full_ = p.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                    arguments.Add(isEvent ? $"{word} self.GetComponent<{full_}>()" : $"{word} s{components.Count}[i]");
                    components.Add(full_);
                }
            }
            if (components.Count > MaxComponents)
            {
                problems.Add(Diagnostic.Create(Problems.TooMany, where, method.Name));
                return null;
            }
            // имя из полного имени метода: у разных классов бывают системы с одинаковым названием
            var full = method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
            var className = "System_" + new string(full.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
            return new SystemModel(className, Write(className, method, components, arguments, owner is not null, contact, isGizmo, onlySelected));
        }

        private static string Write(string className, IMethodSymbol method, List<string> components, List<string> arguments, bool isOwned, string contact, bool isGizmo = false, bool onlySelected = false)
        {
            var target = method.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + (isOwned ? ".Pg" : ".") + method.Name;
            var call = $"{target}({string.Join(", ", arguments)});";
            var order = method.GetAttributes().Where(IsSystem).SelectMany(a => a.NamedArguments).Where(a => a.Key == "Order").Select(a => a.Value.Value).FirstOrDefault() ?? 0;
            string body, kind = "";
            if (contact == Life)
            {
                // Awake, Start…: зовутся для объектов из world.Lives, когда те появились, включились или исчезают
                var missing = string.Concat(components.Select(c => $" || !self.HasComponent<{c}>()"));
                kind = $"    public global::PG.LifeKind Kind => global::PG.LifeKind.{method.Name};\n";
                body = "    private global::PG.World world = null!;\n    public void Start(global::PG.World w) => world = w;\n"
                     + "    public void Run()\n    {\n        var lives = world.Lives;\n        for (int n = 0; n < lives.Count; n++)\n        {\n"
                     + $"            var self = lives[n];\n            if (self.IsNull{missing}) continue;\n"
                     + $"            if (world.LivesFor is {{ }} only && only != typeof({components[0]})) continue;\n            {call}\n        }}\n    }}\n";
            }
            else if (contact.Length > 0)
            {
                var missing = string.Concat(components.Select(c => $" || !self.HasComponent<{c}>()"));
                body = "    private global::PG.World world = null!;\n    public void Start(global::PG.World w) => world = w;\n"
                     + "    public void Run()\n    {\n"
                     + (contact == Animation ? "        foreach (var e in world.AnimationEvents)\n" : "        if (world.Physics is not { } physics) return;\n"
                     + $"        foreach (var e in physics.Contacts(global::PG.ContactKind.{contact}))\n")
                     + $"        {{\n            var self = e.Self;\n"
                     + $"            if (self.IsNull{missing}) continue;\n            {call}\n        }}\n    }}\n";
            }
            else if (components.Count == 0)
            {
                body = $"    private global::PG.World world = null!;\n    public void Start(global::PG.World w) => world = w;\n    public void Run() => {call}\n";
            }
            else
            {
                var types = string.Join(", ", components);
                var names = string.Join(", ", components.Select((_, n) => $"c{n}"));
                var spans = string.Concat(components.Select((_, n) => $"            var s{n} = c{n}.Span;\n"));
                bool heavy = method.GetAttributes().Any(x => x.AttributeClass?.ToDisplayString() == "PG.HeavyAttribute");
                body = $"    private global::Friflo.Engine.ECS.QueryJob<{types}> job = null!;\n"
                     + "    public void Run() => job.RunParallel();\n"
                     + "    public void Start(global::PG.World world)\n    {\n"
                     + $"        job = world.Store.Query<{types}>().ForEach(({names}, entities) =>\n        {{\n{spans}"
                     + (onlySelected
                         ? $"            for (int i = 0; i < s0.Length; i++) if (world.IsSelected(entities.EntityAt(i))) {call}\n        }});\n"
                         : $"            for (int i = 0; i < s0.Length; i++) {call}\n        }});\n")
                     + (heavy ? $"        job.MinParallelChunkLength = {HeavyChunk};\n" : "") + "    }\n";
            }
            var face = kind.Length > 0 ? "ILifeSystem" : isGizmo ? "IGizmoSystem" : "ISystem";
            return $"internal sealed class {className} : global::PG.{face}\n{{\n"
                 + $"    public string Name => \"{method.ContainingType.Name}.{method.Name}\";\n    public int Order => {order};\n{kind}{body}}}\n";
        }

        /// <summary>Система кнопок-событий компонента (InputModel): как Update, только зовёт PgInput.</summary>
        public static SystemModel ForInput(INamedTypeSymbol type, string owner, string inputName)
        {
            var className = "Input_" + new string(owner.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
            var call = $"{owner}.PgInput(ref s0[i], in global::PG.InputValue<{inputName}>.Current, new global::PG.ObjectLink(entities.EntityAt(i)));";
            var body = $"    private global::Friflo.Engine.ECS.QueryJob<{owner}> job = null!;\n"
                     + "    public void Run() => job.RunParallel();\n"
                     + "    public void Start(global::PG.World world)\n    {\n"
                     + $"        job = world.Store.Query<{owner}>().ForEach((c0, entities) =>\n        {{\n            var s0 = c0.Span;\n"
                     + $"            for (int i = 0; i < s0.Length; i++) {call}\n        }});\n    }}\n";
            return new SystemModel(className, $"internal sealed class {className} : global::PG.ISystem\n{{\n"
                 + $"    public string Name => \"{type.Name}.Input\";\n    public int Order => 0;\n{body}}}\n");
        }

        public static bool IsSystem(AttributeData a) => a.AttributeClass?.ToDisplayString() == "PG.SystemAttribute";
    }
}
