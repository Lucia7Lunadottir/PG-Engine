namespace PG.Simulation;

/// <summary>Ключ собранной игры. Лежит в библиотеке на C: в коде на C# его прочитал бы кто угодно.</summary>
public static unsafe class GameLock
{
    /// <summary>null — сборка без защиты.</summary>
    public static byte[]? Key()
    {
        var key = new byte[PG.Core.ChaCha.KeySize];
        fixed (byte* at = key) return Native.pg_lock(at) != 0 ? key : null;
    }
}
