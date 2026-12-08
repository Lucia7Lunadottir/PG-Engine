using System.Numerics;
using System.Runtime.InteropServices;

namespace PG.Core.Baking;

/// <summary>Запечённый свет на диске: .pglight.</summary>
public static class ProbeFile
{
    private const uint Mark = 0x314C4750;       // PGL1
    public const int Most = 1 << 20;

    public static void Write(string path, ProbeGrid grid, Probe[] probes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var draft = path + ".new";              // сбой на полпути не испортит прежний файл
        using (var to = new BinaryWriter(File.Create(draft)))
        {
            to.Write(Mark);
            foreach (float f in (float[])[grid.Start.X, grid.Start.Y, grid.Start.Z, grid.Step]) to.Write(f);
            foreach (int n in (int[])[grid.X, grid.Y, grid.Z]) to.Write(n);
            to.Write(MemoryMarshal.AsBytes(probes.AsSpan()));
        }
        File.Move(draft, path, overwrite: true);
    }

    /// <summary>null — файла нет или он испорчен.</summary>
    public static (ProbeGrid Grid, Probe[] Probes)? Read(string path)
    {
        try
        {
            using var from = new BinaryReader(GameFiles.OpenRead(path));
            if (from.ReadUInt32() != Mark) return null;
            var start = new Vector3(from.ReadSingle(), from.ReadSingle(), from.ReadSingle());
            float step = from.ReadSingle();
            int x = from.ReadInt32(), y = from.ReadInt32(), z = from.ReadInt32();
            if (x < 2 || y < 2 || z < 2 || (long)x * y * z > Most || !(step > 0)) return null;
            var probes = new Probe[x * y * z];
            from.BaseStream.ReadExactly(MemoryMarshal.AsBytes(probes.AsSpan()));
            return (new ProbeGrid(start, x, y, z, step), probes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
