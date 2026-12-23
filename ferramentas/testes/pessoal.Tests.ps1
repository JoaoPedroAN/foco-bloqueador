# Só arquivos temporários. Não chama o instalador, o serviço, o Registro ou o SCM.
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\..\pessoal.lib.ps1"
$raiz = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString('N'))
$dados = "$raiz\Foco"
$comum = "$raiz\FocoCompartilhado"
function Exigir($condicao, $nome) { if (!$condicao) { throw "Falhou: $nome" } }
try {
    [void][IO.Directory]::CreateDirectory("$dados\listas-externas")
    [void][IO.Directory]::CreateDirectory($comum)
    foreach ($endereco in '0.0.0.0','::','127.0.0.1','::1','::ffff:127.0.0.1') {
        $ponto = [Net.IPEndPoint]::new([Net.IPAddress]::Parse($endereco),53)
        Exigir (Test-FocoConflitoDns $ponto) "conflito de bind $endereco"
    }
    Exigir (!(Test-FocoConflitoDns ([Net.IPEndPoint]::new([Net.IPAddress]::Parse('192.0.2.3'),53)))) 'DNS em endereço distinto'
    Exigir (!(Test-FocoConflitoDns ([Net.IPEndPoint]::new([Net.IPAddress]::Loopback,5353)))) 'outra porta'
    $rede = @{Servidores=@('192.0.2.53','2001:db8::53'); Portas=@(80,443); Locais=@('192.0.2.1'); Conectada=$true}
    Exigir (Test-FocoRede @rede) 'DNS externo IPv4 e IPv6'
    foreach ($dns in '127.0.0.1','::1','::ffff:127.0.0.2','0.0.0.0','::','192.0.2.1','invalido') {
        Exigir (!(Test-FocoRede @('1.1.1.1',$dns) @() $rede.Locais $true)) "DNS inseguro $dns"
    }
    Exigir (!(Test-FocoRede @() @() @() $true)) 'sem DNS'
    Exigir (!(Test-FocoRede $rede.Servidores @(53) @() $true)) 'porta ocupada'
    Exigir (!(Test-FocoRede $rede.Servidores @() @() $false)) 'sem rota'
    $nomes = 'Dados','Comum','Identidade','Servico','Recuperacao','Inicio','Resposta'
    foreach ($falha in $nomes + @('nenhuma')) {
        $trilha = [Collections.Generic.List[string]]::new()
        $codigo = Invoke-FocoTransacao {
            param($etapa)
            if ($etapa -eq $falha) { throw 'falha simulada' }
            $trilha.Add($etapa)
        } {
            param($concluidas)
            Exigir (($concluidas -join ',') -eq ($trilha -join ',')) 'somente etapas confirmadas'
            $trilha.Add('revertido')
        }
        if ($falha -eq 'nenhuma') {
            Exigir ($codigo -eq 0 -and ($trilha -join ',') -eq ($nomes -join ',')) 'ordem e sucesso'
        } else {
            Exigir ($codigo -eq 10 -and $trilha[-1] -eq 'revertido' -and $trilha.Count -eq (1+$nomes.IndexOf($falha))) "falha em $falha"
        }
    }
    Exigir ((Invoke-FocoTransacao { throw 'falha' } { throw 'preservar' }) -eq 11) 'reversão inconclusiva'
    $arquivo = "$raiz\hosts"
    $texto = "# comentário`r`n127.0.0.1 localhost`n# sem quebra final"
    foreach ($cod in [Text.Encoding]::UTF8, [Text.UTF8Encoding]::new($false),
        [Text.Encoding]::Unicode, [Text.Encoding]::BigEndianUnicode, [Text.Encoding]::UTF32) {
        [IO.File]::WriteAllText($arquivo,$texto,$cod)
        $antes = [IO.File]::ReadAllBytes($arquivo)
        Exigir ((Test-FocoHosts $arquivo) -eq ($cod.CodePage -eq 65001)) "BOM $($cod.WebName)"
        Exigir ([Linq.Enumerable]::SequenceEqual($antes,[IO.File]::ReadAllBytes($arquivo))) 'hosts preservado'
    }
    foreach ($ruim in "#x`0abc", "# FOCO-INICIO", "$texto`n# FOCO-DEV-FIM", "# FOCO-FIM", "+/v8-") {
        [IO.File]::WriteAllText($arquivo,$ruim,[Text.Encoding]::UTF8)
        Exigir (!(Test-FocoHosts $arquivo)) 'marcadores, UTF-7 ou NUL'
    }
    [IO.File]::WriteAllBytes($arquivo,[byte[]](255,254))
    Exigir (!(Test-FocoHosts $arquivo)) 'BOM UTF-16 isolado'
    [IO.File]::WriteAllBytes($arquivo,[Text.Encoding]::Unicode.GetBytes('127.0.0.1 x'))
    Exigir (!(Test-FocoHosts $arquivo)) 'UTF-16 sem BOM'

    $estado = @{ativa=$false;soAgenda=$false;agendaPendente=$false;corrompida=$false;dnsIncompleto=$false;pendencias='';proxima=$null;restanteSegundos=0}
    Exigir (Test-FocoLivre ([pscustomobject]$estado)) 'livre'
    foreach ($campo in @($estado.Keys)) {
        $invalido = $estado.Clone()
        $invalido[$campo] = $true
        Exigir (!(Test-FocoLivre ([pscustomobject]$invalido))) "recusar $campo"
        $invalido.Remove($campo)
        Exigir (!(Test-FocoLivre ([pscustomobject]$invalido))) "campo ausente $campo"
    }
    foreach ($nome in 'dono.txt','servico.lock','referencia.json','lista.json','cotas.json','listas-externas\stevenblack-porn.hosts') {
        [IO.File]::WriteAllText("$dados\$nome",'teste')
    }
    [IO.File]::WriteAllText("$comum\dns-coordenacao.json.lock",'')
    Exigir (Test-FocoDados $dados $comum) 'dados conhecidos com consentimento'
    Exigir (!(Test-FocoDados $dados $comum -Reversao)) 'reversão preserva personalização'
    foreach ($novo in "$dados\lista.json.tmp","$dados\agenda.json.corrompida","$dados\cotas.json.corrompida","$dados\dns-manifesto.json",
        "$dados\listas-externas\outra.hosts","$comum\dns-coordenacao.json","$dados\outro.txt") {
        [IO.File]::WriteAllText($novo,'externo')
        Exigir (!(Test-FocoDados $dados $comum)) 'não descartar arquivo alheio ou pendência'
        Exigir ([IO.File]::ReadAllText($novo) -eq 'externo') 'arquivo preservado'
        [IO.File]::Delete($novo)
    }
    [IO.File]::Delete("$dados\lista.json")
    [IO.File]::Delete("$dados\cotas.json")
    [IO.File]::Delete("$dados\listas-externas\stevenblack-porn.hosts")
    Exigir (Test-FocoDados $dados $comum -Reversao) 'reversão sem personalização'
    [void][IO.Directory]::CreateDirectory("$dados\lista.json")
    Exigir (!(Test-FocoDados $dados $comum)) 'tipo inesperado'
    $iss = [IO.File]::ReadAllText("$PSScriptRoot\..\pessoal.iss")
    Exigir ($iss.Contains('--assistente') -and $iss.Contains('Recuperar conexão e bloqueios')) 'assistente offline'
    foreach ($alvo in 'chrome','edge') {
        foreach ($op in 'registrar','retirar') {
            Exigir ($iss.Contains("--$op $alvo")) "atalho $op $alvo"
        }
    }
    Exigir ($iss -notmatch '\[Registry\]|foco\.piloto|instalar-servico\.ps1') 'sem registro automático ou piloto'
    Exigir ($iss.Contains('PrepareToInstall') -and $iss.Contains('pessoal.ps1')) 'pré-verificação antes de copiar'
    Exigir ($iss.Contains("'ConferirRemocao'") -and $iss.Contains('usUninstall')) 'confirmar antes e depois do diálogo de remoção'
    Exigir (Test-Path "$PSScriptRoot\perfil.runner.ps1") 'ensaio persistente ausente'
    $perfil = Get-Content -Raw "$PSScriptRoot\perfil.runner.ps1"
    Exigir ($perfil -notmatch '--load-extension|--disable-extensions|--remote-debugging|Preferences') 'sem injecao nem edicao direta'
    Exigir ($perfil.Contains('github-hosted') -and $perfil.Contains('GITHUB_ACTIONS') -and $perfil.Contains('--user-data-dir')) 'apenas perfil descartavel'
    foreach ($ps in 'pessoal.ps1','testes\pessoal.runner.ps1','testes\perfil.runner.ps1') {
        $erros = $null
        [void][Management.Automation.Language.Parser]::ParseFile("$PSScriptRoot\..\$ps",[ref]$null,[ref]$erros)
        Exigir (!$erros.Count) "sintaxe $ps $erros"
    }
    'OK: hosts, rede, status, dados, conflitos, reversão, pacote e ponte.'
} finally {
    if ([IO.Directory]::Exists($raiz)) { [IO.Directory]::Delete($raiz,$true) }
}
