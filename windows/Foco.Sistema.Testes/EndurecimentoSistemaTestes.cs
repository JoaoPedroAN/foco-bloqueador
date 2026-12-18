using System.Diagnostics;
using System.Security.AccessControl;
using Foco.Nucleo;
using Foco.Servico;
using Microsoft.Win32;
using static Foco.Sistema.Testes.ProvasDoRunner;

namespace Foco.Sistema.Testes;

/// <summary>
/// W08 no runner descartável: valida endurecimento real (SDDL do serviço negando sc stop para Admin,
/// ACL do hosts negando Add-Content e reversão de alteração forçada como SYSTEM em <= 10 s,
/// chave SafeBoot somente na sessão, tarefa vigia SYSTEM reinstalando serviço em <= 90 s,
/// e remoção completa de todas as proteções fora da sessão - R4).
/// NUNCA roda no notebook ([FatoSistema]).
/// </summary>
[Collection("Sistema")]
public class EndurecimentoSistemaTestes : IClassFixture<ServicoFixture>
{
    private readonly ServicoFixture _s;
    public EndurecimentoSistemaTestes(ServicoFixture s) => _s = s;

    private static string NomeServico => ServicoFixture.Nome;
    private static string NomeTarefaVigia => ConfigServico.Dev.NomeTarefaVigia;
    private static string CaminhoManifesto => Path.Combine(ConfigServico.Dev.PastaDados, "endurecimento-manifesto.json");

    private static string ObterSddlServico()
    {
        var (cod, saida) = Executar("sc.exe", $"sdshow {NomeServico}");
        Assert.Equal(0, cod);
        return saida.Trim();
    }

    private static string ObterSddlHosts() =>
        new FileInfo(CaminhoHosts).GetAccessControl(AccessControlSections.Access)
            .GetSecurityDescriptorSddlForm(AccessControlSections.Access) ?? "";

    private static bool SafeBootExiste()
    {
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var k = hklm.OpenSubKey($@"SYSTEM\CurrentControlSet\Control\SafeBoot\Network\{NomeServico}", writable: false);
        return k is not null && string.Equals(k.GetValue("") as string, "Service", StringComparison.Ordinal);
    }

    private static bool TarefaVigiaExiste() =>
        Executar("schtasks.exe", $"/Query /TN \"{NomeTarefaVigia}\"").Codigo == 0;

    /// <summary>
    /// Executa um comando PowerShell como NT AUTHORITY\SYSTEM via tarefa agendada pontual no runner descartável.
    /// Usado para simular alterações forçadas de teste e para garantir limpeza no try/finally mesmo com travas ativas.
    /// </summary>
    private static (int Codigo, string Saida) ExecutarComoSystem(string scriptPowerShell)
    {
        var id = "FocoW08Sys-" + Guid.NewGuid().ToString("N")[..10];
        var pasta = Path.Combine(Path.GetTempPath(), id);
        Directory.CreateDirectory(pasta);
        var ps1 = Path.Combine(pasta, "acao.ps1");
        var log = Path.Combine(pasta, "acao.log");
        var codigoArq = Path.Combine(pasta, "acao.exit");
        var corpo = $$"""
            $ErrorActionPreference = 'Continue'
            try {
              {{scriptPowerShell}}
              $code = if ($null -ne $LASTEXITCODE) { $LASTEXITCODE } else { 0 }
            } catch {
              $_ | Out-String | Add-Content -LiteralPath '{{log}}'
              $code = 1
            }
            Set-Content -LiteralPath '{{codigoArq}}' -Value $code
            """;
        File.WriteAllText(ps1, corpo, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        try
        {
            var tr = $"powershell.exe -NoProfile -ExecutionPolicy Bypass -File \"{ps1}\"";
            var criar = Executar("schtasks.exe", $"/Create /TN \"{id}\" /TR \"{tr.Replace("\"", "\\\"")}\" /SC ONCE /ST 00:00 /RU SYSTEM /RL HIGHEST /F");
            if (criar.Codigo != 0) return (criar.Codigo, criar.Saida);
            var rodar = Executar("schtasks.exe", $"/Run /TN \"{id}\"");
            if (rodar.Codigo != 0) return (rodar.Codigo, rodar.Saida);
            EsperarAte(() => File.Exists(codigoArq), TimeSpan.FromSeconds(45), 200);
            var exit = File.Exists(codigoArq) && int.TryParse(File.ReadAllText(codigoArq).Trim(), out var c) ? c : 1;
            var saida = File.Exists(log) ? File.ReadAllText(log) : "";
            return (exit, saida);
        }
        finally
        {
            Executar("schtasks.exe", $"/Delete /TN \"{id}\" /F");
            try { Directory.Delete(pasta, true); } catch { }
        }
    }

    private async Task GarantirServicoLimpoNoFim()
    {
        try
        {
            if (_s.Estado() != "RUNNING")
            {
                ExecutarComoSystem(
                    $"if (-not (Get-Service '{NomeServico}' -ErrorAction SilentlyContinue)) {{ " +
                    $"& '{Path.Combine(RaizDoRepositorio(), "ferramentas", "instalar-servico.ps1")}' -Exe '{_s.Exe}' -Nome '{NomeServico}' -PastaDados '{ConfigServico.Dev.PastaDados}' " +
                    $"}} else {{ sc.exe start {NomeServico} | Out-Null }}");
                EsperarAte(() => _s.Estado() == "RUNNING", TimeSpan.FromSeconds(30));
            }
            while ((await _s.Status()).GetProperty("ativa").GetBoolean()) await Task.Delay(1000);
            EsperarAte(() => !File.Exists(CaminhoManifesto), TimeSpan.FromSeconds(15));
        }
        catch
        {
            // Último recurso via SYSTEM para nunca deixar o runner travado para testes posteriores.
            ExecutarComoSystem($"schtasks.exe /Delete /TN \"{NomeTarefaVigia}\" /F 2>$null; Remove-Item -Path 'HKLM:\\SYSTEM\\CurrentControlSet\\Control\\SafeBoot\\Network\\{NomeServico}' -Force -ErrorAction SilentlyContinue");
        }
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Trava_AdminNaoParaServico()
    {
        await _s.UsarListaDeProducao();
        await _s.GarantirSessao();
        try
        {
            Assert.True(EsperarAte(() => MontadorEndurecimento.EhSddlServicoEndurecido(ObterSddlServico()), TimeSpan.FromSeconds(15)),
                "SDDL do serviço não foi endurecido na sessão.");

            var stop = Executar("sc.exe", $"stop {NomeServico}");
            Assert.NotEqual(0, stop.Codigo);
            Assert.True(stop.Codigo == 5 || stop.Saida.Contains("denied", StringComparison.OrdinalIgnoreCase) || stop.Saida.Contains("negado", StringComparison.OrdinalIgnoreCase),
                $"sc stop deveria falhar com acesso negado (código={stop.Codigo}): {stop.Saida}");

            var del = Executar("sc.exe", $"delete {NomeServico}");
            Assert.NotEqual(0, del.Codigo);
            Assert.Equal("RUNNING", _s.Estado());
            Assert.True(EstaBloqueado("instagram.com"));

            Registrar("03-recurso-funcionando.png",
                $"sc.exe stop {NomeServico}; Write-Output ('codigo sc stop: ' + $LASTEXITCODE); Get-Service {NomeServico} | Format-Table Name,Status,StartType; Resolve-DnsName instagram.com -Type A | Format-Table Name,Type,IPAddress");
        }
        finally
        {
            await GarantirServicoLimpoNoFim();
        }
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Trava_HostsEditadoEhRevertido()
    {
        await _s.UsarListaDeProducao();
        await _s.GarantirSessao();
        try
        {
            Assert.True(EsperarAte(() => EstaBloqueado("instagram.com") && MontadorEndurecimento.EhSddlServicoEndurecido(ObterSddlServico()), TimeSpan.FromSeconds(15)));

            // 1. Admin comum não consegue escrever no hosts por causa da ACL
            var tentativaAdmin = Executar("powershell.exe",
                "-NoProfile -Command \"Add-Content -LiteralPath $env:SystemRoot\\System32\\drivers\\etc\\hosts -Value '# burla' -ErrorAction Stop\"");
            Assert.NotEqual(0, tentativaAdmin.Codigo);

            Registrar("w08-hosts-acl-negado.png",
                $"try {{ Add-Content -LiteralPath $env:SystemRoot\\System32\\drivers\\etc\\hosts -Value '# burla' -ErrorAction Stop }} catch {{ Write-Output ('ACESSO NEGADO: ' + $_.Exception.Message) }}; icacls $env:SystemRoot\\System32\\drivers\\etc\\hosts");

            // 2. Alteração forçada como SYSTEM removendo o bloco do hosts deve ser revertida em <= 10 s pelo laço de 5 s
            var (codSys, saidaSys) = ExecutarComoSystem(
                "$p = \"$env:SystemRoot\\System32\\drivers\\etc\\hosts\"; " +
                "$t = [IO.File]::ReadAllText($p, [Text.Encoding]::Latin1); " +
                "$limpo = [regex]::Replace($t, '# FOCO-DEV-INICIO.*?# FOCO-DEV-FIM\\r?\\n?', '', 'Singleline'); " +
                "[IO.File]::WriteAllText($p, $limpo, [Text.Encoding]::Latin1); " +
                "ipconfig.exe /flushdns | Out-Null");
            Assert.True(codSys == 0, saidaSys);

            var sw = Stopwatch.StartNew();
            var reverteu = EsperarAte(() => EstaBloqueado("instagram.com"), TimeSpan.FromSeconds(10), 250);
            sw.Stop();
            Assert.True(reverteu, $"O serviço deveria reverter o hosts em <= 10 s (passaram {sw.Elapsed.TotalSeconds:F1} s).");
        }
        finally
        {
            await GarantirServicoLimpoNoFim();
        }
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Trava_SafeBootAtivoApenasNaSessao()
    {
        await _s.UsarListaDeProducao();
        Assert.True(EsperarAte(() => !SafeBootExiste(), TimeSpan.FromSeconds(15)), "Fora da sessão o SafeBoot não deve existir.");

        await _s.GarantirSessao();
        try
        {
            Assert.True(EsperarAte(SafeBootExiste, TimeSpan.FromSeconds(15)), "Durante a sessão o SafeBoot deve estar registrado.");

            // Se a chave for removida à força durante a sessão, o laço de 5 s a recoloca
            ExecutarComoSystem($"Remove-Item -Path 'HKLM:\\SYSTEM\\CurrentControlSet\\Control\\SafeBoot\\Network\\{NomeServico}' -Recurse -Force -ErrorAction SilentlyContinue");
            Assert.True(EsperarAte(SafeBootExiste, TimeSpan.FromSeconds(12)), "Laço de 5 s deveria recriar a chave SafeBoot.");
        }
        finally
        {
            await GarantirServicoLimpoNoFim();
        }

        Assert.True(EsperarAte(() => !SafeBootExiste(), TimeSpan.FromSeconds(15)), "Ao fim da sessão o SafeBoot deve ser removido sem resíduos.");
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Trava_VigiaRecolocaServico()
    {
        await _s.UsarListaDeProducao();
        var arquivoHora = Path.Combine(ConfigServico.Dev.PastaDados, "hora-agenda-dev.txt");
        var noite = new DateTimeOffset(new DateTime(2026, 12, 20, 22, 0, 0, DateTimeKind.Local));
        void Hora(int minutos)
        {
            File.WriteAllText(arquivoHora + ".tmp", noite.AddMinutes(minutos).ToString("o"));
            File.Move(arquivoHora + ".tmp", arquivoHora, overwrite: true);
        }

        try
        {
            Hora(-1);
            Assert.True(EsperarAte(() => !(_s.Status().GetAwaiter().GetResult().GetProperty("ativa").GetBoolean()), TimeSpan.FromSeconds(15)));
            var r = await _s.Enviar(new { cmd = "salvar-agenda", horarios = new[] { new Horario([7], "22:00", "06:00", true) } });
            Assert.True(r.GetProperty("ok").GetBoolean(), r.ToString());

            Hora(0);
            Assert.True(EsperarAte(() => EstaBloqueado("instagram.com") && TarefaVigiaExiste(), TimeSpan.FromSeconds(20)),
                "Janela ativa deveria registrar a tarefa vigia.");

            // Apagar o serviço como SYSTEM (medida extrema) -> a tarefa vigia deve reinstalar e religar em <= 90 s
            var (codDel, saidaDel) = ExecutarComoSystem($"sc.exe stop {NomeServico} | Out-Null; Start-Sleep -Seconds 2; sc.exe delete {NomeServico} | Out-Null");
            Assert.True(codDel == 0, saidaDel);
            Assert.True(EsperarAte(() => Executar("sc.exe", $"query {NomeServico}").Codigo != 0, TimeSpan.FromSeconds(15)),
                "O serviço deveria ter sido removido antes da atuação do vigia.");

            var sw = Stopwatch.StartNew();
            var voltou = EsperarAte(() => _s.Estado() == "RUNNING" && EstaBloqueado("instagram.com"), TimeSpan.FromSeconds(90), 1000);
            sw.Stop();
            Assert.True(voltou, $"Tarefa vigia deveria recolocar e religar o serviço em <= 90 s (estado={_s.Estado()}, decorridos={sw.Elapsed.TotalSeconds:F1} s).");

            Registrar("w08-vigia-recolocou.png",
                $"'vigia recolocou em {sw.Elapsed.TotalSeconds:F1} s'; Get-Service {NomeServico} | Format-Table Name,Status,StartType; schtasks.exe /Query /TN {NomeTarefaVigia} /FO LIST");
        }
        finally
        {
            Hora(480);
            try
            {
                await GarantirServicoLimpoNoFim();
                var limpar = await _s.Enviar(new { cmd = "salvar-agenda", horarios = Array.Empty<Horario>() });
                Assert.True(limpar.GetProperty("ok").GetBoolean(), limpar.ToString());
                Hora(480 + 1440);
                Assert.Empty((await _s.Enviar(new { cmd = "ler-agenda" })).GetProperty("agenda").GetProperty("Horarios").EnumerateArray());
            }
            finally { if (File.Exists(arquivoHora)) File.Delete(arquivoHora); }
        }
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Fim_RemoveTodasAsProtecoes()
    {
        await _s.UsarListaDeProducao();
        Assert.True(EsperarAte(() => !File.Exists(CaminhoManifesto) && !SafeBootExiste() && !TarefaVigiaExiste(), TimeSpan.FromSeconds(20)));

        var sddlServicoAntes = ObterSddlServico();
        var sddlHostsAntes = ObterSddlHosts();

        var r = await _s.Enviar(new { cmd = "iniciar-sessao", segundos = 60 });
        Assert.True(r.GetProperty("ok").GetBoolean(), r.ToString());
        try
        {
            Assert.True(EsperarAte(() =>
                MontadorEndurecimento.EhSddlServicoEndurecido(ObterSddlServico())
                && SafeBootExiste()
                && TarefaVigiaExiste()
                && File.Exists(CaminhoManifesto), TimeSpan.FromSeconds(15)));

            // Espera a sessão de 1 min terminar naturalmente (R4)
            Assert.True(EsperarAte(() => !(_s.Status().GetAwaiter().GetResult().GetProperty("ativa").GetBoolean()), TimeSpan.FromSeconds(80), 1000));
            Assert.True(EsperarAte(() =>
                !File.Exists(CaminhoManifesto)
                && !SafeBootExiste()
                && !TarefaVigiaExiste()
                && HashHosts() == _s.HashOriginal, TimeSpan.FromSeconds(15)));

            Assert.Equal(sddlServicoAntes, ObterSddlServico());
            Assert.Equal(sddlHostsAntes, ObterSddlHosts());

            // Admin comum volta a conseguir parar e religar o serviço normalmente
            Assert.Equal(0, Executar("sc.exe", $"stop {NomeServico}").Codigo);
            Assert.True(EsperarAte(() => _s.Estado() == "STOPPED", TimeSpan.FromSeconds(20)));
            Assert.Equal(0, Executar("sc.exe", $"start {NomeServico}").Codigo);
            Assert.True(EsperarAte(() => _s.Estado() == "RUNNING", TimeSpan.FromSeconds(20)));

            Registrar("w08-fim-sem-protecoes.png",
                $"Get-Service {NomeServico} | Format-Table Name,Status; 'SafeBoot existe: ' + (Test-Path 'HKLM:\\SYSTEM\\CurrentControlSet\\Control\\SafeBoot\\Network\\{NomeServico}'); schtasks.exe /Query /TN {NomeTarefaVigia} 2>&1");
        }
        finally
        {
            await GarantirServicoLimpoNoFim();
        }
    }
}
