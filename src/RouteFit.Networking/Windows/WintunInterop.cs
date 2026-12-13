using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace RouteFit.Networking.Windows;

/// <summary>
/// Minimal Wintun interop. Wintun is the WireGuard project's userspace TUN
/// driver for Windows; the official <c>wintun.dll</c> (signed by WireGuard LLC)
/// is shipped beside the service. We do not reimplement the driver, we load it.
/// All members are Windows-only; callers guard on <see cref="IsSupported"/>.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WintunInterop
{
    private const string Dll = "wintun.dll";

    public const uint WintunRingCapacity = 0x400000;

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, SetLastError = true)]
    internal static extern IntPtr WintunCreateAdapter(
        [MarshalAs(UnmanagedType.LPWStr)] string name,
        [MarshalAs(UnmanagedType.LPWStr)] string tunnelType,
        IntPtr requestedGuid);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, SetLastError = true)]
    internal static extern void WintunCloseAdapter(IntPtr adapter);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, SetLastError = true)]
    internal static extern IntPtr WintunStartSession(IntPtr adapter, uint capacity);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, SetLastError = true)]
    internal static extern void WintunEndSession(IntPtr adapter);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, SetLastError = true)]
    internal static extern IntPtr WintunGetReadWaitEvent(IntPtr adapter);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, SetLastError = true)]
    internal static extern IntPtr WintunReceivePacket(IntPtr adapter, out uint packetSize);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, SetLastError = true)]
    internal static extern void WintunReleaseReceivePacket(IntPtr session, IntPtr packet);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, SetLastError = true)]
    internal static extern IntPtr WintunAllocateSendPacket(IntPtr adapter, uint packetSize);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, SetLastError = true)]
    internal static extern void WintunSendPacket(IntPtr adapter, IntPtr packet);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, SetLastError = true)]
    internal static extern void WintunGetAdapterLuid(IntPtr adapter, out ulong luid);

    public static bool IsSupported => OperatingSystem.IsWindows();
}
