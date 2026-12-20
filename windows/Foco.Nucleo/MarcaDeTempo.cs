using System.Runtime.InteropServices;

namespace Foco.Nucleo;

// A marca só vale na mesma inicialização do Windows. Nunca calcular o tempo
// desligado subtraindo relógios civis ou contadores de inicializações diferentes.
public sealed record MarcaDeTempo(Guid Inicializacao, long Milissegundos)
{
    [DllImport("ntdll.dll")]
    static extern int NtQuerySystemInformation(int tipo, out AmbienteBoot dados, int tamanho, out int usado);

    [StructLayout(LayoutKind.Sequential)]
    struct AmbienteBoot
    {
        public Guid Id;
        public int Firmware;
        public ulong Opcoes;
    }

    public static MarcaDeTempo? Capturar()
    {
        if (!OperatingSystem.IsWindows()) return null;
        const int SystemBootEnvironmentInformation = 90;
        if (NtQuerySystemInformation(SystemBootEnvironmentInformation, out var dados,
            Marshal.SizeOf<AmbienteBoot>(), out var usado) != 0 || usado < 16 || dados.Id == Guid.Empty) return null;
        return new(dados.Id, Environment.TickCount64);
    }

    public TimeSpan? Decorrido(MarcaDeTempo? atual) =>
        Inicializacao != Guid.Empty && atual?.Inicializacao == Inicializacao && Milissegundos >= 0 &&
        atual.Milissegundos >= Milissegundos && atual.Milissegundos <= TimeSpan.MaxValue.TotalMilliseconds
            ? TimeSpan.FromMilliseconds(atual.Milissegundos - Milissegundos) : null;
}
