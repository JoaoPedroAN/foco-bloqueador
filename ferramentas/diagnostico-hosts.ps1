<# DIAGNÓSTICO (só no runner do Actions, que é descartável): como o Windows resolve nomes do hosts em variantes do bloco. #>
if ($env:GITHUB_ACTIONS -ne 'true') { Write-Error 'Só roda no GitHub Actions.'; exit 2 }
$hosts = "$env:SystemRoot\System32\drivers\etc\hosts"
$original = [IO.File]::ReadAllBytes($hosts)
function Testar($rotulo, $linhas, $nomes) {
    [IO.File]::WriteAllBytes($hosts, $original)
    Add-Content -Path $hosts -Value $linhas -Encoding ascii
    ipconfig /flushdns | Out-Null
    Write-Host "=== $rotulo ($($linhas.Count) linhas)"
    foreach ($n in $nomes) {
        try { $r = [System.Net.Dns]::GetHostAddresses($n) | ForEach-Object { $_.ToString() }; Write-Host ("  {0,-26} -> {1}" -f $n, ($r -join ', ')) }
        catch { Write-Host ("  {0,-26} -> ERRO {1}" -f $n, $_.Exception.InnerException.Message) }
    }
}
$nomes = 'instagram.com','www.instagram.com','m.instagram.com','api.instagram.com','youtube.com','www.youtube.com','t.me','www.t.me'
$base = 'instagram.com','youtube.com','t.me'
$sub = 'www','m','mobile','api','i','web'
$todos = @(); foreach ($b in $base) { $todos += $b; foreach ($s in $sub) { $todos += "$s.$b" } }
$todos = $todos | Sort-Object
Testar 'A) so IPv4, 3 dominios com subdominios' ($todos | ForEach-Object { "0.0.0.0 $_" }) $nomes
Testar 'B) IPv4 + IPv6 (::), 3 dominios' ($todos | ForEach-Object { "0.0.0.0 $_"; ":: $_" }) $nomes
Testar 'C) so www.instagram.com (IPv4)' @('0.0.0.0 www.instagram.com') $nomes
Testar 'D) so www.instagram.com (IPv4 + ::)' @('0.0.0.0 www.instagram.com', ':: www.instagram.com') $nomes
Testar 'E) 127.0.0.1 e ::1' ($todos | ForEach-Object { "127.0.0.1 $_"; "::1 $_" }) $nomes
Testar 'F) so IPv4, com comentario de bloco' (@('# FOCO-INICIO') + ($todos | ForEach-Object { "0.0.0.0 $_" }) + @('# FOCO-FIM')) $nomes
# bloco grande (ordem alfabetica, ~450 linhas) como o do Foco de verdade
$muitos = 1..60 | ForEach-Object { "site$_.com" }; $grande = @(); foreach ($b in $muitos + $base) { $grande += $b; foreach ($s in $sub) { $grande += "$s.$b" } }; $grande = $grande | Sort-Object
Testar 'G) grande (~450 hosts) so IPv4' ($grande | ForEach-Object { "0.0.0.0 $_" }) $nomes
Testar 'H) grande (~450 hosts) IPv4 + ::' ($grande | ForEach-Object { "0.0.0.0 $_"; ":: $_" }) $nomes
Write-Host '=== Resolve-DnsName (A) com o caso B'
[IO.File]::WriteAllBytes($hosts, $original); Add-Content $hosts -Value ($todos | ForEach-Object { "0.0.0.0 $_"; ":: $_" }) -Encoding ascii; ipconfig /flushdns | Out-Null
foreach ($n in 'instagram.com','www.instagram.com') { try { Resolve-DnsName $n -Type A | Format-Table Name,Type,TTL,IPAddress | Out-String | Write-Host } catch { Write-Host "Resolve-DnsName $n -> ERRO $($_.Exception.Message)" } }
[IO.File]::WriteAllBytes($hosts, $original)
