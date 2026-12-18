using System.Numerics;
using PG.Core.Graphs;

namespace PG;

/// <summary>
/// Общие числа шейдеров, как Shader.SetGlobalFloat в Unity: один вызов — у всех материалов, в чьём Shader Graph
/// (или шейдере кодом) есть значение с этим именем.
/// <code>
/// Shader.SetGlobalFloat("Wind", 0.8f);                // вся трава и листва с числом «Wind» в графе
/// Shader.SetGlobalColor("SkyTint", Color.cyan);
/// </code>
/// Звать можно хоть каждый кадр: видеокарте уходит, только когда число поменялось.
/// Одно имя — либо общее, либо личное: Renderer.Set(obj, "Values.Wind", …) после общего перепишется им при следующей правке.
/// </summary>
public static class Shader
{
    public static void SetGlobalFloat(string name, float value) => ShaderGlobals.Set(name, new Vector3(value));

    public static void SetGlobalColor(string name, Color value) => ShaderGlobals.Set(name, value.RGB);

    public static void SetGlobalVector(string name, Vector3 value) => ShaderGlobals.Set(name, value);

    public static float GetGlobalFloat(string name) => ShaderGlobals.Get(name).X;

    public static Vector3 GetGlobalVector(string name) => ShaderGlobals.Get(name);
}
