# Contexto do projeto — Foco Bloqueador

> Leia antes de qualquer tarefa. O plano completo está em `PLANO.md` (fonte de verdade).
> Última atualização: 16/12/2026 (sessão de planejamento, Opus 5.5).

## O que é
Bloqueador de distrações para o responsável: app Windows 11 (notebook) + app Android. Durante uma sessão de estudo de duração escolhida por ele, bloqueia Instagram, YouTube, pornografia e redes sociais. Sem botão de parar; fora da sessão, nada bloqueado.

## Decisões
| Data | Decisão | Motivo |
|---|---|---|
| 16/12/2026 | Windows: C#/.NET 10 — núcleo puro + serviço SYSTEM + app WPF, conversando por named pipe. | Nativo para serviço/ACL/firewall; testável. |
| 16/12/2026 | Sites no Windows em camadas: hosts (MVP) → políticas de navegador → filtro DNS local com Cloudflare for Families (1.1.1.3) + firewall. | Cada camada sozinha tem furos. |
| 16/12/2026 | Android: Kotlin/Compose, APK fora da Play; VpnService de DNS + AccessibilityService + Device Admin. Device Owner só como "modo forte" opcional. | Sem root e sem apagar o celular. |
| 16/12/2026 | Pornografia: categoria via Cloudflare for Families + lista StevenBlack/hosts (extensão porn, MIT) no filtro DNS, não no hosts. | Lista grande deixa o DNS do Windows lento. |
| 16/12/2026 | **Testes de sistema rodam só no GitHub Actions** (repositório privado, runner Windows descartável). Decisão do usuário. | Windows 11 Home não tem Sandbox; nada pode ficar bloqueado no notebook. |
| 16/12/2026 | Build dev separado (nomes, pastas, máx. 5 min, `destravar-dev`). | Desenvolver sem risco de se trancar. |
| 16/12/2026 | Fluxo: Sonnet 5.5 constrói (teste primeiro + 3 prints + commit), Opus 5.5 revisa em sessão separada, máx. 3 rodadas, depois vai ao usuário. | Decisão do usuário. |
| 16/12/2026 | Sessão de 5 min a 12 h (Q1). | Resposta do usuário. |
| 16/12/2026 | YouTube bloqueado por inteiro; aulas estão no Google Drive, que nunca é bloqueado (Q2). | Resposta do usuário. |
| 16/12/2026 | Telegram **na** lista padrão (site, app Android e Telegram Desktop); LinkedIn e WhatsApp fora (Q3, revista pelo usuário). | Resposta do usuário. |
| 16/12/2026 | Durante a sessão pode **adicionar** itens à lista; remover continua travado (Q4, R3 ajustada). | Resposta do usuário. |
| 16/12/2026 | Celular: Samsung One UI 9, Android 17 (Q6); emulador e targetSdk no Android 17. | Resposta do usuário. |
| 16/12/2026 | Windows: sem exigir conta padrão por enquanto (Q5); o usuário pode decidir depois. | Resposta do usuário. |
| 16/12/2026 | Android em **modo normal**, sem Device Owner (Q7); reavaliar se o modo de segurança virar rota de fuga. | Resposta do usuário. |

| 16/12/2026 | P2–P4 confirmadas (fim em horário fixo, relógio adiantado não encerra, aviso antes de iniciar). | Resposta do usuário. |
| 16/12/2026 | **Modo autônomo** (PLANO 9.1): ninguém pergunta ao usuário; modelo decide tudo, inclusive após a 3ª rodada; decisões em `DECISOES-AUTONOMAS.md`, pendências em `PENDENCIAS.md`; para só em W11/A07 (aparelhos reais). | Usuário vai deixar rodando à noite. |
| 16/12/2026 | Android: build, testes e emulador no GitHub Actions (Linux); nada instalado no notebook. | Rodar à noite sem aceitar licenças nem pedir administrador. |

| 16/12/2026 | **Horários agendados** (R6) pedidos pelo usuário: recursos W12 (Windows) e A08 (Android). Regras H1–H6 decididas pelo Opus: apertar vale na hora; afrouxar é recusado na janela ativa e só vale 24 h depois; sessão e agenda se somam. | Bloquear antes de dormir sem depender de lembrar de iniciar sessão. |

Todas as perguntas e padrões (Q1–Q7, P1–P4) estão decididos. H1–H6 confirmadas pelo usuário (espera de 24 h para afrouxar).

## Estado atual
- F00 aprovado (tag `F00-aprovado`). Repositório privado https://github.com/JoaoPedroAN/foco-bloqueador, workflow `windows.yml` (jobs `unitarios` e `sistema`).
- W01 aprovado (tag `W01-aprovado`). Em `Foco.Nucleo`: `Sessao` (Iniciar/Restaurar/TempoRestante/Ativa/GerarEstado; sem operação de parar), `Limites` (produção 5 min–12 h; dev 1–5 min; `-p:Dev=true` define `DEV`), `Relogios` (+ interfaces `IRelogioMonotonico/Sistema/Rede`, versões reais, `RelogioRedeIndisponivel`), `EstadoSessao`, `RepositorioSessao` (gravação atômica; arquivo ilegível lança `SessaoCorrompidaException`).
- Especificação compartilhada: `especificacao/casos-sessao.json` (22 casos, roteiros de passos; o Android usará o mesmo arquivo).
- Testes: 51 no total (43 em `Foco.Nucleo.Testes`, 8 em `Foco.Sistema.Testes`, 1 deles só no Actions). `Limites_BuildDev_ProvaMaximoDe5Min` lê `FOCO_ESPERA_DEV`: o passo DEV do workflow define `true` e compila com `-p:Dev=true`.
- Demo para print: `dotnet run --project ferramentas/DemoSessao -- 7`.
- **W02 aprovado (tag `W02-aprovado`).** Em `Foco.Nucleo`: `Dominios.Normalizar`, `ItemLista` (domínio / processo Windows / pacote Android), `ListaBloqueio` (grupos com liga/desliga, `Bloqueia`, `ItensAtivos`, `Validar`, JSON), `ListaPadrao` (lê `listas/padrao.json` e `padrao-dev.json`, embutidos no assembly), `ServicoLista` (`Adicionar` aceito, mas recusa item não normalizado; `Salvar` com sessão ativa só se nada foi removido ou desligado; mensagem "Remoção travada até HH:MM" no fuso do aparelho).
- Especificação compartilhada: `especificacao/casos-lista.json` (29 domínios, 7 processos, 7 pacotes e 19 roteiros de edição; o Android usará o mesmo arquivo).
- A trava de remoção olha também categorias, listas externas e busca segura (`TipoItem.Categoria/ListaExterna/Redirecionamento` entram em `ItensAtivos()`): com sessão ativa não dá para desligar, esvaziar nem apagar o grupo Pornografia.
- Lista padrão (`listas/padrao.json`): Instagram, YouTube (inteiro), redes sociais (inclui Telegram: site, app Android e Telegram Desktop), pornografia (categoria Cloudflare + lista StevenBlack + busca segura; sem domínios no hosts). LinkedIn, WhatsApp, e-mail e Google Drive ficam de fora (Q3). O download da lista StevenBlack e a VPN/proxy anti-burla ficam para W09 e W08.
- Demo: `dotnet run --project ferramentas/DemoLista`.
- **W03 construído (rodada 1), aguardando revisão.** `Foco.Nucleo/MontadorHosts.cs` (puro: `Aplicar`/`Remover`/`TemBloco`, bloco `# FOCO-INICIO`…`# FOCO-FIM`, marcadores próprios no build dev; `Remover(Aplicar(x)) == x` byte a byte, inclusive arquivo sem quebra de linha final; órfãos, vários blocos, CRLF/LF misturados; linhas `0.0.0.0 h` e `:: h`; subdomínios `www,m,mobile,api,i,web` só para domínios de 2 rótulos) e `Foco.Servico/AplicadorHosts.cs` (leitura/gravação Latin-1 byte a byte, backup do original, gravação atômica, `ipconfig /flushdns`; **recusa o hosts real fora do Actions** sem `permitirSistemaReal`).
- Testes: 187 em `Foco.Nucleo.Testes` (lógica pura + `AplicadorHosts` em arquivo temporário) e 10 em `Foco.Sistema.Testes` (3 só no Actions). Os 2 de sistema do hosts (`HostsSistemaTestes`) rodam só no runner: bloqueio ativo (instagram/youtube/t.me resolvem como bloqueados, `example.com` não) e hash idêntico ao original depois do fim. Provas do runner em `evidencias/W03/runner/` (inclui `tela-runner.png`).
- Comandos: `dotnet test windows/Foco.sln` (no notebook os de sistema são ignorados).
- Regras de tempo: com o programa ligado, só o contador monotônico conta. Após reinício: com hora da rede, restante = `FimUtc − rede`; **sem rede, o relógio do sistema é ignorado** e a sessão fica `Provisoria` (dura o que faltava ao desligar) até `Ressincronizar(Relogios)` achar a rede (troca da fórmula da seção 3.4, decisão do revisor Opus na rodada 1; a rede só encurta, nunca alonga).
- `RepositorioSessao.Carregar` lança `SessaoCorrompidaException` também para JSON sem campos. **Requisito para o W05:** com arquivo ilegível, manter o bloqueio no máximo 12 h depois da última gravação do arquivo, registrar no log, nunca travar para sempre.
- Sugestão do revisor não aplicada: sessão iniciada sem rede com relógio atrasado (`FimUtc` nasce adiantado); fica para o W05, que terá a rede real.
- Ainda não existe: rede real (hora NTP/HTTP), regra de "já existe sessão ativa" e gravação da lista do usuário em disco (entram no serviço, W05).

## Pendências levadas para o W05 (revisão W01 rodada 2)
- Chamar `Sessao.Ressincronizar(Relogios)` assim que houver hora da rede (cabeçalho `Date` de 3 sites), para a sessão provisória voltar ao normal.
- Tratar `SessaoCorrompidaException` sem soltar o bloqueio e sem travar para sempre (no máximo 12 h depois da última gravação do arquivo), registrando no log.
- Sessão iniciada sem rede com o relógio atrasado: quando a rede aparecer, refazer `FimUtc = horaDaRede + TempoRestante`.
- Persistir a lista do usuário (`ListaBloqueio.ParaJson`) com gravação atômica, como o `sessao.json`; sem arquivo, usar `ListaPadrao.Atual`.
- (Só se a interface precisar) persistir `Provisoria` no `EstadoSessao`.

## Comandos de teste
- Unitários (notebook ou Actions): `dotnet test windows/Foco.sln --filter "Categoria!=Sistema"`
- Todos (no notebook o de sistema fica ignorado): `dotnet test windows/Foco.sln`
- Sistema (só Actions): job `sistema` em `.github/workflows/windows.yml`
- Build dev (limites 1–5 min): `$env:FOCO_ESPERA_DEV="true"; dotnet test windows/Foco.Nucleo.Testes -p:Dev=true --filter "FullyQualifiedName~Limites_BuildDev"`
- Print de saída de teste: `powershell -NoProfile -ExecutionPolicy Bypass -File ferramentas/print-teste.ps1 -Comando "dotnet test windows/Foco.sln" -Saida evidencias/<id>/02-teste-passando.png`
- Baixar evidências do Actions: `gh run download <id> -n evidencias -D evidencias/<id-do-recurso>/runner`
- Android (só Actions, `.github/workflows/android.yml`): `./gradlew testDevDebugUnitTest` e `connectedDevDebugAndroidTest` — *a confirmar em A00*

## Pegadinhas conhecidas
- **hosts no Windows:** com `0.0.0.0` (ou `::`) no hosts, o `getaddrinfo` (navegadores, .NET) falha com "sem dados" em vez de devolver `0.0.0.0`; o `Resolve-DnsName` devolve `0.0.0.0`. Ambos bloqueiam. Testes e provas aceitam as duas formas (log do diagnóstico em `evidencias/W03/diagnostico-hosts-runner.log`).
- **`googlevideo.com` e o Google Drive:** o plano bloqueia `googlevideo.com` (YouTube inteiro, Q2), mas o vídeo do Drive pode usar esse domínio. Não foi possível conferir (precisa abrir um vídeo do Drive com a lista ativa); está em `PENDENCIAS.md`: verificar no W04 ou W09 (runner, Chrome headless, vídeo público do Drive); W11 só como última checagem.
- Testes de sistema **nunca** rodam no notebook (guarda pela variável `GITHUB_ACTIONS`).
- hosts não aceita curinga; navegador guarda DNS em cache (dar `ipconfig /flushdns` e contar com as políticas para abas abertas).
- Android: modo de segurança desativa o app (maior furo sem Device Owner).
- `print-teste.ps1` mede a largura da imagem pela linha mais larga (não use fator fixo); chamar com `[Console]::OutputEncoding` UTF-8 (já feito no script).
- `print-teste.ps1 -Saida` aceita caminho absoluto (antes quebrava; teste de regressão em `ferramentas/testes/print-teste.Tests.ps1`).
- Chrome headless com hosts em `0.0.0.0` não grava captura (`ERR_ADDRESS_INVALID`): a prova do navegador é o texto dessa recusa renderizado em PNG.
- Scripts `.ps1` com acento precisam de UTF-8 **com BOM** (PowerShell 5.1).
- O navegador do app não está logado no GitHub: print da execução é a saída de `gh run view` renderizada por `print-teste.ps1`.
- Windows Actions conta em dobro nos minutos grátis: rodar job de sistema só quando necessário.

## Próximos passos
1. Revisar W03 (rodada 1); depois W05 só quando o orquestrador mandar (modo autônomo, PLANO 9.1).
