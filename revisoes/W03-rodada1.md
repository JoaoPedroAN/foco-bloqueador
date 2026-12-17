# Revisão W03, rodada 1 (Opus 5.5, revisor)

**Veredito: APROVADO** (sem correções; sugestões no fim)

## O que conferi
- **Diff** `32a67a0..389bb17`, 8 commits:
  - `MontadorHosts` (puro, no `Foco.Nucleo`): bloco entre `# FOCO-INICIO` e `# FOCO-FIM`, idempotente, preserva o que já existe, remove bloco órfão, "fim" solto e blocos repetidos, expande subdomínios comuns e usa marcas dev e produção separadas.
  - `AplicadorHosts` (no `Foco.Servico`): backup do original, gravação atômica com `File.Replace` (que preserva a permissão do arquivo), `ipconfig /flushdns`.
- **Diagnóstico temporário** (`e8c5bf1`): o `diagnostico-hosts.yml` e o `diagnostico-hosts.ps1` não existem mais na árvore final (só resta o `windows.yml`). O log do diagnóstico ficou em `evidencias/W03/`, o que é útil.
- **Teste veio antes:**
  - `b049bfa` traz só os testes. O print 01 (local) e o `01b-actions-vermelho` (Actions 49960173201) mostram erro de compilação porque `MontadorHosts` e `AplicadorHosts` não existiam.
  - Nessa execução o job `sistema` foi pulado (o build falhou antes), então os testes de sistema não chegaram a ficar vermelhos no runner. Mesmo assim, as execuções `e239e0d` e `22049be`, com código, ficaram vermelhas por motivo real (o "sem dados" do Windows) antes da correção. Aceito.
- **Os testes que o plano pede existem:**
  - unitário `MontadorHosts_AplicarERemover_RestauraOriginalByteAByte`, com 14 originais (só LF, CRLF e LF misturados, sem quebra no fim, vazio, BOM, acentos, tab, "FOCO" fora de marcador), mais 300 arquivos aleatórios e órfão, idempotência e troca de lista;
  - sistema `Hosts_InstagramResolveParaZero_EnquantoAtivo` e `Hosts_DepoisDoFim_ResolveNormal`.
- **Testes no notebook** (`dotnet test windows/Foco.sln --filter "Categoria!=Sistema"`): 194 passaram (187 + 7), nenhum falhou.
- **Actions final** 49963453764 (`6ec7d36`): verde nos dois jobs. O passo de garantia agora exige `Passed: 3` no job `sistema` (a guarda e os 2 do hosts), e o `sistema.log` mostra os 3 passando.
- **Notebook intacto:** conferi `C:\Windows\System32\drivers\etc\hosts`, com 0 linhas com "FOCO". O teste unitário `AplicadorHosts_RecusaOHostsDeVerdadeForaDoActions` só monta o objeto com o caminho real e não grava nada.
- **Segurança:** nenhum segredo. O hosts real só é tocado pelos testes de sistema, que são ignorados fora do Actions.

## Os 13 prints (abri todos)
| Print | O que mostra | Confere? |
|---|---|---|
| `01-teste-falhando` | compilação falha: `MontadorHosts`/`AplicadorHosts` não existem | sim |
| `01b-actions-vermelho` | Actions 49960173201 vermelho no Build, `sistema` pulado | sim (ver acima) |
| `02-teste-passando` | 187 e 7 aprovados, 3 ignorados (os de sistema) | sim |
| `03-recurso-funcionando` | `Resolve-DnsName` de `instagram.com` e `www.instagram.com` ⇒ `0.0.0.0` no runner | sim (é o mesmo PNG do `hosts-2`) |
| `04-execucao-actions` | 49963453764 verde | sim |
| `runner/hosts-1-bloco-no-arquivo` | marcas FOCO, cabeçalho, as 6 primeiras linhas (9gag, cdninstagram) e 474 linhas no arquivo | parcial: **não mostra instagram nem youtube**, como o construtor avisou. A prova do bloqueio está no `hosts-2` e nas asserções do teste (instagram, www, m, youtube, www.youtube e t.me bloqueados; example.com livre) |
| `runner/hosts-2-resolve-ativo` | `0.0.0.0` para instagram e www.instagram | sim |
| `runner/hosts-3-chrome-instagram-ativo` | Chrome headless: `Page load failed: net::ERR_ADDRESS_INVALID` | sim (texto da recusa, porque o Chrome não gera captura de uma página que falha); tem "cÃ³digo" com acento estragado |
| `runner/hosts-4-resolve-depois-do-fim` | `instagram.com A 60 57.145.2.34` (endereço real) | sim (o construtor não tinha aberto; eu abri e confere) |
| `runner/hosts-5-hash-igual-ao-original` | SHA-256 do hosts igual ao do backup, `identicos: True`, 0 linhas com FOCO | sim: é a prova byte a byte no sistema |
| `runner/sistema` | 3 testes de sistema passando | sim |
| `runner/tela-runner` | área de trabalho do runner | sim |

## Os pontos pedidos pelo orquestrador
- **Gravação em Latin-1:** aprovada. Latin-1 mapeia cada byte de 0 a 255 para um caractere e de volta, sem perda, e o bloco do Foco é só ASCII. O `hosts-5` prova o hash idêntico no Windows real. O sinal `(acrescentou quebra de linha)` resolve o caso de arquivo sem quebra no fim.
- **Subdomínios fixos e linhas `::`:** aprovados. Com `www, m, mobile, api, i, web` e IPv6, são 474 linhas, longe do problema de hosts gigante que o plano evita. Subdomínios aleatórios (vídeo do YouTube, CDNs) ficam para o filtro DNS do W09, como o plano já diz.
- **Aceitar "sem dados" ou `0.0.0.0`:** aprovado. O diagnóstico do runner mostra que o .NET (getaddrinfo) devolve "no data" e o `Resolve-DnsName` devolve `0.0.0.0`. Há controle negativo (`example.com` tem de resolver; no outro teste, instagram volta a resolver com endereço real) e o teste exige `0.0.0.0` no `Resolve-DnsName`. Ver a sugestão 1 sobre `HostNotFound`.
- **`AplicadorHosts` recusa o hosts real fora do Actions:** o desenho **não impede** o serviço real. O W05 e o W11 passam `permitirSistemaReal: true` no construtor e funcionam. Esquecer o parâmetro dá erro na hora (falha visível, não silenciosa). Mas os próprios testes de sistema passam `permitirSistemaReal: true`, então essa trava não protege justamente os testes que mexem no hosts: quem protege é só o `[FatoSistema]` (que basta e é a regra do plano). Ver a sugestão 2.
- **Bug do `print-teste.ps1`:** a correção está certa (`-Saida` absoluto não é mais colado à pasta atual) e tem teste de regressão em `print-teste.Tests.ps1`, que roda pelo xUnit.

## Sugestões (não bloqueiam)
1. **`EstaBloqueado`** (`HostsSistemaTestes.cs`): aceitar só `SocketError.NoData`, que foi o que o diagnóstico observou. `HostNotFound` também seria aceito se o DNS do runner caísse, e aí o teste passaria sem provar o bloqueio. O controle com `example.com` reduz esse risco, mas o filtro fica mais honesto.
2. **Testes de sistema do hosts:** usar o construtor sem `permitirSistemaReal` (deixar a variável `GITHUB_ACTIONS` liberar). Assim a trava do `AplicadorHosts` vira uma segunda camada real, além do `[FatoSistema]`, e a frase da decisão autônoma ("garante que nenhum teste local mexa no hosts") passa a ser verdadeira. Reservar `permitirSistemaReal: true` para o serviço (W05).
3. **Print `hosts-1`:** trocar o `-Context 0,6` por uma busca das linhas de `instagram.com`, `youtube.com` e `t.me` (ex.: `Select-String 'instagram.com|youtube.com|t.me'`), para o print mostrar o que importa.
4. **Acento no log do Chrome** ("cÃ³digo"): gravar o `.png.log` com BOM (`new UTF8Encoding(true)`) ou ler com `-Encoding UTF8`.
5. **Hosts em UTF-16** (raro): hoje viraria um arquivo misto durante a sessão (a remoção continua exata). Detectar o BOM `FF FE` e, nesse caso, recusar com mensagem clara ou gravar em UTF-16.
6. Aviso xUnit2013 em `MontadorHostsTestes.cs:102`: usar `Assert.Single`.
