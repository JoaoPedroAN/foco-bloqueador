param([Parameter(Mandatory)][ValidateSet('chrome','edge')]$Navegador)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or !$env:RUNNER_TEMP) { throw 'Exige runner descartavel' }
. "$PSScriptRoot\..\pipe-dev.ps1"
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$metaPath = 'provas-pessoal\pacote.json'
if (!(Test-Path -LiteralPath $metaPath -PathType Leaf)) { throw 'Metadado provas-pessoal\pacote.json ausente' }
$meta = Get-Content -LiteralPath $metaPath -Raw | ConvertFrom-Json
if ($meta.sha256 -isnot [string] -or [string]::IsNullOrWhiteSpace($meta.sha256) -or $meta.commit -isnot [string] -or [string]::IsNullOrWhiteSpace($meta.commit)) {
    throw 'Metadado pacote.json sem sha256 ou commit'
}
if ([string]::IsNullOrWhiteSpace($env:GITHUB_SHA) -or $meta.commit -ne $env:GITHUB_SHA) {
    throw 'Commit do pacote diferente de GITHUB_SHA'
}
$instalador = (Resolve-Path 'pacote\FocoPessoal.exe').Path
if ((Get-FileHash -LiteralPath $instalador -Algorithm SHA256).Hash -ine $meta.sha256) {
    throw 'Hash do pacote diferente de provas-pessoal\pacote.json'
}
$base = "$env:ProgramFiles\FocoBloqueador"
$ponte = "$base\local\Foco.PonteLocal.exe"
$perfil = Join-Path $env:RUNNER_TEMP ([guid]::NewGuid().ToString('N'))
$browser = if ($Navegador -eq 'chrome') { "$env:ProgramFiles\Google\Chrome\Application\chrome.exe" } else { "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe" }
if (!(Test-Path $browser) -or (Test-Path $perfil)) { throw 'Precondicao do perfil' }
$campo = $Navegador + 'Recente'
$outro = if ($Navegador -eq 'chrome') { 'edgeRecente' } else { 'chromeRecente' }
function Esperar($fase,[scriptblock]$obter,$seg=25) {
    $t = [Diagnostics.Stopwatch]::StartNew()
    do {
        try { $r = & $obter; if ($r) { Write-Host "Confirmado: $fase"; return $r } }
        catch [Windows.Automation.ElementNotAvailableException] { }
        Start-Sleep -Milliseconds 500
    } while ($t.Elapsed.TotalSeconds -lt $seg)
    if ($janela -and $proc -and !$proc.HasExited) {
        $proc.Refresh()
        Write-Host "Mesma janela=$($proc.MainWindowHandle -eq $janela.Current.NativeWindowHandle)"
        foreach ($e in $janela.FindAll('Descendants',[Windows.Automation.Condition]::TrueCondition)) {
            $nome = $e.Current.Name
            if ($nome -match '^(Settings and more|Extensions menu|Open navigation menu|Show sidebar|Hide sidebar|Customize|Continue|Accept and continue|Open main menu|Close menu|Show navigation menu|Select Extension Directory|Choose folder|Select folder|Folder:|Navigation menu|Open menu|Menu|Main menu|Address and search bar|Developer mode|Load unpacked|Extensions|Select Folder|Folder|Search extensions|Foco pessoal|Not now|Got it|No thanks|Skip|Continue without signing in|Manage extensions|Close)$') {
                Write-Host "UIA tipo=$($e.Current.ControlType.ProgrammaticName) controle=$($Matches[0]) oculto=$($e.Current.IsOffscreen) ativo=$($e.Current.IsEnabled)"
            }
        }
    }
    throw "Sem prova: $fase"
}
function Contato([bool]$valor) {
    [void](Esperar "contato $valor" {
        $s = (Invoke-FocoDev @{cmd='status'} -Candidato).status
        if ($s.$outro -ne $false) { throw 'Contato no navegador errado' }
        $s.$campo -eq $valor
    } 40)
}
function Ponte($op) {
    & $ponte $op $Navegador --silencioso
    if ($LASTEXITCODE) { throw "Ponte $op" }
}
function Abrir {
    $script:proc = Start-Process $browser -ArgumentList "--user-data-dir=`"$perfil`" --window-size=1320,900 --force-device-scale-factor=0.75 --lang=en-US --no-first-run --no-default-browser-check --disable-background-mode --force-renderer-accessibility about:blank" -PassThru
    $script:janela = Esperar 'janela do perfil' {
        $proc.Refresh()
        if ($proc.MainWindowHandle -ne 0) { [Windows.Automation.AutomationElement]::FromHandle($proc.MainWindowHandle) }
    }
    if ($janela.Current.ProcessId -ne $proc.Id) { throw 'PID divergente' }
}
function Fechar {
    $proc.Refresh()
    if (!$proc.CloseMainWindow() -or !$proc.WaitForExit(20000)) { throw 'Sem saida normal do navegador' }
    Contato $false
}
function Buscar($raiz,$tipo,$nome) {
    $cond = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,$tipo)
    foreach ($e in $raiz.FindAll('Descendants',$cond)) {
        if ($e.Current.Name -match $nome -and $e.Current.IsEnabled -and !$e.Current.IsOffscreen) { return $e }
    }
}
function Acionar($e) {
    $v = $null
    if ($e.TryGetCurrentPattern([Windows.Automation.InvokePattern]::Pattern,[ref]$v)) { $v.Invoke(); return }
    if ($e.TryGetCurrentPattern([Windows.Automation.TogglePattern]::Pattern,[ref]$v)) { $v.Toggle(); return }
    throw 'Controle sem acao acessivel'
}
function ClicarBotao($nome) {
    Acionar (Esperar $nome { Buscar $janela ([Windows.Automation.ControlType]::Button) $nome })
}
function NavegarPara($destino) {
    Add-Type -AssemblyName System.Windows.Forms
    $barra = Esperar 'barra do perfil' {
        Buscar $janela ([Windows.Automation.ControlType]::Edit) '^Address and search bar|^Search or enter web address'
    }
    $barra.SetFocus()
    [void](Esperar 'foco na barra' { $barra.Current.HasKeyboardFocus -and $barra.Current.ProcessId -eq $proc.Id })
    $valor = $barra.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)
    $valor.SetValue($destino)
    [void](Esperar 'endereco interno confirmado' { $barra.Current.HasKeyboardFocus -and $valor.Current.Value -eq $destino } 5)
    [Windows.Forms.SendKeys]::SendWait('{ENTER}')
}
function InstalarExtensao {
    # O navegador pode descartar enderecos internos passados na linha de comando.
    NavegarPara "$($Navegador)://extensions/"
    if ($Navegador -eq 'edge') {
        $pagina = Esperar 'pagina de extensoes' { Buscar $janela ([Windows.Automation.ControlType]::Document) '^Extensions' }
        Start-Sleep -Seconds 2
        $menu = Buscar $pagina ([Windows.Automation.ControlType]::Button) '^(Main menu|Open menu|Navigation menu|Menu|Toggle navigation|Show menu)$'
        if ($menu -and !(Buscar $pagina ([Windows.Automation.ControlType]::Button) 'Developer mode')) { Acionar $menu }
    }
    $dev = Esperar 'Developer mode' {
        $proc.Refresh()
        if (!$proc.MainWindowHandle) { return }
        $script:janela = [Windows.Automation.AutomationElement]::FromHandle($proc.MainWindowHandle)
        foreach ($c in $janela.FindAll('Descendants',[Windows.Automation.Condition]::TrueCondition)) {
            if (($c.Current.Name -match '^(Turn on |Enable )?Developer mode' -or $c.Current.AutomationId -in 'devMode','devModeToggle') -and $c.Current.IsEnabled) {
                $v = $null
                if ($c.TryGetCurrentPattern([Windows.Automation.TogglePattern]::Pattern,[ref]$v) -or $c.TryGetCurrentPattern([Windows.Automation.InvokePattern]::Pattern,[ref]$v)) { return $c }
            }
        }
    }
    Acionar $dev
    ClicarBotao '^Load unpacked'
    # No seletor do shell, UIA pode devolver apenas Pane sem ValuePattern.
    # Usar somente a caixa e o botao padrao desse dialogo do navegador descartavel.
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class PastaFoco {
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w, out uint p);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr w, StringBuilder s, int n);
    static bool Confere(IntPtr w, uint dono, string classe) {
        uint p;
        var c = new StringBuilder(64);
        return w != IntPtr.Zero && GetWindowThreadProcessId(w,out p)!=0 && p==dono && GetClassName(w,c,64)>0 && c.ToString()==classe;
    }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr w, uint flags);
    public static uint ProcessoSeletor(IntPtr janela) {
        uint dono;
        IntPtr w=GetForegroundWindow();
        if (w==IntPtr.Zero || GetWindowThreadProcessId(w,out dono)==0 || !Confere(w,dono,"#32770")) return 0;
        return GetAncestor(w,3)==janela ? dono : 0;
    }
    public static IntPtr Seletor() { return GetForegroundWindow(); }
}
'@
    $pasta = "$base\local\extensao"
    if (!(Test-Path -LiteralPath "$pasta\manifest.json")) { throw 'Manifesto ausente' }
    # Chromium pode hospedar o seletor em processo utilitario separado.
    # Conferir tanto a janela proprietaria quanto a imagem e o processo pai.
    $dono = Esperar 'seletor nativo vinculado ao perfil' {
        $idSeletor = [PastaFoco]::ProcessoSeletor([IntPtr]$janela.Current.NativeWindowHandle)
        if (!$idSeletor) { return }
        if ($idSeletor -ne $proc.Id) {
            $aux = Get-CimInstance Win32_Process -Filter "ProcessId=$idSeletor"
            if ($aux.ParentProcessId -ne $proc.Id -or $aux.ExecutablePath -ne $browser) { throw 'Seletor fora do perfil descartavel' }
        }
        $idSeletor
    }
    $seletor = [PastaFoco]::Seletor()
    if ([PastaFoco]::ProcessoSeletor([IntPtr]$janela.Current.NativeWindowHandle) -ne $dono) { throw 'Seletor mudou' }
    # O shell pode expor a caixa apenas como Pane. O atalho Alt+N e o
    # caminho completo sao os mesmos usados por uma pessoa no seletor em ingles.
    function TeclaSeletor($tecla) {
        if ([PastaFoco]::Seletor() -ne $seletor -or [PastaFoco]::ProcessoSeletor([IntPtr]$janela.Current.NativeWindowHandle) -ne $dono) { throw 'Seletor mudou' }
        [Windows.Forms.SendKeys]::SendWait($tecla)
        Start-Sleep -Milliseconds 350
    }
    $dialogo = [Windows.Automation.AutomationElement]::FromHandle($seletor)
    [void](Esperar 'seletor pronto' {
        $dialogo.FindFirst('Descendants',[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,'Select Folder'))
    })
    TeclaSeletor '%n'
    TeclaSeletor '^a'
    # Somente no runner. Nunca ler a area de transferencia.
    [Windows.Forms.Clipboard]::SetText($pasta)
    try { TeclaSeletor '^v' } finally { [Windows.Forms.Clipboard]::Clear() }
    TeclaSeletor '{ENTER}'
    Start-Sleep -Milliseconds 1500
    if ([PastaFoco]::Seletor() -eq $seletor) {
        if ([PastaFoco]::ProcessoSeletor([IntPtr]$janela.Current.NativeWindowHandle) -ne $dono) { throw 'Seletor mudou' }
        Write-Host 'Seletor ainda aberto apos Enter; acionando botao Select Folder'
        $acionou = $false
        $condBtn = [Windows.Automation.AndCondition]::new(
            [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::Button),
            [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, 'Select Folder')
        )
        try {
            foreach ($c in $dialogo.FindAll('Descendants', $condBtn)) {
                if ($c.Current.IsEnabled -and !$c.Current.IsOffscreen) {
                    $inv = $null
                    if ($c.TryGetCurrentPattern([Windows.Automation.InvokePattern]::Pattern, [ref]$inv)) {
                        $inv.Invoke()
                        $acionou = $true
                        break
                    }
                }
            }
        } catch [Windows.Automation.ElementNotAvailableException] {
            Write-Host 'Seletor fechou durante busca ou acionamento de Select Folder'
        }
        if ($acionou) {
            Start-Sleep -Milliseconds 1000
        } else {
            Write-Host 'Botao Select Folder nao encontrado ou sem InvokePattern'
        }
        if ([PastaFoco]::Seletor() -eq $seletor) {
            if ([PastaFoco]::ProcessoSeletor([IntPtr]$janela.Current.NativeWindowHandle) -ne $dono) { throw 'Seletor mudou' }
            Write-Host 'Seletor ainda aberto apos tentativa com Select Folder; reenviando Enter'
            TeclaSeletor '{ENTER}'
        }
    }
    [void](Esperar 'seletor fechado' { [PastaFoco]::Seletor() -ne $seletor })
}
function ExecutarPacote($exe) {
    $p = Start-Process $exe -ArgumentList '/VERYSILENT /NORESTART /SUPPRESSMSGBOXES' -Wait -PassThru
    if ($p.ExitCode) { throw "Inno $($p.ExitCode)" }
}
function AlertaVisivel {
    $app.Refresh()
    if ($app.HasExited -or $app.MainWindowHandle -eq 0) { throw 'Janela do Foco indisponivel' }
    $ui = [Windows.Automation.AutomationElement]::FromHandle($app.MainWindowHandle)
    $cond = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,'AlertaExtensoes')
    $aviso = $ui.FindFirst('Descendants',$cond)
    return ($aviso -and !$aviso.Current.IsOffscreen -and $aviso.Current.Name -match $Navegador)
}
ExecutarPacote $instalador
$app = $null
$sessao = $null
try {
    Contato $false
    Ponte --registrar
    Abrir
    InstalarExtensao
    Contato $true
    Fechar
    Abrir
    Contato $true
    Write-Host 'Persistencia confirmada'
    Fechar
    Ponte --retirar
    Abrir
    Start-Sleep -Seconds 18
    Contato $false
    $sessao = (Invoke-FocoDev @{cmd='iniciar-sessao';segundos=300} -Candidato).status
    if (!$sessao.ativa) { throw 'Sessao ausente' }
    $app = Start-Process "$base\app\Foco.App.exe" -PassThru
    [void](Esperar 'janela do Foco' { $app.Refresh(); $app.MainWindowHandle -ne 0 })
    [void](Esperar 'aviso na tela do Foco' { AlertaVisivel } 45)
    Ponte --registrar
    Contato $true
    [void](Esperar 'aviso encerrado com o navegador aberto' { !(AlertaVisivel) })
    & $ponte --retirar $Navegador --silencioso
    if ($LASTEXITCODE -ne 5) { throw "Retirada da ponte deveria retornar 5 durante sessao ativa (retornou $LASTEXITCODE)" }
    Contato $true
    NavegarPara "$($Navegador)://extensions/"
    [void](Esperar 'redirecionamento para pagina de protecao' {
        $proc.Refresh()
        if ($proc.MainWindowHandle -eq 0) { return $false }
        $script:janela = [Windows.Automation.AutomationElement]::FromHandle($proc.MainWindowHandle)
        foreach ($c in $janela.FindAll('Descendants',[Windows.Automation.Condition]::TrueCondition)) {
            if ($c.Current.Name -match 'Extensões protegidas') { return $true }
        }
        return $false
    } 15)
    if (Buscar $janela ([Windows.Automation.ControlType]::Button) 'Developer mode') {
        throw 'Developer mode permaneceu visivel na sessao ativa'
    }
    Write-Host 'Protecao de extensoes e bloqueio de retirada da ponte confirmados durante sessao'
    $proc.Refresh()
    if ($proc.MainWindowHandle -eq 0 -or $proc.MainWindowHandle -ne $janela.Current.NativeWindowHandle) { throw 'Janela do navegador alterada' }
    if (!$app.CloseMainWindow()) { throw 'Nao solicitou bandeja' }
    [void](Esperar 'Foco na bandeja' { $app.Refresh(); !$app.HasExited -and $app.MainWindowHandle -eq 0 })
    Fechar
    Write-Host 'Reconexao confirmada'
} finally {
    if ($proc -and !$proc.HasExited) { [void]$proc.CloseMainWindow(); [void]$proc.WaitForExit(10000) }
    if ($sessao) {
        [void](Esperar 'fim da sessao e limpeza' {
            $s = (Invoke-FocoDev @{cmd='status'} -Candidato).status
            !$s.ativa -and !$s.pendencias -and !$s.dnsIncompleto
        } 320)
    }
    & $ponte --conferir $Navegador --silencioso
    if ($LASTEXITCODE -eq 0) { Ponte --retirar }
    if ($app -and $app.HasExited) { throw 'Foco encerrou na bandeja' }
    if ($app) {
        $app.Refresh()
        if ($app.MainWindowHandle -eq 0) {
            $segunda = Start-Process "$base\app\Foco.App.exe" -PassThru
            if (!$segunda.WaitForExit(15000)) { throw 'Instancia duplicada' }
        }
        [void](Esperar 'mesma instancia reaberta' { $app.Refresh(); $app.MainWindowHandle -ne 0 })
        Start-Sleep -Seconds 3
        if (!$app.CloseMainWindow() -or !$app.WaitForExit(15000)) { throw 'Foco nao encerrou apos a sessao' }
        Write-Host 'Fechamento normal fora da sessao confirmado'
    }
    ExecutarPacote "$base\unins000.exe"
}
