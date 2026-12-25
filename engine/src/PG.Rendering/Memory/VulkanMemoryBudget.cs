using System.Runtime.InteropServices;
using System.Text;

namespace PG.Rendering.Memory;

/// <summary>
/// Сколько видеопамяти свободно — по расширению Vulkan VK_EXT_memory_budget. Свой маленький экземпляр Vulkan только
/// для этого вопроса: устройство не создаёт, памяти не берёт, Stride не трогает. Видеокарту ищет по имени, как её назвал Stride.
/// Работает и когда игра идёт через Direct3D: Vulkan есть у любого нынешнего драйвера. Нет Vulkan или расширения — Free всегда null.
/// </summary>
internal sealed unsafe class VulkanMemoryBudget : IDisposable
{
    private const int StructureTypeApplicationInfo = 0;
    private const int StructureTypeInstanceCreateInfo = 1;
    private const int StructureTypeMemoryProperties2 = 1000059006;
    private const int StructureTypeMemoryBudget = 1000237000;
    private const uint ApiVersion11 = (1u << 22) | (1u << 12);
    private const uint HeapDeviceLocal = 1;
    private const int MaxHeaps = 16;
    private const string BudgetExtension = "VK_EXT_memory_budget";

    private readonly IntPtr library;
    private readonly IntPtr instance;
    private readonly IntPtr device;
    private readonly int heap = -1;
    private readonly delegate* unmanaged<IntPtr, void*, void> readMemory;
    private readonly delegate* unmanaged<IntPtr, void*, void> destroyInstance;

    /// <summary>adapterName — имя видеокарты из Stride (GraphicsDevice.Adapter.Description).</summary>
    public VulkanMemoryBudget(string adapterName)
    {
        if (!TryLoad(out library)) return;
        var create = (delegate* unmanaged<void*, void*, IntPtr*, int>)Export("vkCreateInstance");
        destroyInstance = (delegate* unmanaged<IntPtr, void*, void>)Export("vkDestroyInstance");
        readMemory = (delegate* unmanaged<IntPtr, void*, void>)Export("vkGetPhysicalDeviceMemoryProperties2");
        if (create is null || destroyInstance is null || readMemory is null) return;
        instance = CreateInstance(create);
        if (instance == IntPtr.Zero) return;
        device = FindDevice(adapterName);
        if (device == IntPtr.Zero) return;
        heap = BiggestLocalHeap();
    }

    /// <summary>Есть ли ответ: Vulkan, видеокарта и расширение нашлись.</summary>
    public bool Works => heap >= 0;

    /// <summary>Сколько байт ещё можно взять на видеокарте: бюджет кучи минус занятое этой программой.</summary>
    public long? Free()
    {
        if (!Works) return null;
        var budget = stackalloc byte[272];
        new Span<byte>(budget, 272).Clear();
        *(int*)budget = StructureTypeMemoryBudget;
        var properties = stackalloc byte[536];
        new Span<byte>(properties, 536).Clear();
        *(int*)properties = StructureTypeMemoryProperties2;
        *(IntPtr*)(properties + 8) = (IntPtr)budget;
        readMemory(device, properties);
        long allowed = (long)((ulong*)(budget + 16))[heap];
        long used = (long)((ulong*)(budget + 144))[heap];
        return Math.Max(0, allowed - used);
    }

    public void Dispose()
    {
        if (instance != IntPtr.Zero) destroyInstance(instance, null);
        if (library != IntPtr.Zero) NativeLibrary.Free(library);
    }

    private static bool TryLoad(out IntPtr handle)
    {
        foreach (var name in (string[])["libvulkan.so.1", "vulkan-1.dll", "libvulkan.dylib"])
            if (NativeLibrary.TryLoad(name, out handle)) return true;
        handle = IntPtr.Zero;
        return false;
    }

    private IntPtr Export(string name) => NativeLibrary.TryGetExport(library, name, out var found) ? found : IntPtr.Zero;

    private static IntPtr CreateInstance(delegate* unmanaged<void*, void*, IntPtr*, int> create)
    {
        var title = Marshal.StringToHGlobalAnsi("PG Engine memory budget");
        try
        {
            var application = stackalloc byte[48];
            new Span<byte>(application, 48).Clear();
            *(int*)application = StructureTypeApplicationInfo;
            *(IntPtr*)(application + 16) = title;
            *(uint*)(application + 44) = ApiVersion11;
            var info = stackalloc byte[64];
            new Span<byte>(info, 64).Clear();
            *(int*)info = StructureTypeInstanceCreateInfo;
            *(IntPtr*)(info + 24) = (IntPtr)application;
            IntPtr made;
            int result = create(info, null, &made);
            return result == 0 ? made : IntPtr.Zero;
        }
        finally
        {
            Marshal.FreeHGlobal(title);
        }
    }

    /// <summary>Видеокарта с тем же именем, что у Stride, и с расширением бюджета. Имя не совпало ни с одной, а карта одна — она.</summary>
    private IntPtr FindDevice(string adapterName)
    {
        var enumerate = (delegate* unmanaged<IntPtr, uint*, IntPtr*, int>)Export("vkEnumeratePhysicalDevices");
        if (enumerate is null) return IntPtr.Zero;
        uint count = 0;
        if (enumerate(instance, &count, null) != 0 || count == 0) return IntPtr.Zero;
        var devices = new IntPtr[count];
        fixed (IntPtr* list = devices)
            if (enumerate(instance, &count, list) != 0) return IntPtr.Zero;
        var named = devices.Where(found => adapterName.Contains(NameOf(found), StringComparison.OrdinalIgnoreCase)).ToArray();
        var chosen = named.Length > 0 ? named[0] : devices.Length == 1 ? devices[0] : IntPtr.Zero;
        return chosen != IntPtr.Zero && HasBudget(chosen) ? chosen : IntPtr.Zero;
    }

    private string NameOf(IntPtr physical)
    {
        var read = (delegate* unmanaged<IntPtr, byte*, void>)Export("vkGetPhysicalDeviceProperties");
        if (read is null) return "\0";
        var properties = stackalloc byte[1024];
        read(physical, properties);
        var name = Marshal.PtrToStringAnsi((IntPtr)(properties + 20));
        return string.IsNullOrEmpty(name) ? "\0" : name;
    }

    private bool HasBudget(IntPtr physical)
    {
        var enumerate = (delegate* unmanaged<IntPtr, byte*, uint*, byte*, int>)Export("vkEnumerateDeviceExtensionProperties");
        if (enumerate is null) return false;
        uint count = 0;
        if (enumerate(physical, null, &count, null) != 0 || count == 0) return false;
        const int Size = 260;
        var all = new byte[count * Size];
        fixed (byte* list = all)
            if (enumerate(physical, null, &count, list) != 0) return false;
        for (int index = 0; index < count; index++)
        {
            var record = all.AsSpan(index * Size, 256);
            int end = record.IndexOf((byte)0);
            var name = Encoding.ASCII.GetString(end < 0 ? record : record[..end]);
            if (name == BudgetExtension) return true;
        }
        return false;
    }

    /// <summary>Самая большая куча в памяти видеокарты: в ней лежат картинки и буферы.</summary>
    private int BiggestLocalHeap()
    {
        var properties = stackalloc byte[536];
        new Span<byte>(properties, 536).Clear();
        *(int*)properties = StructureTypeMemoryProperties2;
        readMemory(device, properties);
        uint count = Math.Min(*(uint*)(properties + 276), MaxHeaps);
        int biggest = -1;
        ulong biggestSize = 0;
        for (int index = 0; index < count; index++)
        {
            var place = properties + 280 + index * 16;
            ulong size = *(ulong*)place;
            uint flags = *(uint*)(place + 8);
            bool local = (flags & HeapDeviceLocal) != 0;
            if (!local || size <= biggestSize) continue;
            (biggest, biggestSize) = (index, size);
        }
        return biggest;
    }
}
