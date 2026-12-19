using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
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
            await _s.EsperarSemBloqueioAsync();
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

            var pidAntes = _s.Pid();
            Assert.True(pidAntes > 0);

            var stop = Executar("sc.exe", $"stop {NomeServico}");
            Assert.NotEqual(0, stop.Codigo);
            Assert.True(stop.Codigo == 5 || stop.Saida.Contains("denied", StringComparison.OrdinalIgnoreCase) || stop.Saida.Contains("negado", StringComparison.OrdinalIgnoreCase),
                $"sc stop deveria falhar com acesso negado (código={stop.Codigo}): {stop.Saida}");

            var del = Executar("sc.exe", $"delete {NomeServico}");
            Assert.NotEqual(0, del.Codigo);
            Assert.True(del.Codigo == 5 || del.Saida.Contains("denied", StringComparison.OrdinalIgnoreCase) || del.Saida.Contains("negado", StringComparison.OrdinalIgnoreCase),
                $"sc delete deveria falhar com acesso negado (código={del.Codigo}): {del.Saida}");

            // WRITE_DAC negado no SCM para Administrador durante a sessão (O:SY + D:P sem WD para BA)
            var sdset = Executar("sc.exe", $"sdset {NomeServico} \"D:(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCLCSWRPWPDTLOCRRC;;;SY)\"");
            Assert.NotEqual(0, sdset.Codigo);
            Assert.True(sdset.Codigo == 5 || sdset.Saida.Contains("denied", StringComparison.OrdinalIgnoreCase) || sdset.Saida.Contains("negado", StringComparison.OrdinalIgnoreCase),
                $"sc sdset (WRITE_DAC) deveria falhar com acesso negado (código={sdset.Codigo}): {sdset.Saida}");

            // taskkill sem SeDebugPrivilege (token restrito) deve falhar com acesso negado;
            // morte por Admin elevado com SeDebugPrivilege e recuperação pelo SCM ficam provadas em Servico_MortoComTaskkill_VoltaEm5s.
            var killSemDebug = ExecutarSemDebugPrivilege($"taskkill.exe /F /PID {pidAntes}");
            Assert.NotEqual(0, killSemDebug.Codigo);
            Assert.True(
                killSemDebug.Saida.Contains("denied", StringComparison.OrdinalIgnoreCase)
                || killSemDebug.Saida.Contains("negado", StringComparison.OrdinalIgnoreCase),
                $"taskkill sem SeDebugPrivilege deveria falhar com acesso negado (código={killSemDebug.Codigo}): {killSemDebug.Saida}");

            Assert.Equal("RUNNING", _s.Estado());
            Assert.Equal(pidAntes, _s.Pid());
            Assert.True(EstaBloqueado("instagram.com"));

            Registrar("w08-admin-negado.png",
                $"sc.exe stop {NomeServico}; Write-Output ('codigo sc stop: ' + $LASTEXITCODE); " +
                $"sc.exe delete {NomeServico}; Write-Output ('codigo sc delete: ' + $LASTEXITCODE); " +
                $"sc.exe sdset {NomeServico} 'D:(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)'; Write-Output ('codigo sc sdset: ' + $LASTEXITCODE); " +
                $"Get-Service {NomeServico} | Format-Table Name,Status,StartType; Resolve-DnsName instagram.com -Type A | Format-Table Name,Type,IPAddress");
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

            // 2. Alteração forçada como SYSTEM removendo o bloco do hosts deve ser revertida em <= 10 s medidos desde a adulteração
            var arqMarca = Path.Combine(Path.GetTempPath(), $"foco-adulterado-{Guid.NewGuid():N}.txt");
            try
            {
                var (codSys, saidaSys) = ExecutarComoSystem(
                    "$p = \"$env:SystemRoot\\System32\\drivers\\etc\\hosts\"; " +
                    "$enc = [Text.Encoding]::GetEncoding(28591); " +
                    "$t = [IO.File]::ReadAllText($p, $enc); " +
                    "$limpo = [regex]::Replace($t, '# FOCO-DEV-INICIO.*?# FOCO-DEV-FIM\\r?\\n?', '', 'Singleline'); " +
                    "[IO.File]::WriteAllText($p, $limpo, $enc); " +
                    "ipconfig.exe /flushdns | Out-Null; " +
                    $"[IO.File]::WriteAllText('{arqMarca}', [DateTimeOffset]::UtcNow.ToString('o'))");
                Assert.True(codSys == 0, saidaSys);

                var adulteradoEm = DateTimeOffset.Parse(File.ReadAllText(arqMarca).Trim());
                var reverteu = EsperarAte(() => EstaBloqueado("instagram.com"), TimeSpan.FromSeconds(10), 200);
                var restauradoEm = DateTimeOffset.UtcNow;
                var decorrido = (restauradoEm - adulteradoEm).TotalSeconds;
                Assert.True(reverteu, $"O serviço deveria reverter o hosts em <= 10 s desde a adulteração (decorridos {decorrido:F1} s).");
                Assert.True(decorrido <= 10.0, $"Reaplicação excedeu 10 s desde a adulteração ({decorrido:F2} s).");
            }
            finally
            {
                if (File.Exists(arqMarca)) File.Delete(arqMarca);
            }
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

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint acesso, bool herdar, int pid);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetKernelObjectSecurity(SafeProcessHandle processo, uint info, [Out] byte[]? dados, uint tamanho, out uint necessario);

    private static byte[] Dacl(SafeProcessHandle processo)
    {
        GetKernelObjectSecurity(processo, 4, null, 0, out var tamanho);
        Assert.True(tamanho > 0);
        var bytes = new byte[tamanho];
        Assert.True(GetKernelObjectSecurity(processo, 4, bytes, tamanho, out _));
        return bytes;
    }

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool SetKernelObjectSecurity(SafeProcessHandle processo, uint info, byte[] dados);

    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public async Task W08_PermissoesPersonalizadas()
    {
        Assert.Equal("github-hosted", Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT"));
        await _s.UsarListaDeProducao();
        var pid = _s.Pid();
        using var processo = OpenProcess(0x60000, false, pid); // ler e restaurar a DACL no mesmo objeto DEV
        Assert.False(processo.IsInvalid);
        var inicial = Dacl(processo);
        var descritor = new RawSecurityDescriptor(inicial, 0);
        var acl = descritor.DiscretionaryAcl!;
        // Entrada redundante de leitura para o próprio SYSTEM. Não restringe nenhum usuário.
        acl.InsertAce(acl.Count, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, 0x20000,
            new System.Security.Principal.SecurityIdentifier("S-1-5-18"), false, null));
        var bytes = new byte[descritor.BinaryLength];
        descritor.GetBinaryForm(bytes, 0);
        try
        {
            Assert.True(SetKernelObjectSecurity(processo, 4, bytes));
            var personalizada = Dacl(processo);
            Assert.False(inicial.AsSpan().SequenceEqual(personalizada));
            await _s.GarantirSessao();
            Assert.True(EsperarAte(() => !Dacl(processo).AsSpan().SequenceEqual(personalizada), TimeSpan.FromSeconds(15)));
            await _s.EsperarSemBloqueioAsync();
            Assert.True(EsperarAte(() => !File.Exists(CaminhoManifesto) && personalizada.AsSpan().SequenceEqual(Dacl(processo)), TimeSpan.FromSeconds(20)));
            Assert.Equal(pid, _s.Pid());
            Assert.Equal(personalizada, Dacl(processo));
        }
        finally
        {
            Assert.True(SetKernelObjectSecurity(processo, 4, inicial));
            Assert.Equal(inicial, Dacl(processo));
        }
        File.WriteAllText(Path.Combine(PastaEvidencias!, "permissoes.log"),
            "Mesmo processo DEV. Permissões personalizadas alteradas na sessão e idênticas após expirar. Referência inicial reposta e conferida.");
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Fim_RemoveTodasAsProtecoes()
    {
        await _s.UsarListaDeProducao();
        Assert.True(EsperarAte(() => !File.Exists(CaminhoManifesto) && !SafeBootExiste() && !TarefaVigiaExiste(), TimeSpan.FromSeconds(20)));

        var pidOriginal = _s.Pid();
        using var processo = OpenProcess(0x20000, false, pidOriginal); // READ_CONTROL antes da sessão
        Assert.False(processo.IsInvalid);
        var daclOriginal = Dacl(processo);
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

            Assert.False(daclOriginal.AsSpan().SequenceEqual(Dacl(processo)));
            // Espera a sessão de 1 min terminar naturalmente (R4)
            Assert.True(EsperarAte(() => !(_s.Status().GetAwaiter().GetResult().GetProperty("ativa").GetBoolean()), TimeSpan.FromSeconds(80), 1000));
            // O vigia pode limpar o manifesto antes de o serviço devolver a DACL
            // do próprio processo. Todas as condições compartilham o mesmo prazo.
            var espera = Stopwatch.StartNew();
            long? arquivosMs = null;
            var restaurou = EsperarAte(() =>
            {
                if (File.Exists(CaminhoManifesto) || SafeBootExiste() || TarefaVigiaExiste()
                    || HashHosts() != _s.HashOriginal) return false;
                arquivosMs ??= espera.ElapsedMilliseconds;
                return daclOriginal.AsSpan().SequenceEqual(Dacl(processo));
            }, TimeSpan.FromSeconds(15));
            if (PastaEvidencias != null)
                File.WriteAllText(Path.Combine(PastaEvidencias, "fim-limpeza.log"),
                    $"demaisItensMs={arquivosMs} totalMs={espera.ElapsedMilliseconds} daclIdentica={restaurou}");
            Assert.True(restaurou, "Limpeza incompleta, inclusive DACL do processo, no prazo de 15 s.");

            Assert.Equal(sddlServicoAntes, ObterSddlServico());
            Assert.Equal(sddlHostsAntes, ObterSddlHosts());

            Assert.Equal(pidOriginal, _s.Pid());
            Assert.Equal(daclOriginal, Dacl(processo));
            if (PastaEvidencias != null)
                File.WriteAllText(Path.Combine(PastaEvidencias, "w08-dacl-processo.log"),
                    "Mesmo processo. DACL diferente durante a sessão e binariamente idêntica após expirar.");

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

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Vigia_QuandoBloqueioExpiraComServicoParado_LimpaTodasCamadasERemoveTarefa()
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
                && EstaBloqueado("instagram.com")
                && File.Exists(CaminhoManifesto), TimeSpan.FromSeconds(15)));

            var fimUtc = DateTimeOffset.Parse((await _s.Status()).GetProperty("fimUtc").GetString()!);

            // Aguarda a reta final da sessão (<= 5 s) e para o serviço como SYSTEM pausando a tarefa apenas durante a transição
            // até 1 s após fimUtc, para garantir que o bloqueio expire com o serviço parado e o próximo disparo automático do vigia limpe tudo.
            Assert.True(EsperarAte(() => _s.Status().GetAwaiter().GetResult().GetProperty("restanteSegundos").GetDouble() <= 5, TimeSpan.FromSeconds(65), 250));

            var (codStop, saidaStop) = ExecutarComoSystem(
                $"schtasks.exe /Change /TN \"{NomeTarefaVigia}\" /DISABLE | Out-Null; " +
                $"schtasks.exe /End /TN \"{NomeTarefaVigia}\" 2>$null; " +
                $"sc.exe stop {NomeServico} | Out-Null; " +
                $"$t = [DateTime]::UtcNow.AddSeconds(15); while ((Get-Service '{NomeServico}' -ErrorAction SilentlyContinue).Status -ne 'Stopped' -and [DateTime]::UtcNow -lt $t) {{ Start-Sleep -Milliseconds 200 }}");
            Assert.True(codStop == 0, saidaStop);
            Assert.True(EsperarAte(() => _s.Estado() == "STOPPED", TimeSpan.FromSeconds(20)));

            var faltaParaFim = fimUtc.AddSeconds(2) - DateTimeOffset.UtcNow;
            if (faltaParaFim > TimeSpan.Zero)
                await Task.Delay(faltaParaFim);

            var (codEnable, saidaEnable) = ExecutarComoSystem($"schtasks.exe /Change /TN \"{NomeTarefaVigia}\" /ENABLE | Out-Null");
            Assert.True(codEnable == 0, saidaEnable);

            // Aguarda fim da sessão (~60 s) + disparo periódico do vigia (<= 1 min) -> limpeza completa com serviço ainda parado.
            var limpou = EsperarAte(() =>
                !File.Exists(CaminhoManifesto)
                && !SafeBootExiste()
                && !TarefaVigiaExiste()
                && HashHosts() == _s.HashOriginal
                && ObterSddlHosts() == sddlHostsAntes
                && ObterSddlServico() == sddlServicoAntes,
                TimeSpan.FromSeconds(140), 1000);
            Assert.True(limpou, "O vigia deveria limpar todas as camadas e remover a própria tarefa quando o bloqueio expirou com o serviço parado.");
            Assert.Equal("STOPPED", _s.Estado());

            Registrar("w08-vigia-limpou-expirado.png",
                $"Get-Service {NomeServico} | Format-Table Name,Status; 'SafeBoot existe: ' + (Test-Path 'HKLM:\\SYSTEM\\CurrentControlSet\\Control\\SafeBoot\\Network\\{NomeServico}'); schtasks.exe /Query /TN {NomeTarefaVigia} 2>&1; Resolve-DnsName example.com -Type A | Format-Table Name,Type,IPAddress");
        }
        finally
        {
            await GarantirServicoLimpoNoFim();
        }
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Fim_RestauraSddlPersonalizadoAposServicoRecriado()
    {
        await _s.UsarListaDeProducao();
        Assert.True(EsperarAte(() => !File.Exists(CaminhoManifesto) && !SafeBootExiste() && !TarefaVigiaExiste(), TimeSpan.FromSeconds(20)));

        var sddlOriginalFixture = ObterSddlServico();
        var marcadorAce = "(A;;CCLCSWLOCRRC;;;LS)";
        var aceExtra = sddlOriginalFixture.Contains(";;;LS)", StringComparison.OrdinalIgnoreCase)
            ? "(A;;CCLCSWLOCRRC;;;NS)"
            : marcadorAce;
        var idxS = sddlOriginalFixture.IndexOf("S:", StringComparison.Ordinal);
        var sddlPersonalizadoDesejado = idxS >= 0
            ? sddlOriginalFixture[..idxS] + aceExtra + sddlOriginalFixture[idxS..]
            : sddlOriginalFixture + aceExtra;

        Assert.Equal(0, Executar("sc.exe", $"sdset {NomeServico} \"{sddlPersonalizadoDesejado}\"").Codigo);
        var sddlPersonalizadoEfetivo = ObterSddlServico();
        Assert.NotEqual(sddlOriginalFixture, sddlPersonalizadoEfetivo);

        void ConferirOriginal(string fase)
        {
            foreach (var arquivo in new[] { CaminhoManifesto, Path.ChangeExtension(CaminhoManifesto, ".backup.json") })
            {
                using var dados = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(arquivo));
                var original = dados.RootElement.GetProperty("SddlServicoOriginal").GetString();
                Assert.True(original?.Contains(aceExtra, StringComparison.Ordinal) == true,
                    $"Permissão personalizada ausente em {Path.GetFileName(arquivo)} {fase}.");
            }
        }

        try
        {
            var r = await _s.Enviar(new { cmd = "iniciar-sessao", segundos = 60 });
            Assert.True(r.GetProperty("ok").GetBoolean(), r.ToString());

            Assert.True(EsperarAte(() =>
                MontadorEndurecimento.EhSddlServicoEndurecido(ObterSddlServico())
                && SafeBootExiste()
                && TarefaVigiaExiste()
                && File.Exists(CaminhoManifesto), TimeSpan.FromSeconds(15)));

            ConferirOriginal("antes da recriação");
            // Exclui o serviço como SYSTEM (aguardando parada efetiva para não entrar em MARKED_FOR_DELETE se o vigia disparar no meio);
            // o vigia o recria (sc create usa SDDL padrão, não o personalizado),
            // o serviço re-endurece preservando o manifesto/backup e ao fim restaura o SDDL personalizado exato.
            var (codDel, saidaDel) = ExecutarComoSystem(
                $"schtasks.exe /Change /TN \"{NomeTarefaVigia}\" /DISABLE | Out-Null; " +
                $"schtasks.exe /End /TN \"{NomeTarefaVigia}\" 2>$null; " +
                $"Get-CimInstance Win32_Process -Filter \"Name='Foco.Servico.exe'\" | Where-Object {{ $_.CommandLine -like '*--vigia*' }} | ForEach-Object {{ Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }}; " +
                $"sc.exe stop {NomeServico} | Out-Null; " +
                $"$t = [DateTime]::UtcNow.AddSeconds(15); while ((Get-Service '{NomeServico}' -ErrorAction SilentlyContinue).Status -ne 'Stopped' -and [DateTime]::UtcNow -lt $t) {{ Start-Sleep -Milliseconds 200 }}; " +
                $"sc.exe delete {NomeServico} | Out-Null; " +
                $"$t2 = [DateTime]::UtcNow.AddSeconds(10); while ((Get-Service '{NomeServico}' -ErrorAction SilentlyContinue) -and [DateTime]::UtcNow -lt $t2) {{ Start-Sleep -Milliseconds 200 }}; " +
                $"schtasks.exe /Change /TN \"{NomeTarefaVigia}\" /ENABLE | Out-Null");
            Assert.True(codDel == 0, saidaDel);
            Assert.True(EsperarAte(() => Executar("sc.exe", $"query {NomeServico}").Codigo != 0, TimeSpan.FromSeconds(15)),
                "O serviço deveria ter sido removido antes da atuação do vigia.");

            Assert.True(EsperarAte(() =>
                _s.Estado() == "RUNNING" && MontadorEndurecimento.EhSddlServicoEndurecido(ObterSddlServico()),
                TimeSpan.FromSeconds(95), 1000),
                "Vigia deveria recriar o serviço e re-endurecer seu SDDL.");
            ConferirOriginal("após a recriação");

            Assert.True(EsperarAte(() => !(_s.Status().GetAwaiter().GetResult().GetProperty("ativa").GetBoolean()), TimeSpan.FromSeconds(80), 1000));
            Assert.True(EsperarAte(() => !File.Exists(CaminhoManifesto) && !SafeBootExiste() && !TarefaVigiaExiste(), TimeSpan.FromSeconds(15)));
            Assert.Equal(sddlPersonalizadoEfetivo, ObterSddlServico());

            Registrar("w08-sddl-personalizado-restaurado.png",
                $"sc.exe sdshow {NomeServico}; Get-Service {NomeServico} | Format-Table Name,Status");
        }
        finally
        {
            await GarantirServicoLimpoNoFim();
            Executar("sc.exe", $"sdset {NomeServico} \"{sddlOriginalFixture}\"");
        }
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Trava_AposRecuperacaoPeloScm_NovoPidReaplicaDaclDoProcesso()
    {
        await _s.UsarListaDeProducao();
        await _s.GarantirSessao();
        try
        {
            Assert.True(EsperarAte(() => MontadorEndurecimento.EhSddlServicoEndurecido(ObterSddlServico()), TimeSpan.FromSeconds(15)),
                "SDDL do serviço não foi endurecido na sessão.");

            var pidAntes = _s.Pid();
            Assert.True(pidAntes > 0);

            var (codKill, saidaKill) = Executar("taskkill.exe", $"/F /PID {pidAntes}");
            Assert.True(codKill == 0, saidaKill);

            Assert.True(EsperarAte(() => _s.Estado() == "RUNNING" && _s.Pid() != 0 && _s.Pid() != pidAntes, TimeSpan.FromSeconds(10), 100),
                $"SCM não recuperou o serviço com novo PID (estado={_s.Estado()}).");
            var pidNovo = _s.Pid();

            Assert.True((await _s.Status()).GetProperty("ativa").GetBoolean());

            var killSemDebugNovoPid = ExecutarSemDebugPrivilege($"taskkill.exe /F /PID {pidNovo}");
            Assert.NotEqual(0, killSemDebugNovoPid.Codigo);
            Assert.True(
                killSemDebugNovoPid.Saida.Contains("denied", StringComparison.OrdinalIgnoreCase)
                || killSemDebugNovoPid.Saida.Contains("negado", StringComparison.OrdinalIgnoreCase),
                $"taskkill sem SeDebugPrivilege no novo PID ({pidNovo}) deveria falhar com acesso negado (código={killSemDebugNovoPid.Codigo}): {killSemDebugNovoPid.Saida}");

            Assert.Equal("RUNNING", _s.Estado());
            Assert.Equal(pidNovo, _s.Pid());

            var resumoSaida = killSemDebugNovoPid.Saida.Replace("\"", "").Replace("'", "").Replace("\r", " ").Replace("\n", " ").Trim();
            Registrar("w08-novo-pid-dacl-endurecida.png",
                $"Write-Output 'PID antes: {pidAntes} | PID novo: {pidNovo} | taskkill sem SeDebugPrivilege codigo: {killSemDebugNovoPid.Codigo} | saida: {resumoSaida}'; Get-CimInstance Win32_Service | Where-Object Name -eq {NomeServico} | Format-List Name,State,ProcessId");
        }
        finally
        {
            await GarantirServicoLimpoNoFim();
        }
    }
}
