using System.Diagnostics;
using System.Windows.Automation;
using Foco.Nucleo;
using static Foco.Sistema.Testes.ProvasDoRunner;

namespace Foco.Sistema.Testes;

/// <summary>
/// W07 no runner descartável: valida bloqueio de processos reais (Notepad vazio inofensivo),
/// limite <= 3 s, aviso "Bloqueado até HH:MM" pelo Foco.App, apps livres intactos e não interferência fora do bloqueio.
/// NUNCA roda no notebook ([FatoSistema]).
/// </summary>
[Collection("Sistema")]
public class ProcessosSistemaTestes : IClassFixture<ServicoFixture>
{
    private readonly ServicoFixture _s;
    public ProcessosSistemaTestes(ServicoFixture s) => _s = s;

    private static AutomationElement? ProcurarPorId(string automationId, int segundos = 4)
    {
        AutomationElement? encontrado = null;
        EsperarAte(() =>
        {
            encontrado = AutomationElement.RootElement.FindFirst(
                TreeScope.Descendants,
                new PropertyCondition(AutomationElement.AutomationIdProperty, automationId));
            return encontrado is not null;
        }, TimeSpan.FromSeconds(segundos), 150);
        return encontrado;
    }

    private static void EncerrarSeVivo(Process? p)
    {
        if (p is null) return;
        try { if (!p.HasExited) p.Kill(true); } catch { }
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Processos_ForaDaSessao_NaoEncerra()
    {
        await _s.UsarListaDeProducao();
        var add = await _s.Enviar(new { cmd = "adicionar-a-lista", tipo = "ProcessoWindows", valor = "notepad.exe" });
        Assert.True(add.GetProperty("ok").GetBoolean(), add.ToString());
        Assert.False((await _s.Status()).GetProperty("ativa").GetBoolean());

        using var alvo = Process.Start(new ProcessStartInfo("notepad.exe") { UseShellExecute = false })!;
        using var livre = Process.Start(new ProcessStartInfo("ping.exe", "127.0.0.1 -n 15") { CreateNoWindow = true, UseShellExecute = false })!;
        try
        {
            await Task.Delay(4000);
            Assert.False(alvo.HasExited, "Fora da sessão, notepad.exe NÃO pode ser encerrado.");
            Assert.False(livre.HasExited, "Processo livre fora da lista NÃO pode ser encerrado.");
        }
        finally
        {
            EncerrarSeVivo(alvo);
            EncerrarSeVivo(livre);
            await _s.UsarListaDeProducao();
        }
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Processos_NotepadNaListaDev_EncerradoEm3s()
    {
        var appExe = Environment.GetEnvironmentVariable("FOCO_APP_EXE");
        Assert.False(string.IsNullOrEmpty(appExe), "FOCO_APP_EXE não definido");

        await _s.UsarListaDeProducao();
        await _s.GarantirSessao();

        // Adição ativa durante sessão (R3): passa a valer na hora.
        var add = await _s.Enviar(new { cmd = "adicionar-a-lista", tipo = "ProcessoWindows", valor = "notepad.exe" });
        Assert.True(add.GetProperty("ok").GetBoolean(), add.ToString());

        using var app = Process.Start(new ProcessStartInfo(appExe!) { UseShellExecute = false })!;
        Process? livre = null;
        Process? alvo = null;
        try
        {
            // Aguarda o app iniciar e fazer a primeira consulta de status ao serviço.
            Assert.True(EsperarAte(() =>
                AutomationElement.RootElement.FindFirst(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, app.Id)) is not null,
                TimeSpan.FromSeconds(20)));
            await Task.Delay(1500);

            livre = Process.Start(new ProcessStartInfo("ping.exe", "127.0.0.1 -n 30") { CreateNoWindow = true, UseShellExecute = false })!;
            alvo = Process.Start(new ProcessStartInfo("notepad.exe") { UseShellExecute = false })!;
            var sw = Stopwatch.StartNew();

            var fechou = EsperarAte(() => alvo.HasExited, TimeSpan.FromSeconds(3), 50);
            sw.Stop();
            Assert.True(fechou, $"notepad.exe não foi encerrado em até 3 s (decorridos {sw.Elapsed.TotalSeconds:F2} s).");
            Assert.False(livre.HasExited, "Aplicativo livre fora da lista foi encerrado indevidamente.");

            // Confirma aviso visível "Bloqueado até HH:MM" exibido pelo Foco.App.
            var aviso = ProcurarPorId("TextoAvisoBloqueio", 4);
            Assert.NotNull(aviso);
            Assert.Matches(@"^Bloqueado até \d{2}:\d{2}$", aviso!.Current.Name);
            await Task.Delay(300);

            if (PastaEvidencias is not null)
            {
                Directory.CreateDirectory(PastaEvidencias);
                var script = Path.Combine(RaizDoRepositorio(), "ferramentas", "capturar-tela.ps1");
                Executar("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\" -Saida \"{Path.Combine(PastaEvidencias, "03-notificacao-runner.png")}\"");
            }

            Registrar("03-processo-encerrado.png",
                $"'tempo encerramento notepad.exe: {sw.Elapsed.TotalSeconds:F2} s'; 'aviso: {aviso.Current.Name}'; 'app livre vivo: {!livre.HasExited}'; Get-Content C:\\ProgramData\\FocoDev\\servico.log -Encoding UTF8 -Tail 20");
        }
        finally
        {
            EncerrarSeVivo(alvo);
            EncerrarSeVivo(livre);
            EncerrarSeVivo(app);
            // Aguarda sessão de 1 min terminar para restaurar a lista sem notepad.exe (R4).
            await _s.UsarListaDeProducao();
        }
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Processos_JanelaAgendada_EncerraNotepadEm3s()
    {
        await _s.UsarListaDeProducao();
        var add = await _s.Enviar(new { cmd = "adicionar-a-lista", tipo = "ProcessoWindows", valor = "notepad.exe" });
        Assert.True(add.GetProperty("ok").GetBoolean(), add.ToString());

        var arquivo = Path.Combine(ConfigServico.Dev.PastaDados, "hora-agenda-dev.txt");
        var noite = new DateTimeOffset(new DateTime(2026, 12, 20, 22, 0, 0, DateTimeKind.Local));
        void Hora(int minutos)
        {
            File.WriteAllText(arquivo + ".tmp", noite.AddMinutes(minutos).ToString("o"));
            File.Move(arquivo + ".tmp", arquivo, true);
        }

        Process? alvo = null;
        try
        {
            Hora(-1);
            Assert.True(EsperarAte(() => !( _s.Status().GetAwaiter().GetResult().GetProperty("ativa").GetBoolean()), TimeSpan.FromSeconds(15)));
            var r = await _s.Enviar(new { cmd = "salvar-agenda", horarios = new[] { new Horario([7], "22:00", "06:00", true) } });
            Assert.True(r.GetProperty("ok").GetBoolean(), r.ToString());

            Hora(0);
            Assert.True(EsperarAte(() => _s.Status().GetAwaiter().GetResult().GetProperty("soAgenda").GetBoolean(), TimeSpan.FromSeconds(15)));

            alvo = Process.Start(new ProcessStartInfo("notepad.exe") { UseShellExecute = false })!;
            var sw = Stopwatch.StartNew();
            var fechou = EsperarAte(() => alvo.HasExited, TimeSpan.FromSeconds(3), 50);
            sw.Stop();
            Assert.True(fechou, $"notepad.exe não foi encerrado em janela agendada em até 3 s ({sw.Elapsed.TotalSeconds:F2} s).");

            // Conferência apenas leitura (sem aceitar termos/licenças) de pacotes da Store no runner.
            Registrar("03b-store-apps-runner.png",
                "Get-AppxPackage | Where-Object { $_.Name -match 'Instagram|TikTok|Telegram' } | Select-Object Name,PackageFamilyName | Format-Table -AutoSize; 'verificacao Store somente leitura concluida'");
        }
        finally
        {
            EncerrarSeVivo(alvo);
            Hora(480);
            try
            {
                var limpar = await _s.Enviar(new { cmd = "salvar-agenda", horarios = Array.Empty<Horario>() });
                Assert.True(limpar.GetProperty("ok").GetBoolean(), limpar.ToString());
                Hora(480 + 1440);
                Assert.Empty((await _s.Enviar(new { cmd = "ler-agenda" })).GetProperty("agenda").GetProperty("Horarios").EnumerateArray());
            }
            finally { if (File.Exists(arquivo)) File.Delete(arquivo); }
            await _s.UsarListaDeProducao();
        }
    }
}
