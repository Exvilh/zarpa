using System.Runtime.InteropServices;

namespace Zarpa;

/// Cuánta memoria tiene el equipo y cuánta le queda. De ello depende cuánto se guarda abierto.
public static class Memory
{
    [StructLayout(LayoutKind.Sequential)]
    struct Status { public uint Length, Load; public ulong Total, Free, a, b, c, d, e; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Status s);

    /// Para probar en un equipo grande: --memoria=4 hace creer a Zarpa que hay 4 GB.
    public static double? Pretend;

    static Status Now() { var s = new Status { Length = (uint)Marshal.SizeOf<Status>() }; GlobalMemoryStatusEx(ref s); return s; }

    static readonly double TotalGb = Now().Total / 1073741824.0;

    public static int TotalMb => (int)((Pretend ?? TotalGb) * 1024);

    [StructLayout(LayoutKind.Sequential)]
    struct Counters { public uint Size, Faults; public nuint PeakSet, Set, a, b, c, d, Page, PeakPage, Private, PrivateSet; public ulong Shared; }
    [DllImport("kernel32.dll")] static extern bool K32GetProcessMemoryInfo(IntPtr process, ref Counters c, uint size);

    /// Lo mismo que enseña el Administrador de tareas: la memoria que es solo de Zarpa, sin contar lo que comparte con otros programas.
    public static int UsedMb(IEnumerable<int> engine)
    {
        long sum = 0;
        foreach (var id in engine.Append(Environment.ProcessId))
            try
            {
                using var p = System.Diagnostics.Process.GetProcessById(id);
                var c = new Counters { Size = (uint)Marshal.SizeOf<Counters>() };
                sum += K32GetProcessMemoryInfo(p.Handle, ref c, c.Size) ? (long)c.PrivateSet : p.PrivateMemorySize64; // los Windows antiguos no lo separan
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { } // acaba de cerrarse
        return (int)(sum / 1048576);
    }

    /// Hasta 8 GB: el sistema y dos o tres webs ya la llenan.
    public static bool Small => (Pretend ?? TotalGb) < 8.5;

    public static bool Saving => Store.S.SaveMemory ?? Small;

    /// Queda menos de un 12 %: Windows está a punto de tirar del disco y todo irá a tirones.
    public static bool Tight => Now().Load >= 88;
}
