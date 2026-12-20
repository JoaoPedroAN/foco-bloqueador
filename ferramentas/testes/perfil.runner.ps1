param([Parameter(Mandatory)][ValidateSet('chrome','edge')]$Navegador)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or !$env:RUNNER_TEMP) { throw 'Exige runner descartavel' }
. "$PSScriptRoot\..\pipe-dev.ps1"
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$instalador = (Resolve-Path 'pacote\FocoPessoal.exe').Path
if ((Get-FileHash $instalador).Hash -ne 'DCC683DD84DC2BD79181C80C519FDF5146C7CDD26C01622721B9137B4C17ED5E') { throw 'Pacote diferente do marco R6' }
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
function InstalarExtensao {
    # O navegador pode descartar enderecos internos passados na linha de comando.
    Add-Type -AssemblyName System.Windows.Forms
    $barra = Esperar 'barra do perfil' {
        Buscar $janela ([Windows.Automation.ControlType]::Edit) '^Address and search bar|^Search or enter web address'
    }
    $barra.SetFocus()
    [void](Esperar 'foco na barra' { $barra.Current.HasKeyboardFocus -and $barra.Current.ProcessId -eq $proc.Id })
    $destino = "$($Navegador)://extensions/"
    $valor = $barra.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)
    $valor.SetValue($destino)
    [void](Esperar 'endereco interno confirmado' { $barra.Current.HasKeyboardFocus -and $valor.Current.Value -eq $destino } 5)
    [Windows.Forms.SendKeys]::SendWait('{ENTER}')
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
    [DllImport("user32.dll")] static extern IntPtr GetDlgItem(IntPtr w, int id);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr w, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr w, IntPtr last, string c, string name);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr w, uint msg, IntPtr a, string s);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr w, uint msg, IntPtr a, StringBuilder s);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr w, uint msg, IntPtr a, IntPtr b);
    delegate bool Visitar(IntPtr w, IntPtr parametro);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr w, Visitar v, IntPtr arg);
    [DllImport("user32.dll")] static extern int GetDlgCtrlID(IntPtr w);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    static IntPtr Filho(IntPtr w, uint dono, int id, string classe) {
        var encontrado=IntPtr.Zero;
        EnumChildWindows(w,delegate(IntPtr item,IntPtr arg) {
            if (!IsWindowVisible(item) || GetDlgCtrlID(item)!=id || !Confere(item,dono,classe)) return true;
            encontrado=item;
            return false;
        },IntPtr.Zero);
        return encontrado;
    }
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
    public static string Escolher(IntPtr w,uint dono,string pasta) {
        if (!Confere(w,dono,"#32770")) return "dialogo";
        var ok = Filho(w,dono,1,"Button");
        if (!Confere(ok,dono,"Button")) return "botao";
        var caixa = GetDlgItem(w,1148);
        var edit = Confere(caixa,dono,"Edit") ? caixa : IntPtr.Zero;
        if (caixa!=IntPtr.Zero && edit==IntPtr.Zero) edit=FindWindowEx(caixa,IntPtr.Zero,"Edit",null);
        if (!Confere(edit,dono,"Edit")) edit=Filho(w,dono,1001,"Edit");
        if (!Confere(edit,dono,"Edit")) edit=Filho(w,dono,1148,"Edit");
        if (!Confere(edit,dono,"Edit")) return "campo";
        if (SendMessage(edit,12,IntPtr.Zero,pasta)==IntPtr.Zero) return "preenchimento";
        var valor=new StringBuilder(512);
        SendMessage(edit,13,(IntPtr)512,valor);
        if (valor.ToString()!=pasta || !Confere(ok,dono,"Button")) return "conferencia";
        return PostMessage(ok,245,IntPtr.Zero,IntPtr.Zero) ? "confirmado" : "selecao";
    }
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
    $resultado = [PastaFoco]::Escolher($seletor, $dono, $pasta)
    if ($resultado -ne 'confirmado') { throw "Seletor nativo: $resultado" }
    Write-Host 'Pasta confirmada pelo seletor'
}
function ExecutarPacote($exe) {
    $p = Start-Process $exe -ArgumentList '/VERYSILENT /NORESTART /SUPPRESSMSGBOXES' -Wait -PassThru
    if ($p.ExitCode) { throw "Inno $($p.ExitCode)" }
}
ExecutarPacote $instalador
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
    Ponte --registrar
    Contato $true
    Fechar
    Write-Host 'Reconexao confirmada'
} finally {
    if ($proc -and !$proc.HasExited) { [void]$proc.CloseMainWindow(); [void]$proc.WaitForExit(10000) }
    & $ponte --conferir $Navegador --silencioso
    if ($LASTEXITCODE -eq 0) { Ponte --retirar }
    ExecutarPacote "$base\unins000.exe"
}
