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

    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public async Task W07_Telegram()
    {
        Assert.Equal("github-hosted", Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT"));
        var exe = Environment.GetEnvironmentVariable("FOCO_TELEGRAM")!;
        Assert.Equal("Telegram.exe", Path.GetFileName(exe), ignoreCase: true);
        Assert.Empty(Process.GetProcessesByName("Telegram"));
        void Log(string linha) => File.AppendAllText(Path.Combine(PastaEvidencias!, "telegram.log"), linha + "\n");
        Process Abrir() => Process.Start(new ProcessStartInfo(exe, "-noupdate")
            { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! })!;
        await _s.UsarListaDeProducao();
        await using var edge = await PoliticasSistemaTestes.CdpSessao.IniciarAsync(PoliticasSistemaTestes.Edge());
        using var antes = Abrir();
        try
        {
            await Task.Delay(5000);
            Assert.False(antes.HasExited);
            Log($"controle ativo, versão {FileVersionInfo.GetVersionInfo(exe).ProductVersion}");
            await _s.GarantirSessao();
            Assert.True(antes.WaitForExit(3000));
            var tempo = Stopwatch.StartNew();
            using var durante = Abrir();
            try
            {
                Assert.True(durante.WaitForExit(3000));
                Log($"nova abertura encerrada em {tempo.ElapsedMilliseconds} ms");
                var aviso = (await _s.Status()).GetProperty("ultimoBloqueioApp");
                Assert.Contains("telegram", aviso.GetProperty("aplicativo").GetString()!, StringComparison.OrdinalIgnoreCase);
                Assert.True(aviso.GetProperty("sequencia").GetInt32() >= 2);
                Assert.False((await _s.Enviar(new { cmd = "adicionar-a-lista", tipo = "ProcessoWindows", valor = "msedge.exe" })).GetProperty("ok").GetBoolean());
                await edge.EnviarAsync("Runtime.evaluate", new { expression = "document.title='controle'" });
                Assert.Equal("controle", (await edge.LerPaginaAsync()).Title);
                Log("dois bloqueios confirmados pelo serviço, Edge preservado");
            }
            finally { EncerrarSeVivo(durante); }
            await _s.EsperarSemBloqueioAsync();
            using var depois = Abrir();
            try
            {
                await Task.Delay(5000);
                Assert.False(depois.HasExited);
                Log("reaberto após o fim");
            }
            finally { EncerrarSeVivo(depois); }
        }
        finally { EncerrarSeVivo(antes); }
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task C04_EditorDesconhecidoMantemDocumentoEDialogo_HomonimoIntacto()
    {
        Assert.Equal("github-hosted", Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT"));
        await _s.UsarListaDeProducao();
        var pasta = Directory.CreateTempSubdirectory("foco-c04-").FullName;
        Process? editor = null, homonimo = null;
        try
        {
            // Programa descartável: o texto alterado só existe em memória. Não automatizar
            // um editor já instalado nem procurar diálogos fora destes dois PIDs.
            var fonte = Path.Combine(pasta, "Editor.cs");
            var exe = Path.Combine(pasta, "EditorC04.exe");
            var falso = Path.Combine(pasta, "Telegram.exe");
            File.WriteAllText(fonte, """
                using System;
                using System.Windows.Forms;
                class Editor {
                    [STAThread] static void Main() {
                        var f = new Form { Text = "Estudo" };
                        var texto = new TextBox { Name = "DocumentoC04", Dock = DockStyle.Fill };
                        f.Controls.Add(texto);
                        f.Shown += delegate { texto.AppendText("aula ainda nao salva"); texto.Modified = true; };
                        int pedidos = 0;
                        f.FormClosing += delegate(object sender, FormClosingEventArgs e) {
                            e.Cancel = true;
                            f.Text = "Pedido " + (++pedidos);
                            MessageBox.Show(f, "Salvar aula?", "C04 salvar", MessageBoxButtons.OKCancel);
                            f.Text = "Recusado " + pedidos;
                        };
                        Application.Run(f);
                    }
                }
                """);
            var compilacao = Executar("powershell.exe", $"-NoProfile -NonInteractive -Command \"Add-Type -Path '{fonte}' -ReferencedAssemblies System.Windows.Forms,System.Drawing -OutputAssembly '{exe}' -OutputType WindowsApplication -ErrorAction Stop\"");
            Assert.Equal(0, compilacao.Codigo);
            File.Copy(exe, falso);
            editor = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false })!;
            homonimo = Process.Start(new ProcessStartInfo(falso) { UseShellExecute = false })!;
            AutomationElement? Janela(Process p, string titulo) => AutomationElement.RootElement.FindFirst(
                TreeScope.Children, new AndCondition(new PropertyCondition(AutomationElement.ProcessIdProperty, p.Id),
                    new PropertyCondition(AutomationElement.NameProperty, titulo)));
            AutomationElement? Confirmacao()
            {
                // Um MessageBox com proprietário pode aparecer sob o formulário na UIA.
                // Limitar a busca ao PID sintético, sem percorrer a área de trabalho inteira.
                var pedido = Janela(editor, "Pedido 1");
                return Janela(editor, "C04 salvar") ?? pedido?.FindFirst(TreeScope.Descendants,
                    new AndCondition(new PropertyCondition(AutomationElement.ProcessIdProperty, editor.Id),
                        new PropertyCondition(AutomationElement.NameProperty, "C04 salvar")));
            }
            void Conferir(Process p, string titulo)
            {
                Assert.False(p.HasExited);
                var janela = Janela(p, titulo);
                Assert.NotNull(janela);
                var caixa = janela.FindFirst(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.AutomationIdProperty, "DocumentoC04"));
                Assert.NotNull(caixa);
                Assert.Equal("aula ainda nao salva", ((ValuePattern)caixa.GetCurrentPattern(ValuePattern.Pattern)).Current.Value);
            }
            bool Pronto(Process p) => Janela(p, "Estudo")?.FindFirst(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.AutomationIdProperty, "DocumentoC04")) is { } caixa
                && caixa.TryGetCurrentPattern(ValuePattern.Pattern, out var valor)
                && ((ValuePattern)valor).Current.Value == "aula ainda nao salva";
            Assert.True(EsperarAte(() => Pronto(editor) && Pronto(homonimo), TimeSpan.FromSeconds(10)));
            Conferir(editor, "Estudo");
            Conferir(homonimo, "Estudo");
            var add = await _s.Enviar(new { cmd = "adicionar-a-lista", tipo = "ProcessoWindows", valor = "EditorC04.exe" });
            Assert.True(add.GetProperty("ok").GetBoolean(), add.ToString());
            await _s.GarantirSessao();
            var apareceu = EsperarAte(() => Confirmacao() != null, TimeSpan.FromSeconds(8));
            Directory.CreateDirectory(PastaEvidencias!);
            var prova = Path.Combine(PastaEvidencias!, "editor-c04.log");
            File.WriteAllText(prova, $"pedido={Janela(editor, "Pedido 1") != null} dialogo={apareceu} vivo={!editor.HasExited} homonimo={!homonimo.HasExited}\n");
            Assert.True(apareceu, File.ReadAllText(prova));
            await Task.Delay(4000);
            var dialogo = Confirmacao();
            Assert.NotNull(dialogo);
            var cancelar = dialogo.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "2"));
            Assert.NotNull(cancelar);
            ((InvokePattern)cancelar.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
            await Task.Delay(3500);
            Assert.True((await _s.Status()).GetProperty("ativa").GetBoolean());
            Conferir(editor, "Recusado 1");
            Conferir(homonimo, "Estudo");
            File.AppendAllText(prova, "Recusa única, dois textos originais e homônimo intactos durante a sessão.\n");
        }
        finally
        {
            EncerrarSeVivo(editor);
            EncerrarSeVivo(homonimo);
            editor?.Dispose();
            homonimo?.Dispose();
            await _s.UsarListaDeProducao();
            Directory.Delete(pasta, true);
        }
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
                await _s.EsperarSemBloqueioAsync();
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
