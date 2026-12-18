# Contexto do projeto — Foco Bloqueador

> Leia antes de qualquer tarefa. O plano completo está em `PLANO.md` (fonte de verdade).
> Última atualização: 18/12/2026 (W07 aprovado na rodada 1, tag `W07-aprovado`; W04 rodada 2 com R4 pendente e proposta de bloqueio para produção).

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
| 17/12/2026 | **Orquestração migrou para o T3 Code** (threads): implementação num subagente e revisão em thread separada, com as regras do PLANO 9.1 e da seção 4 mantidas. | Usuário aprovou a orquestração autônoma T3. |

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
- **W03 aprovado (tag `W03-aprovado`).** `Foco.Nucleo/MontadorHosts.cs` (puro: `Aplicar`/`Remover`/`TemBloco`, bloco `# FOCO-INICIO`…`# FOCO-FIM`, marcadores próprios no build dev; `Remover(Aplicar(x)) == x` byte a byte, inclusive arquivo sem quebra de linha final; órfãos, vários blocos, CRLF/LF misturados; linhas `0.0.0.0 h` e `:: h`; subdomínios `www,m,mobile,api,i,web` só para domínios de 2 rótulos) e `Foco.Servico/AplicadorHosts.cs` (leitura/gravação Latin-1 byte a byte, backup do original, gravação atômica, `ipconfig /flushdns`; **recusa o hosts real fora do Actions** sem `permitirSistemaReal`).
- Testes: 187 em `Foco.Nucleo.Testes` (lógica pura + `AplicadorHosts` em arquivo temporário) e 10 em `Foco.Sistema.Testes` (3 só no Actions). Os 2 de sistema do hosts (`HostsSistemaTestes`) rodam só no runner: bloqueio ativo (instagram/youtube/t.me resolvem como bloqueados, `example.com` não) e hash idêntico ao original depois do fim. Provas do runner em `evidencias/W03/runner/` (inclui `tela-runner.png`).
- Comandos: `dotnet test windows/Foco.sln` (no notebook os de sistema são ignorados).
- **W05 aprovado (tag `W05-aprovado`).** `Foco.Servico` virou o serviço do Windows (`Microsoft.Extensions.Hosting.WindowsServices` 10.0.0): `MotorServico` (sessão + lista em `sessao.json`/`lista.json` atômicos, hosts reaplicado/removido a cada 5 s, hora da rede), `ProcessadorComandos` + `ServidorPipe` (named pipe com ACL; comandos `status`, `iniciar-sessao`, `ler-lista`, `adicionar-a-lista`, `salvar-lista`; qualquer outro, inclusive `parar`, é `comando_desconhecido`), `RelogioRedeHttp` (mediana do cabeçalho Date de 3 sites, mínimo 2 que concordem), `LimitadorDeTentativas`, `LogArquivo`. No núcleo: `ConfigServico`, `ClientePipe`, `RepositorioLista`, `EstadoSessao.IniciadaSemRede` e `Sessao.ReancorarFim`.
- Pendências do W01 resolvidas: `Ressincronizar` roda a cada tick quando a sessão é provisória; sessão iniciada sem rede refaz `FimUtc = hora da rede + restante` (e, ao reiniciar com rede, não termina cedo); `sessao.json` ilegível mantém o bloqueio por no máximo 12 h depois da última gravação (arquivo ruim guardado como `.corrompido`, log); lista gravada com troca atômica (arquivo ruim vira `.corrompida`, usa a lista padrão).
- Rodada 2 do W05: `MotorServico.Carregar()` só marca como carregado após ler com sucesso, sem arquivo ou arquivo corrompido; `IOException`/`UnauthorizedAccessException` sobem e o ciclo seguinte tenta de novo (nunca solta o bloqueio nem sobrescreve o `sessao.json` travado). Teste `Servico_SessaoJsonTravadoAoReiniciar_NaoSoltaOBloqueio`.
- Parar o serviço NÃO tira o bloqueio (a sessão segue gravada); o próximo início reaplica. `Program.cs` recusa rodar na mão (só como serviço ou no Actions). `ferramentas/instalar-servico.ps1` recusa fora do Actions (`-InstalarDeVerdade` é só do instalador final).
- Testes: 227 em `Foco.Nucleo.Testes`; 17 em `Foco.Sistema.Testes` (10 só no Actions: guarda, 2 do hosts, 7 do serviço). O job `sistema` publica o serviço em build DEV (`-p:Dev=true`, sessões de 1 min) e o workflow exige `Passed: 11` (eram 10 no W05). Medido no runner: serviço morto com `taskkill` voltou em 1,5 s.
- Regras de tempo: com o programa ligado, só o contador monotônico conta. Após reinício: com hora da rede, restante = `FimUtc − rede`; **sem rede, o relógio do sistema é ignorado** e a sessão fica `Provisoria` (dura o que faltava ao desligar) até `Ressincronizar(Relogios)` achar a rede (troca da fórmula da seção 3.4, decisão do revisor Opus na rodada 1; a rede só encurta, nunca alonga).
- `RepositorioSessao.Carregar` lança `SessaoCorrompidaException` também para JSON sem campos. No W05: com arquivo ilegível, o bloqueio fica no máximo 12 h depois da última gravação, com log; nunca trava para sempre.
- Sugestão do revisor da rodada 1 (sessão iniciada sem rede com relógio atrasado): resolvida no W05 com `IniciadaSemRede` + `ReancorarFim` (o fim é refeito com a hora da rede).
- O W05 resolveu o que faltava do W01: rede real (hora HTTP), gravação da lista do usuário em disco e serviço completo (aprovado).
- **W06 aprovado na rodada 3 (tags `W06-aprovado` e `mvp-windows` em `4590b9f`).** Interface WPF (`Foco.App`, net10.0-windows): abas Sessão e Lista; escolher duração (atalhos 25/50/90/120 min + campo de minutos, limites do build), confirmação "Não será possível parar até HH:MM" (só depois dela algo é enviado), contagem regressiva 00:00:00 e "Bloqueio até HH:MM"; **nenhum botão de parar/cancelar/encerrar** ("Voltar" só desfaz a escolha antes de começar); lista: durante a sessão só "Adicionar" fica habilitado (Remover e grupos desabilitados). Bandeja com tempo restante, instância única, fechar a janela com sessão ativa só esconde. Texto e regras vivem em ViewModels puros no núcleo (`Foco.Nucleo/Interface`: `StatusViewModel`, `InicioViewModel`, `ListaViewModel`, `PrincipalViewModel`, `IClienteServico`).
- Cliente do cano: `ClienteServico.Para(cfg)` confere que o dono do cano é o processo do serviço (`GetNamedPipeServerProcessId` x `sc queryex`, `ServicoWindows.PidDoServico`) ANTES de enviar qualquer byte; impostor gera `ServidorDoPipeInvalidoException` e a tela diz "não é o serviço do Foco". `ServidorPipe.CriarSeguranca()` é pública e a ACL é testada (nega rede primeiro; usuários só leem/escrevem).
- Testes do W06: 264 em `Foco.Nucleo.Testes`, 7 em `Foco.App.Testes` (peças de UI Automation sem mostrar janela; regex proíbe botões de parar; PNG local "serviço indisponível"), 18 em `Foco.Sistema.Testes` (11 só no Actions; novo: janela real, sessão, serviço parado, impostor, serviço voltou). Workflow publica o app DEV (`app-dev`, `FOCO_APP_EXE`) e exige 11 testes de sistema.
- Pegadinhas do W06: o SDK WPF remove os usings implícitos `System.IO`/`System.Net.Http` (declarados no csproj); `UseWindowsForms` (bandeja) cria conflito `Application` (usings de Forms/Drawing removidos); `UIElementAutomationPeer` só enxerga painéis `Visible` pelo caminho visual (teste usa `EstaVisivel`).
- Rodada 2 do W06 (provas): `TextoBandeja` puro + PNG do ícone (`03c`), PNGs da aba Lista durante/fora da sessão (`03d`/`03e`), regressão `Ferramentas_CapturarTela_RespeitaCaminhoAbsolutoEmSaida`, menu da bandeja varrido no teste de botão de parar. Testes: 276 + 9 + 18 (11 só no Actions).
- Rodada 3 do W06: vazamento de HICON da bandeja corrigido (`DestroyIcon`), teste de regressão por `GetGuiResources` (1.000 trocas, margem 20), tratador de erros não capturados com `app.log`. Pegadinha: `Icon.FromHandle` NÃO assume a posse do HICON de `GetHicon()`.
- Aprovação do W06 (rodada 3, parecer `revisoes/W06-rodada3.md`): código `4590b9f`, Actions 50075422694 verde (`unitarios` e `sistema`; 11 testes de sistema passando). Testes locais: **297 aprovados, 0 falhas** (276 Núcleo, 14 App, 7 Sistema não-sistema). Tags `W06-aprovado` e `mvp-windows` no commit de código aprovado.

### W12 — Horários no Windows, histórico da rodada 1 (reprovada)
- Código `8acae61`, testes vermelhos contra a base `ceb5e60` em `3eebc46`. Provas em `evidencias/W12/`. O log 01 mostra a recusa de salvar-agenda na base. 01b e 01c registram quatro regressões encontradas durante a implementação. 02 e 02b mostram as execuções locais. 03 é a aba real do WPF renderizada em memória com cliente de teste.
- Uso na aba **Horários** — escolha os dias de início, início e fim em HH:mm, marque Ligado e adicione. Selecione uma linha para editar ou apagar. A tela separa a agenda vigente da proposta e permite desfazer a redução. A aba Sessão e a bandeja mostram a próxima janela. Enquanto só o horário está ativo é possível iniciar uma sessão manual.
- `especificacao/casos-agenda.json` contém 28 cenários para Windows e A08. Dias ISO 1–7, início incluído e fim excluído. `Agenda` calcula a cobertura de cada minuto da semana no fuso do aparelho, os limites e a soma com a sessão. O prazo vale em tempo absoluto. Novos minutos entram imediatamente. A espera incide sobre perda de cobertura.
- Serviço — `agenda.json` atômico, `ler-agenda`, `salvar-agenda` (apenas horários) e `cancelar-pendencia`. O serviço define o prazo. A cada ciclo e na inicialização, soma agenda e sessão para aplicar a lista ou restaurar o hosts. Relógio injetado por arquivo só em DEV. Sem rede ao reiniciar, o tempo desligado fica sem crédito até a rede voltar. Um arquivo ilegível fica preservado como .corrompida e os horários precisam ser refeitos.
- Testes locais da rodada — 344 passaram (320 núcleo, 17 app e 7 sem categoria de sistema no projeto Sistema). Desses, 48 são específicos de agenda. O teste antigo de captura de tela ficou exclusivo da execução remota nesta rodada.

- [Actions 50156858448](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50156858448) passou no código `8acae61` com 345 unitários, o teste adicional de limites DEV e 13 testes de sistema, incluindo os dois da W12. `02c-actions` registra os jobs. Em `runner/03b-agenda-bloqueada` o serviço reiniciado bloqueou instagram.com às 22h simuladas. Em `runner/03c-agenda-liberada` o domínio voltou às 06h e o hash do hosts era o original. O teste reinicia o serviço, sem reiniciar o Windows. Foram conferidos os 39 arquivos do artefato contra novo download. `02d-isolamento-dev.log` registra a verificação do nome do arquivo de relógio nas DLLs locais padrão e DEV.

### W12 — Horários no Windows, aprovado na rodada 2 (tag `W12-aprovado` em `d3ccb00`, parecer `revisoes/W12-rodada2.md`)

- Testes primeiro em `f331868` sobre `d63acc0` (16 falhas reproduzidas). Correção em `c15a5a9`. Detalhes em `revisoes/W12-resposta-rodada1.md`. Provas em `evidencias/W12/rodada2-*`.
- A agenda precisa deixar algum intervalo livre na semana, inclusive na união em vigor durante as 24 h. Um minuto é suficiente. A especificação compartilhada (`especificacao/casos-agenda.json`) tem **31 casos** preservados para A08. H3 permanece igual.
- Arquivo antigo integral em vigor fica em quarentena. Se só a pendência for inválida, o serviço preserva a agenda válida. Uma falha de conexão deixa de aparecer após reconectar. O ciclo da agenda usa a hora em cache enquanto válida.
- [Actions 50161866942](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50161866942) passou em `c15a5a9` com 361 unitários, 1 teste DEV adicional e 13 de sistema. Aprovado na rodada 2 (`f5a1007`).

### W07 — Bloqueio de apps no Windows, aprovado na rodada 1 (tag `W07-aprovado` em `3698e71`, parecer `revisoes/W07-rodada1.md`)
- Testes vermelhos antes em `0b26d83` (`evidencias/W07/01-teste-falhando.{log,png}`), implementação em `cabdf21`, regressão antes da correção em `e2266bb` (`01b-regressao-falhando.{log,png}`) e correção final em `1001faf`.
- `Foco.Nucleo`: `ItemLista` passou a aceitar também `store:<PackageFamilyName>` em `ProcessoWindows` (preservando os casos compartilhados de `casos-lista.json`), `ListaBloqueio` ganhou `BloqueiaPacoteStore` e `SemProcesso`, `ProcessosProtegidos` + `AnalisadorEditor` isolam todas as 8 categorias protegidas (Foco, sistema, segurança, administração, acessibilidade, outros usuários, hosts compartilhados e navegadores) e proteção contra perda de dados em editores com documentos abertos; `MonitorProcessos` toma decisões puras testáveis com identificação exata, R3/R4 e revalidação de sessão e identidade antes de agir.
- `Foco.Servico`: `SistemaProcessosWindows` consulta handles (`QueryFullProcessImageNameW`, `GetPackageFamilyName`, `GetProcessTimes`, SID e linha de comando via `NtQueryInformationProcess`), revalida identidade no handle antes de encerrar e usa auxiliar `--fechar-editor-seguro` na sessão do usuário para verificar janelas e enviar `WM_CLOSE` sem nunca forçar editores. `Trabalhador` monitora processos a cada 1 s em laço separado do `Tick` (5 s / HTTP). `ProcessadorComandos` expõe `ultimoBloqueioApp` no `status` (nenhum comando arbitrário de processo aceito).
- `Foco.App`: `AvisoBloqueioViewModel` + `JanelaAviso` exibem notificação visível `"Bloqueado até HH:MM"` (sem transparência em camadas nem sair da área de trabalho), `App.xaml.cs` consulta a cada 1 s e a aba Lista passou a exibir, adicionar e remover apps (respeitando R3/R4 e bloqueando adição de protegidos).
- **Store (Instagram/TikTok):** verificação somente leitura no runner (`Get-AppxPackage`, sem aceitar termos/licenças) não encontrou pacotes; identificadores registrados como **não confirmados** (não inventados em `listas/padrao.json`; pendente em `PENDENCIAS.md` para W11).
- **Testes locais (Release, sem Sistema nem CapturarTela):** **416 aprovados, 0 falhas** (`385` Núcleo + `23` App + `8` Sistema não-sistema) + `Limites_BuildDev` + PNGs em memória (`evidencias/W07/interface/03-aviso-bloqueio.png`).
- **Actions [50174706920](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50174706920) (SHA `1001faf`):** `unitarios` verde (`417` = `386` Núcleo com `Ferramentas_CapturarTela` + `23` App + `8` Sistema não-sistema + 1 DEV) e `sistema` verde (`16` testes de sistema passando, 0 falhas): `notepad.exe` vazio encerrado em **0,99 s** (≤ 3 s) na sessão manual e na janela agendada, aviso `"Bloqueado até 22:47"` visível em `evidencias/W07/runner/03-notificacao-runner.png`, app livre (`ping.exe`) intacto e nada encerrado fora do bloqueio.
- **Ressalvas leves da revisão (não bloqueantes):** os 4 itens leves apontados em `revisoes/W07-rodada1.md` (PWAs sob `wwahost.exe`/`msedge*`, cooldown de `--fechar-editor-seguro`, defesa em profundidade no auxiliar e recusa de protegido no pipe) estão registrados em `PENDENCIAS.md`.

### W04 — Políticas de navegador no Windows (rodada 2)

- A revisão da rodada 1 reprovou a liberação na instância aberta do Chromium e pediu cobertura real de Edge e Firefox. Ver [parecer da rodada 1](revisoes/W04-rodada1.md) e [resposta da rodada 2](revisoes/W04-resposta-rodada1.md).
- A rodada 2 solicita recarga das políticas de computador após mutações em Aplicar/Reverter, publica o manifesto inicial por arquivo temporário e persiste a criação de cada grupo de chaves imediatamente. Se a gravação falhar, tenta desfazer as chaves recém-criadas que continuem vazias. Também recusa sobrescrever tipos de Registro sem suporte a restauração e rejeita entradas inválidas em WebsiteFilter.Block.
- A sequência teste-primeiro está nos logs em evidencias/W04. A validação local da rodada 2 passou **437** testes Release e **1** DEV, com sistema e captura excluídos.
- Abas ociosas mantêm o DOM carregado. O teste de Chromium exige o erro de política ao navegar ou recarregar na mesma aba. O limite do Firefox para instâncias abertas e a prova do Brave em W11 foram encaminhados ao revisor conforme o §9.1 do plano.
- **Actions [50200920284](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50200920284)**, SHA `d27166d`. Unitários **438 + 1 DEV** aprovados. Sistema **20/22**. Chrome e Edge bloquearam por política na aba aberta, mantendo o bloqueio após a reversão (Chrome 14,2 s e Edge 14,3 s medidos) e nos controles de atualização/limpeza. Firefox leu o policies.json real e liberou ao iniciar um novo processo. Brave segue para W11.
- **R4 é bloqueante.** Proposta ao revisor (§9.1) de manter W04 fora da produção até comprovar liberação automática. Os testes estritos continuam expondo as duas falhas. As duas notificações oficiais retornaram sucesso, e os logs registram cada navegação. Evidências em `evidencias/W04/rodada2-runner/50200920284/`.

- **Histórico da rodada 1**
- Testes vermelhos antes em `15b3b93` (`evidencias/W04/01-teste-falhando.{log,png}`), implementação inicial em `59e1005`, regressão vermelha antes da correção em `d497edb` (`01b-regressao-falhando.{log,png}`) e correções em `bb9b651` + `77f7318` (`02-teste-passando.{log,png}`).
- `Foco.Nucleo/MontadorPoliticas.cs` (puro): gera e reverte regras de `DnsOverHttpsMode="off"` + `URLBlocklist` para Chrome, Edge e Brave (`HKLM\SOFTWARE\Policies\...`) e `DNSOverHTTPS` (`Enabled: false, Locked: true`) + `WebsiteFilter.Block` (`*://*.dominio/*`, limite de 1.000 padrões) para `policies.json` do Firefox (e Registro HKLM se `SOFTWARE\Policies\Mozilla\Firefox` já existir). Preserva políticas prévias, tipos/valores distintos, exceções e alterações externas sem enfraquecer restrições existentes.
- `Foco.Servico/AplicadorPoliticas.cs`: `RegistroWindowsPoliticas` (guarda contra rodar fora do serviço/Actions; limpeza segura de chaves-pai vazias do fornecedor) + manifesto atômico `politicas-manifesto.json` + isolamento por navegador contra falha parcial + integração em `MotorServico` (sessão manual, agenda, sobreposição H4, adição R3, reinício e reaplicação a cada `Tick`) sem encerrar navegadores do usuário.
- **Comportamento e limitações observadas por navegador:**
  - **Chrome (`evidencias/W04/runner/03-chrome-bloqueado-politica.png`, `03b-chrome-politicas-ativas.png`, `politicas-chrome-resumo.log`):** ao aplicar com o navegador aberto, uma aba parada já carregada permanece renderizada até navegação/reload; ao recarregar ou abrir navegação, bloqueia com `net::ERR_BLOCKED_BY_ADMINISTRATOR` (`"This page is blocked"`, distinto de `ERR_ADDRESS_INVALID` do hosts). Ao reverter, uma nova instância abre imediatamente (`voltouNovaInstancia: True`), enquanto a instância já aberta não limpou `URLBlocklist` em 16,4 s sem `Reload policies` em `chrome://policy` (`voltouDinamico: False`, `voltouAposReloadPolitica: True`).
  - **Edge e Brave:** seguem o mesmo mecanismo Chromium (`URLBlocklist` + `DnsOverHttpsMode` em HKLM; no runner `Edge=SIM`, `Brave=NAO`).
  - **Firefox (`Firefox=SIM` no runner):** `policies.json` em `C:\Program Files\Mozilla Firefox\distribution\policies.json` é aplicado/removido sem resíduos; o Firefox lê `policies.json` na inicialização (sem hot-reload em instâncias abertas) e prioriza o Registro caso `HKLM\SOFTWARE\Policies\Mozilla\Firefox` exista.
- **Pendência W02 (`googlevideo.com`):** no runner (`politicas-w02-drive-diagnostico.log`), `drive.google.com` seguiu liberado (redireciona a `accounts.google.com` sem login), enquanto `youtube.com` e `r1---sn-test.googlevideo.com` foram bloqueados por `URLBlocklist`. Limitação de prova (nenhum vídeo público de aula sem login/dados pessoais no runner) ≠ falha funcional; pendência mantida em `PENDENCIAS.md` para W09/W11 sem alterar `listas/padrao.json`.
- **Testes locais (Release, sem Sistema nem CapturarTela):** **430 aprovados, 0 falhas** (`399` Núcleo + `23` App + `8` Sistema não-sistema) + `1` DEV (`Limites_BuildDev_ProvaMaximoDe5Min`).
- **Actions [50186187094](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50186187094) (SHA `77f7318`):** `unitarios` verde (**431** = `400` Núcleo com `Ferramentas_CapturarTela` + `23` App + `8` Sistema não-sistema + `1` DEV) e `sistema` verde (**20** testes de sistema passando, 0 falhas).

## Pendências para recursos futuros
- (interface) persistir `Provisoria` no `EstadoSessao` só se a interface precisar; o W06 não precisou (o status do pipe informa `provisoria`).
- (W10/W11) o `instalar-servico.ps1` usa `-InstalarDeVerdade` para o instalador definitivo (produção: pasta `ProgramData\Foco`, cano `foco-servico`, build sem `-p:Dev=true`).
- Ainda não testado: reinício REAL do Windows (no runner só se simula com `sc stop`/`sc start` e `taskkill`); sessão e hosts continuam gravados em disco, mas o religar do boot só se prova no W11.
- Qualquer administrador pode parar o serviço (`sc stop`) e apagar o bloco do hosts à mão: o serviço só reaplica quando volta. Endurecer (ACL do serviço, tarefa agendada de vigia) é assunto do W08/W11.
- Pipe squatting (resolvido no W06): o cliente confere o dono do cano (`GetNamedPipeServerProcessId` x `sc queryex`) antes de enviar; impostor gera `ServidorDoPipeInvalidoException`. ACL do cano testada (`ServidorPipe.CriarSeguranca`).
- Log do serviço (`servico.log`) é UTF-8 sem BOM; ao ler no PowerShell 5.1 use `-Encoding UTF8` (nos prints os acentos saem trocados).

## Comandos de teste
- Unitários locais sem ler a tela: `dotnet test windows/Foco.sln --filter "Categoria!=Sistema&FullyQualifiedName!~Ferramentas_CapturarTela"`
- Somente agenda local: `dotnet test windows/Foco.sln --filter "Categoria!=Sistema&FullyQualifiedName!~Ferramentas_CapturarTela&FullyQualifiedName~Agenda"`
- Sistema (só Actions): job `sistema` em `.github/workflows/windows.yml`
- Build dev (limites 1–5 min): `$env:FOCO_ESPERA_DEV="true"; dotnet test windows/Foco.Nucleo.Testes -p:Dev=true --filter "FullyQualifiedName~Limites_BuildDev"`
- Print de saída de teste: `powershell -NoProfile -ExecutionPolicy Bypass -File ferramentas/print-teste.ps1 -Comando "dotnet test windows/Foco.sln --filter 'Categoria!=Sistema&FullyQualifiedName!~Ferramentas_CapturarTela'" -Saida evidencias/<id>/02-teste-passando.png`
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
- Chamada do pipe que dá `falha_interna` no serviço de verdade: veja `C:\\ProgramData\\FocoDev\\servico.log` (no runner, copiado para `evidencias/.../servico.log`). Já pegou um estouro de `TimeSpan` que só aparecia ligado ao Program.cs.
- Testes de sistema do serviço são sequenciais (coleção `Sistema`) e esperam o fim da sessão de 1 min antes de desinstalar: o runner leva ~7 min.
- Scripts `.ps1` com acento precisam de UTF-8 **com BOM** (PowerShell 5.1).
- O navegador do app não está logado no GitHub: print da execução é a saída de `gh run view` renderizada por `print-teste.ps1`.
- Windows Actions conta em dobro nos minutos grátis: rodar job de sistema só quando necessário.

## Fluxo vigente (T3) e limites
- **Orquestrador:** T3 Code, em threads. A implementação roda num subagente e a revisão numa thread separada (revisor diferente de quem construiu); cada rodada termina em commit e a revisão compara `git diff <tag-anterior>..HEAD`. Máximo de 3 rodadas; sem aprovação, vale o PLANO 9.1 (aceitar com pendência, simplificar ou bloquear).
- **Continuam valendo:** testes de sistema só no Actions; nada de serviço de produção nem instalação no notebook; nada de push para repositório público; sem force push; parar em W11/A07 (aparelhos reais); decisões fora do plano em `DECISOES-AUTONOMAS.md` e pendências em `PENDENCIAS.md`.
- **Custo:** Windows conta em dobro; mudanças só de documentação usam `[skip ci]` no commit para não disparar o workflow. Revisão externa por outras IAs continua opcional (`AGENTS.md`).
- **Git:** tags de aprovação são leves e nunca substituídas; push só do `master` e das tags do recurso aprovado.

## Próximos passos
1. Revisão independente da rodada 2 da W04 pelo orquestrador T3, comparando com `W07-aprovado` e avaliando as propostas do §9.1.
2. Instalação real no notebook continua só em W10/W11.
