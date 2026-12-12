using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using PG.Generators;
using Xunit;

namespace PG.Game.Tests;

/// <summary>Ошибки в коде игры должны быть понятными, а правильный код — проходить без ошибок.</summary>
public class GeneratorTests
{
    /// <summary>Управление, как его пишет редактор (Library/GameInput.g.cs): кнопки — ButtonControl.</summary>
    private const string Buttons = "public struct GameInput : IGameInput<GameInput> { public ButtonControl Jump; public Vector2 Move; public static GameInput Read(InputActions a) => default; }\n";

    private const string Start = "using PG; using System.Numerics;\npublic struct A : IComponent { public float X; }\n";

    private static string[] Check(string code)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(p => MetadataReference.CreateFromFile(p));
        var compilation = CSharpCompilation.Create("g", [CSharpSyntaxTree.ParseText(Start + code)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        CSharpGeneratorDriver.Create(new GameCodeGenerator()).RunGeneratorsAndUpdateCompilation(compilation, out var result, out var found);
        return found.Concat(result.GetDiagnostics()).Where(d => d.Severity >= DiagnosticSeverity.Warning).Select(d => d.Id).Distinct().ToArray();
    }

    [Theory]
    [InlineData("public static class S { [System] public static void M(ref Transform t, in A a, in Time time) {} }")]
    [InlineData("namespace Game { public static class S { [System(Order = -2)] public static void M(in A a) {} [System] public static void M2() {} } }")]
    [InlineData("public static class S { [System] public static void M(ref A a) {} } public static class S2 { [System] public static void M(ref A a) {} }")]
    [InlineData("public struct B : IComponent { public int N; public bool F; public Vector3 V; private string hidden; }")]
    [InlineData("public partial struct B : IComponent { public float Speed = 2f; void Update(ref Transform t, in Time time) { t.Position.X += Speed * time.Delta; Speed = 3; } }")]
    [InlineData("namespace Game.Deep { public partial struct B : IComponent { public B() { } public int N = 1; public void Update() { N++; } } }")]
    [InlineData("public enum Mood { Calm, Angry } public partial struct B : IComponent { public string Name = \"x\"; public Mood Mood = Mood.Angry; public ObjectLink Target; [Header(\"a\")][Range(0, 1)][Tooltip(\"t\")] public float P = 1; [HideInInspector] public System.DateTime When; }")]
    [InlineData("public partial struct B : IComponent { public int N; void OnTriggerEnter(Contact c, ObjectLink me, ref Transform t, in Time time) { N++; if (c.Other.Has<A>()) me.Destroy(); } void OnCollisionExit() {} void Update(ObjectLink self) { Physics.Raycast(self.Position, Vector3.UnitX, out var hit, 5, self); } }")]
    [InlineData("public partial struct B : IComponent { public int N; void OnAnimationEvent(AnimationEvent e, ObjectLink me, ref Transform t) { if (e.Name == \"Step\") N++; } }")]
    [InlineData("public static class S { [System, Heavy] public static void M(ref A a) {} } public partial struct B : IComponent { public int N; [Heavy] void Update() { N++; } }")]
    [InlineData("public partial struct B : IComponent { public GameEvent OnOpen; public int N; public void Open() { N++; OnOpen.Invoke(); } public void Hit(float power, ObjectLink self) { N += (int)power; } public void Two(int a, int b) {} public void Same() {} public void Same(int a) {} private void Hidden() {} public void Name(string text) {} }")]
    [InlineData("public sealed class Hit : StateMachineBehaviour { [SerializeField] private float power = 1; public override void OnStateEnter(Animator animator, AnimatorStateInfo stateInfo, int layerIndex) { animator.SetFloat(\"x\", power); } }")]
    [InlineData("public partial struct B : IComponent { public int N; void Awake(ObjectLink self) { N = 1; } void OnEnable() {} void Start(ref Transform t, in Time time) { self_(); } void OnDisable() {} void OnDestroy(ObjectLink self) { self.StopAllCoroutines(); } static void self_() {} "
                + "void Update(ObjectLink self) { self.StartCoroutine(Go()); } static System.Collections.IEnumerator Go() { yield return new WaitForSeconds(1); yield return new WaitUntil(() => true); yield return null; } }")]
    [InlineData(Buttons + "public partial struct B : IComponent { public int N; void OnJump() { N++; } void OnJumpStarted(ObjectLink self) { } void OnJumpCanceled() { } public void Update() { } }")]
    [InlineData(Buttons + "namespace Game { public partial struct C : IComponent { public int N; void OnJump(ObjectLink self) { N++; } } }")]
    [InlineData("")]
    public void GoodCode(string code) => Assert.DoesNotContain(Check(code), id => id is not ("CS0169" or "CS8618" or "CS0649"));

    [Theory]
    [InlineData("PG001", "public class S { [System] public void M(ref A a) {} }")]
    [InlineData("PG001", "public static class S { [System] static void M(ref A a) {} }")]
    [InlineData("PG002", "public static class S { [System] public static void M(A a) {} }")]
    [InlineData("PG003", "public static class S { [System] public static void M(ref int a) {} }")]
    [InlineData("PG005", "public struct B : IComponent { public System.DateTime When; }")]
    [InlineData("PG008", "public partial struct B : IComponent { void Update(Contact c) {} }")]
    [InlineData("PG008", "public partial struct B : IComponent { void OnTriggerEnter(AnimationEvent e) {} }")]
    [InlineData("PG008", "public partial struct B : IComponent { void OnAnimationEvent(Contact c) {} }")]
    [InlineData("PG008", "public partial struct B : IComponent { void Start(Contact c) {} }")]
    [InlineData("PG007", "public struct B : IComponent { void OnTriggerEnter() {} }")]
    [InlineData("PG007", "public struct B : IComponent { void Update(ref Transform t) {} }")]
    [InlineData("PG002", "public partial struct B : IComponent { void Update(Transform t) {} }")]
    [InlineData("PG003", "public partial struct B : IComponent { void Update(ref int t) {} }")]
    [InlineData("PG006", "static class S { [System] public static void M(ref A a) {} }")]
    [InlineData("PG006", "struct B : IComponent { public float X; }")]
    [InlineData("PG007", Buttons + "public struct B : IComponent { void OnJump() {} }")]
    public void BadCode(string id, string code) => Assert.Contains(id, Check(code));

    /// <summary>
    /// Пример из docs/INPUT.md («Пример целиком») собирается как есть (её 12.12: «в документации нет реальной демонстрации,
    /// как использовать Input в коде»). Управление — как его напишет редактор по таблице из того же раздела.
    /// </summary>
    [Fact]
    public void InputExampleFromDocsBuilds()
    {
        var doc = File.ReadAllText(Path.Combine(Root(), "docs/INPUT.md"));
        var start = doc.IndexOf("```csharp", doc.IndexOf("<!-- input-example -->", StringComparison.Ordinal), StringComparison.Ordinal) + "```csharp".Length;
        var example = doc[start..doc.IndexOf("```", start, StringComparison.Ordinal)];
        const string usings = "global using PG; global using System.Numerics;\n";
        const string input = "public struct GameInput : IGameInput<GameInput> { public Vector2 Move; public Vector2 Look; public ButtonControl Jump; "
            + "public ButtonControl Interact; public ButtonControl Pause; public ButtonControl Back; public DeviceKind Device; public static GameInput Read(InputActions a) => default; }\n"
            + "public static class InputMaps { public const string Game = \"Game\"; public const string Menu = \"Menu\"; }\n";
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(p => MetadataReference.CreateFromFile(p));
        var compilation = CSharpCompilation.Create("g", [CSharpSyntaxTree.ParseText(usings + input + example)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        CSharpGeneratorDriver.Create(new GameCodeGenerator()).RunGeneratorsAndUpdateCompilation(compilation, out var result, out var found);
        var bad = found.Concat(result.GetDiagnostics()).Where(d => d.Severity == DiagnosticSeverity.Error || d.Id.StartsWith("PG", StringComparison.Ordinal));
        Assert.Empty(bad.Select(d => d.ToString()));
        Assert.Contains(result.SyntaxTrees, t => t.ToString().Contains("pgSelf.OnInteract(self)", StringComparison.Ordinal));   // кнопки стали событиями
    }

    private static string Root()
    {
        var here = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(here, "docs/INPUT.md"))) here = Path.GetDirectoryName(here)!;
        return here;
    }

    [Fact]
    public void TooManyComponents()
    {
        var structs = string.Concat(Enumerable.Range(0, 6).Select(i => $"public struct B{i} : IComponent {{}} "));
        var list = string.Join(", ", Enumerable.Range(0, 6).Select(i => $"in B{i} b{i}"));
        Assert.Contains("PG004", Check($"{structs} public static class S {{ [System] public static void M({list}) {{}} }}"));
    }
}
