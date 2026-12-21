using System.Runtime.InteropServices;

namespace Clipr;

/// <summary>
/// Where each screen really is for the GPU capture. Windows' screen order (Settings) is not always the
/// DXGI order, and on laptops or PCs with two graphics chips a screen can hang off the second one:
/// ddagrab then needs that adapter and that output number, or it films the wrong screen / fails.
/// </summary>
public static class Displays
{
    public sealed record Output(int Adapter, int Index, string DeviceName, int X, int Y, int Width, int Height, string AdapterName);

    public static List<Output> List()
    {
        var list = new List<Output>();
        try
        {
            if (CreateDXGIFactory1(typeof(IDXGIFactory1).GUID, out var factory) != 0) return list;
            for (int a = 0; a < 8; a++)
            {
                if (factory.EnumAdapters1(a, out var adapter) != 0) break;
                try
                {
                    adapter.GetDesc1(out var ad);
                    if ((ad.Flags & 2) != 0) continue; // software adapter (Microsoft Basic Render)
                    for (int o = 0; o < 16; o++)
                    {
                        if (adapter.EnumOutputs(o, out var output) != 0) break;
                        try
                        {
                            output.GetDesc(out var od);
                            if (od.AttachedToDesktop)
                                list.Add(new Output(a, o, od.DeviceName, od.Left, od.Top, od.Right - od.Left, od.Bottom - od.Top, ad.Description));
                        }
                        finally { Marshal.ReleaseComObject(output); }
                    }
                }
                finally { Marshal.ReleaseComObject(adapter); }
            }
            Marshal.ReleaseComObject(factory);
        }
        catch (Exception ex) { Log.Write("Displays: " + ex.Message); }
        return list;
    }

    /// <summary>The GPU output of the screen picked in Settings (index in Windows' screen list).</summary>
    public static Output? Locate(int monitorIndex)
    {
        var screens = System.Windows.Forms.Screen.AllScreens;
        var screen = monitorIndex >= 0 && monitorIndex < screens.Length ? screens[monitorIndex] : System.Windows.Forms.Screen.PrimaryScreen;
        var outputs = List();
        if (screen == null || outputs.Count == 0) return null;
        return outputs.FirstOrDefault(o => string.Equals(o.DeviceName.TrimEnd('\0'), screen.DeviceName.TrimEnd('\0'), StringComparison.OrdinalIgnoreCase))
               ?? (monitorIndex < outputs.Count ? outputs[monitorIndex] : outputs[0]);
    }

    public static void LogAll()
    {
        foreach (var o in List())
            Log.Write($"Écran {o.DeviceName.TrimEnd('\0')} : {o.Width}x{o.Height} à ({o.X},{o.Y}), carte {o.Adapter} « {o.AdapterName.TrimEnd('\0')} », sortie {o.Index}");
    }

    // ---------------- DXGI ----------------

    [DllImport("dxgi.dll")]
    private static extern int CreateDXGIFactory1([MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IDXGIFactory1 factory);

    [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIFactory1
    {
        // IDXGIObject
        void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
        // IDXGIFactory
        void EnumAdapters(); void MakeWindowAssociation(); void GetWindowAssociation(); void CreateSwapChain(); void CreateSoftwareAdapter();
        // IDXGIFactory1
        [PreserveSig] int EnumAdapters1(int index, out IDXGIAdapter1 adapter);
        [PreserveSig] bool IsCurrent();
    }

    [ComImport, Guid("29038f61-3839-4626-91fd-086879011a05"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIAdapter1
    {
        void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
        // IDXGIAdapter
        [PreserveSig] int EnumOutputs(int index, out IDXGIOutput output);
        void GetDesc();
        void CheckInterfaceSupport();
        // IDXGIAdapter1
        [PreserveSig] int GetDesc1(out ADAPTER_DESC1 desc);
    }

    [ComImport, Guid("ae02eedb-c735-4690-8d52-5a8dc20213aa"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIOutput
    {
        void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
        [PreserveSig] int GetDesc(out OUTPUT_DESC desc);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ADAPTER_DESC1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint VendorId, DeviceId, SubSysId, Revision;
        public UIntPtr DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
        public uint LuidLow; public int LuidHigh;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OUTPUT_DESC
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        public int Left, Top, Right, Bottom;
        [MarshalAs(UnmanagedType.Bool)] public bool AttachedToDesktop;
        public int Rotation;
        public IntPtr Monitor;
    }
}
