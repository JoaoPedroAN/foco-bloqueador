using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Foco.Servico;

public sealed partial class SistemaProcessosWindows
{
    // O nome deve vir da própria cadeia que o Windows validou, não dos metadados
    // de versão, nem de uma segunda leitura do caminho depois da validação.
    internal static bool TelegramAssinado(string caminho)
    {
        if (!OperatingSystem.IsWindows() || !Path.IsPathFullyQualified(caminho)
            || !string.Equals(Path.GetFileName(caminho), "Telegram.exe", StringComparison.OrdinalIgnoreCase))
            return false;
        try
        {
            using var arquivo = File.OpenRead(caminho);
            var info = new ArquivoConfianca
            {
                Tamanho = Marshal.SizeOf<ArquivoConfianca>(),
                Arquivo = arquivo.SafeFileHandle.DangerousGetHandle(),
                Caminho = Marshal.StringToCoTaskMemUni(caminho)
            };
            var dados = new DadosConfianca
            {
                Tamanho = Marshal.SizeOf<DadosConfianca>(), Interface = 2, Tipo = 1,
                Entrada = Marshal.AllocHGlobal(info.Tamanho), Acao = 1,
                Opcoes = 0x1000 // WTD_CACHE_ONLY_URL_RETRIEVAL: não consultar a rede
            };
            var politica = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
            try
            {
                Marshal.StructureToPtr(info, dados.Entrada, false);
                if (WinVerifyTrust(-1, ref politica, ref dados) != 0 || dados.Estado == 0) return false;
                var provedor = WTHelperProvDataFromStateData(dados.Estado);
                if (provedor == 0) return false;
                var autor = WTHelperGetProvSignerFromChain(provedor, 0, false, 0);
                if (autor == 0) return false;
                var folha = WTHelperGetProvCertFromChain(autor, 0);
                if (folha == 0) return false;
                var certificado = Marshal.PtrToStructure<CertificadoProvedor>(folha);
                if (certificado.Contexto == 0) return false;
                using var x509 = new X509Certificate2(certificado.Contexto);
                return PublicadorTelegram(x509.GetNameInfo(X509NameType.SimpleName, false));
            }
            finally
            {
                dados.Acao = 2;
                WinVerifyTrust(-1, ref politica, ref dados);
                Marshal.FreeHGlobal(dados.Entrada);
                Marshal.FreeCoTaskMem(info.Caminho);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            return false;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ArquivoConfianca { public int Tamanho; public nint Caminho, Arquivo, Assunto; }
    [StructLayout(LayoutKind.Sequential)]
    private struct DadosConfianca
    {
        public int Tamanho;
        public nint Politica, Sip;
        public int Interface, Revogacao, Tipo;
        public nint Entrada;
        public int Acao;
        public nint Estado, Url;
        public int Opcoes, Contexto;
        public nint Assinatura;
    }
    // Prefixo de CRYPT_PROVIDER_CERT; o contexto pertence ao estado de WinVerifyTrust.
    [StructLayout(LayoutKind.Sequential)]
    private struct CertificadoProvedor { public int Tamanho; public nint Contexto; }

    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern int WinVerifyTrust(nint janela, ref Guid politica, ref DadosConfianca dados);
    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern nint WTHelperProvDataFromStateData(nint estado);
    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern nint WTHelperGetProvSignerFromChain(nint dados, int indice, bool contraAssinatura, int indiceContra);
    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern nint WTHelperGetProvCertFromChain(nint autor, int indice);
}
