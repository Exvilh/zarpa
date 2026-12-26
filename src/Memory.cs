using System.Runtime.InteropServices;

namespace Candil;

/// Cuánta memoria tiene el equipo y cuánta le queda. De ello depende cuánto se guarda abierto.
public static class Memory
{
    [StructLayout(LayoutKind.Sequential)]
    struct Status { public uint Length, Load; public ulong Total, Free, a, b, c, d, e; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Status s);

    /// Para probar en un equipo grande: --memoria=4 hace creer a Candil que hay 4 GB.
    public static double? Pretend;

    static Status Now() { var s = new Status { Length = (uint)Marshal.SizeOf<Status>() }; GlobalMemoryStatusEx(ref s); return s; }

    static readonly double TotalGb = Now().Total / 1073741824.0;

    /// Hasta 8 GB: el sistema y dos o tres webs ya la llenan.
    public static bool Small => (Pretend ?? TotalGb) < 8.5;

    public static bool Saving => Store.S.SaveMemory ?? Small;

    /// Queda menos de un 12 %: Windows está a punto de tirar del disco y todo irá a tirones.
    public static bool Tight => Now().Load >= 88;
}
