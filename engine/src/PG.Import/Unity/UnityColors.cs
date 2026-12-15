using System.Text.Json.Nodes;

namespace PG.Import.Unity;

/// <summary>Цвета Unity {r, g, b, a} → наши «#rrggbb» так же, как их писал редактор (QColor: 16 бит, отдаёт 8).</summary>
public static class UnityColors
{
    public static int Byte(double v)
    {
        int wide = (int)(Math.Max(0, Math.Min(1, v)) * 65535 + .5);
        return (wide - (wide >> 8) + 0x80) >> 8;
    }

    public static string Hex(double r, double g, double b) => $"#{Byte(r):x2}{Byte(g):x2}{Byte(b):x2}";

    /// <summary>«#rrggbb» (прозрачность отбрасывается, каналы — в пределах 0…1).</summary>
    public static string Color(JsonNode? value)
    {
        var c = UnityYaml.Vector(value, "rgba", 1);
        return Hex(c[0], c[1], c[2]);
    }

    /// <summary>(«#rrggbb», прозрачность 0…1).</summary>
    public static (string Hex, double Alpha) Rgba(JsonNode? value)
    {
        var c = UnityYaml.Vector(value, "rgba", 1);
        return (Hex(c[0], c[1], c[2]), Math.Min(Math.Max(c[3], 0), 1));
    }
}
