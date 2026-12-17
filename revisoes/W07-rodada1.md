# W07: revisão, rodada 1

**APROVADO.** A entrega da W07 cumpre integralmente o objetivo do `PLANO.md` §6 (W07) e as regras R1–R6, P1–P4, H1–H6, §4 e §9.1: processos listados são encerrados em até 3 s (medido **0,99 s** no runner) tanto em sessão manual quanto em janela agendada, com aviso visível `"Bloqueado até HH:MM"`, apps livres preservados, nada encerrado fora do bloqueio (R4), adição ativa durante a sessão e remoção travada (R3), proteções funcionais robustas contra encerramento indevido e perda de dados em editores, além de fluxo teste-primeiro e provas completas no GitHub Actions (`50174706920`, verde no SHA `1001faf`).

- **Escopo revisado:**
  - Diferencial completo: `W12-aprovado..3698e71` (base de trabalho `f5a1007`):
    - `0b26d83` — testes vermelhos prévios antes da implementação (5 falhas reproduzidas: 3 em `Foco.Nucleo.Testes` e 2 em `Foco.App.Testes`) + `evidencias/W07/01-teste-falhando.{log,png}`;
    - `cabdf21` — implementação de `MonitorProcessos`, `ProcessosProtegidos`, `AnalisadorEditor`, `SistemaProcessosWindows`, integração no serviço (`MotorServico`, `Trabalhador`, `ProcessadorComandos`, `Program`), suporte a `store:<PackageFamilyName>` em `ItemLista`/`ListaBloqueio`, `AvisoBloqueioViewModel`, `JanelaAviso`, aba Lista com apps e 3 testes de sistema;
    - `e2266bb` — teste de regressão vermelho antes da correção (`W07_Regressao_JanelaAviso_OpacaEPadraoDeTamanho`) + `evidencias/W07/01b-regressao-falhando.{log,png}`;
    - `1001faf` — correção de opacidade/posicionamento da `JanelaAviso`, leitura concorrente em `ProvasDoRunner.HashArquivo` (com teste `Regressao_HashArquivo_ToleraLeituraConcorrente`) e limpeza verificada da agenda em `Processos_JanelaAgendada_EncerraNotepadEm3s`;
    - `3698e71` — atualização de `CONTEXTO-DO-PROJETO.md`, `DECISOES-AUTONOMAS.md`, `PENDENCIAS.md` e evidências baixadas do Actions `50174706920` (`[skip ci]`).
  - Nenhuma alteração em `android/` nem início de W04.
- **Actions verificados (via `gh run view`):**
  - Execução inicial `50171789128` no SHA `cabdf211229cc20a5913daa75c5fa8192bf904a1`: `unitarios` = `success`; `sistema` = `failure` (motivou os commits `e2266bb` e `1001faf`).
  - Execução final `50174706920` no SHA `1001faf0815c314993ece24245931e052830f6b6`: `unitarios` = `success`; `sistema` = `success`.
- **Repositório:** `JoaoPedroAN/foco-bloqueador` confirmado privado (`isPrivate: true`).
- **Tag de aprovação:** `W07-aprovado` apontando para `3698e71` (conjunto revisado com provas).
- **Revisor:** verificador independente W07 rodada 1 (via T3). Data: 17/12/2026.

---

## Achados (priorizados)

Nenhum achado **crítico** ou **bloqueante** foi encontrado. Registram-se quatro pontos **leves / não bloqueantes** como ressalvas técnicas e sugestões de melhoria futura:

### 1. [LEVE — NÃO BLOQUEANTE] Contradição de comentário e cobertura futura de PWAs da Store (`wwahost.exe` / `msedge.exe` / `msedgewebview2.exe`)
- **Evidência:** `windows/Foco.Nucleo/Processos/ProcessosProtegidos.cs:147-150` e `windows/Foco.Nucleo.Testes/ProcessosTestes.cs:154-168`.
- **Análise:** O comentário em `ProcessosProtegidos.cs:147-149` sugere que hosts compartilhados como `wwahost.exe` carregam o `PacoteStore` específico do app, mas a linha 150 (`if (porNome != MotivoProtecaoProcesso.Nenhum) return porNome;`) protege incondicionalmente `wwahost.exe`, `msedge.exe` e `msedgewebview2.exe` mesmo quando `PacoteStore` está listado. O comportamento atual é **conservador e seguro** (nunca encerra navegador ou WebView compartilhado), mas se na etapa W11 for confirmado que os apps oficiais de Instagram/TikTok da Microsoft Store rodam como PWA sob `wwahost.exe` ou `msedge_proxy.exe`, será necessário tratamento específico na W11.
- **Teste de regressão sugerido (futuro, em W11):** quando os pacotes reais da Store forem confirmados, adicionar caso unitário cobrindo o executável real + `PackageFamilyName` observado no Windows 11.

### 2. [LEVE — NÃO BLOQUEANTE] Lançamento periódico do auxiliar `--fechar-editor-seguro` quando um editor listado fica aberto com documento
- **Evidência:** `windows/Foco.Servico/SistemaProcessosWindows.cs:89-94,111-130`, `windows/Foco.Nucleo/Processos/MonitorProcessos.cs:155-173` e `windows/Foco.Servico/Trabalhador.cs:33-41`.
- **Análise:** Como o serviço roda em Session 0, `Listar()` não lê `MainWindowTitle`. Se o usuário adicionar manualmente um editor à lista e mantê-lo aberto sem argumento de arquivo mas com documento digitado, `MonitorProcessos` aciona `TentarFecharSuave` → `CreateProcessAsUserW` (`--fechar-editor-seguro`) a cada 1 s enquanto o editor continuar aberto (sem nunca forçar o encerramento nem perder dados). Como nenhum editor está na lista padrão (`listas/padrao.json` contém apenas `telegram.exe`), o impacto prático é baixo; um cooldown por `(Pid, InicioUtc)` após `TemDocumentoAberto` evitaria criação repetida de processos.
- **Teste de regressão sugerido (futuro):** teste unitário em `ProcessosTestes` verificando que um editor retornado como `TemDocumentoAberto` não dispara novas chamadas imediatas ao auxiliar para o mesmo `(Pid, InicioUtc)` dentro de uma janela de espera.

### 3. [LEVE — NÃO BLOQUEANTE] Defesa em profundidade no auxiliar de janela e em título vazio de editor
- **Evidência:** `windows/Foco.Servico/SistemaProcessosWindows.cs:164-222` (`ExecutarAuxiliarJanela` / `FecharNaMesmaSessao`) e `windows/Foco.Nucleo/Processos/ProcessosProtegidos.cs:263-282` (`AnalisadorEditor.TemDocumentoAberto`).
- **Análise:**
  1. `FecharNaMesmaSessao` valida `inicioUtc.ToFileTime() == ftEsperado` (impede PID reuse) e roda sob o token do usuário interativo (sem elevação de privilégio) enviando apenas `WM_CLOSE`, mas não repete `ProcessosProtegidos.ClassificarNomeOuPacote` internamente nem recusa `pid <= 4`. A proteção já é garantida por `MonitorProcessos` antes de chamar o auxiliar; repetir a guarda no auxiliar reforçaria a defesa em profundidade.
  2. Em `FecharNaMesmaSessao`, se um editor listado apresentar janela visível com `Titulo` vazio (`""`), `AnalisadorEditor.TemDocumentoAberto` retorna `false` na linha 267 (permitindo `WM_CLOSE`, embora nunca `TerminateProcess`). Em modo editor já na sessão do usuário, exigir que o título esteja explicitamente na lista de títulos vazios conhecidos seria ainda mais conservador.
- **Teste de regressão sugerido (futuro):** teste unitário confirmando rejeição de `pid <= 4` e de executável protegido no auxiliar, e tratamento conservador de título vazio quando já inspecionado na sessão interativa.

### 4. [LEVE — NÃO BLOQUEANTE] Validação de processo protegido apenas na UI, não na camada de serviço
- **Evidência:** `windows/Foco.Nucleo/Interface/ListaViewModel.cs:64-68` vs `windows/Foco.Servico/ProcessadorComandos.cs:88-97` e `windows/Foco.Nucleo/ServicoLista.cs:17-23`.
- **Análise:** A interface WPF bloqueia o cadastro de processos protegidos com mensagem clara, enquanto o pipe aceita gravar o item na lista (embora `MonitorProcessos` jamais o encerre, como provado por `Monitor_ProtegeCategoriasCriticas_MesmoSeInseridasNaLista`). Rejeitar também no serviço evitaria entradas inócuas em `lista.json` por clientes externos.

---

## Verificação dos critérios exigidos

### 1. Aderência ao objetivo e comportamento com apps da lista
- **Limite ≤ 3 s e encerramento real:** confirmado em `evidencias/W07/runner/03-processo-encerrado.log` (`tempo encerramento notepad.exe: 0.99 s`) e `evidencias/W07/runner/servico.log` (linhas 34 e 37: `notepad.exe encerrado (Encerrado suavemente.)` tanto na janela agendada quanto na sessão manual).
- **Aviso visível e correto:** confirmado em `evidencias/W07/runner/03-notificacao-runner.png` (`Bloqueado até 22:47` / `O aplicativo notepad.exe foi encerrado porque está na sua lista de bloqueio.` com botão `OK`, sem botão de parar) e em `evidencias/W07/interface/03-aviso-bloqueio.png` (`Bloqueado até 07:30`).
- **App livre intacto e fora da sessão permitido (R4):** `ping.exe` permanece vivo (`app livre vivo: True`); `Processos_ForaDaSessao_NaoEncerra` comprova que fora da sessão `notepad.exe` e `ping.exe` não são encerrados após 4 s; `Monitor_ForaDoBloqueio_NaoListaNemInterfere` comprova que fora do bloqueio o monitor sequer chama `Listar()`.
- **Sessão manual, janela agendada, sobreposição (H4), R3 e regressões W12:** cobertos por `Motor_EncerraProcessoEmSessaoManual_JanelaAgendada_ESobreposicao_ENotificaNoStatus`, `ListaViewModel_AdicionaERemoveAppRespeitandoR3R4EProtecoes`, `Processos_JanelaAgendada_EncerraNotepadEm3s` e pelos 2 testes de sistema da W12 (`Servico_JanelaAgendadaComeca_BloqueiaInstagram`, `Servico_JanelaAgendadaTermina_Libera`), todos verdes no Actions `50174706920`.
- **Aplicabilidade além do Notepad (Telegram Desktop e apps da Store):**
  - `telegram.exe` (único processo Windows em `listas/padrao.json`): não é editor nem protegido; ao receber `WM_CLOSE` (que no Telegram minimiza para a bandeja) ou estando oculto na bandeja, `TentarFecharSuave` devolve `AindaAberto`, e `MonitorProcessos` revalida contexto + identidade e encerra via `TentarEncerrarForcado` (`TerminateProcess`), atendendo ao limite de ≤ 3 s.
  - Apps da Microsoft Store Win32/MSIX ou UWP com executável próprio: identificados por `GetPackageFamilyName` (`store:<PackageFamilyName>`), encerrados sem tocar em `ApplicationFrameHost.exe`.
  - Interface e compatibilidade de dados: `JanelaPrincipal.xaml` exibe processos (`App: {0}`), permite adicionar `.exe` e `store:<PackageFamilyName>` via checkbox `"App (.exe / Store)"`, respeita R3/R4 (`03d-lista-durante-sessao.png` e `03e-lista-fora-da-sessao.png`), preserva `especificacao/casos-lista.json` e mantém Instagram/TikTok da Store como não confirmados em `PENDENCIAS.md` (sem aceitar termos/licenças no `winget`, conforme `PLANO.md` §9.1 e `03b-store-apps-runner.log`).

### 2. Segurança funcional para o usuário e privacidade
- **8 categorias protegidas:** Foco (PID atual, executáveis e pasta do aplicativo), Sistema (executáveis críticos, Session 0, SIDs de sistema/vazio), Segurança (Defender/SmartScreen/Consent), Administração (TaskMgr, PowerShell, cmd, regedit, mmc, etc.), Acessibilidade (Narrator, NVDA, JAWS, OSK, Magnify, etc.), Outros usuários/sessões (comparação de `UsuarioSid` e `SessaoId` com a sessão interativa ativa), Hosts compartilhados (`svchost`, `applicationframehost`, `runtimebroker`, `msedgewebview2`, `dotnet`, etc.) e Navegadores (`chrome`, `msedge`, `firefox`, `brave`, `opera`, etc.).
- **Proteção de trabalho não salvo em editores:** `AnalisadorEditor` detecta argumentos de arquivo, diálogos `#32770` e títulos diferentes de editor vazio; `MonitorProcessos` (linha 163) e `SistemaProcessosWindows.TentarEncerrarForcado` (linhas 136 e 154) impedem duplamente qualquer `TerminateProcess` em editores.
- **Comportamento conservador e revalidação:** falha ao ler sessão interativa, handle, caminho ou SID resulta em ignorar/proteger o processo; antes de fechar suavemente e novamente antes do encerramento forçado, revalida-se bloqueio ativo, presença na lista e identidade completa (`Pid`, `InicioUtc`, `NomeExe`, `PacoteStore`, `UsuarioSid`, `SessaoId`) diretamente no handle aberto em `TentarEncerrarForcado`.
- **Preservação de privacidade:** `servico.log` e `status.ultimoBloqueioApp` registram apenas `NomeExe`, estado genérico e horários — nunca títulos de janelas, linhas de comando, caminhos completos ou SIDs. Nenhum comando arbitrário de encerramento/listagem de processos existe no pipe (`W07_Pipe_StatusExpoeUltimoBloqueioApp_ESemControleArbitrarioDeProcessos`).

---

## Comprovações e contagens

### 1. Fluxo teste vermelho → implementação/correção → verde
- `0b26d83`: apenas testes + `evidencias/W07/01-teste-falhando.{log,png}` com **5 falhas** antes da implementação (`3` em `Foco.Nucleo.Testes`, `2` em `Foco.App.Testes`).
- `e2266bb`: apenas teste de regressão + `evidencias/W07/01b-regressao-falhando.{log,png}` com **1 falha** reproduzida antes da correção em `1001faf`.

### 2. Execução local independente (Release + DEV, sem Sistema nem CapturarTela)
- Comando: `dotnet test windows/Foco.sln --configuration Release --filter "Categoria!=Sistema&FullyQualifiedName!~Ferramentas_CapturarTela"`
  - `Foco.Nucleo.Testes`: **385** aprovados, 0 falhas;
  - `Foco.App.Testes`: **23** aprovados, 0 falhas;
  - `Foco.Sistema.Testes` (não-sistema): **8** aprovados, 0 falhas;
  - **Total local:** **416** aprovados, 0 falhas (confere exatamente com o declarado).
- Build DEV (`FOCO_ESPERA_DEV=true`, `dotnet test windows/Foco.Nucleo.Testes -p:Dev=true --filter "FullyQualifiedName~Limites_BuildDev"`):
  - **1** aprovado, 0 falhas (`Limites_BuildDev_ProvaMaximoDe5Min`).

### 3. GitHub Actions `50174706920` (SHA `1001faf0815c314993ece24245931e052830f6b6`)
- `unitarios`: **417** aprovados (`386` `Foco.Nucleo.Testes` incluindo `Ferramentas_CapturarTela` + `23` `Foco.App.Testes` + `8` `Foco.Sistema.Testes` não-sistema) + **1** teste DEV (`evidencias/W07/unitarios/unitarios.log` e `dev.log`).
- `sistema`: **16** aprovados, 0 falhas (`evidencias/W07/runner/sistema.log`, incluindo `Processos_ForaDaSessao_NaoEncerra`, `Processos_JanelaAgendada_EncerraNotepadEm3s`, `Processos_NotepadNaListaDev_EncerradoEm3s` e todas as regressões de guarda, hosts, serviço, interface e agenda W12).

### 4. Integridade do ambiente local
- Conferido em modo somente leitura: `hosts` sem linhas `FOCO` (`False`), `0` serviços `Foco*`, `0` pastas `C:\ProgramData\Foco*`.

---

## Limitações conhecidas (não bloqueantes)
- **Apps Instagram e TikTok da Microsoft Store:** não presentes na imagem `windows-latest` e sem aceite de termos/licenças no `winget` (`PLANO.md` §9.1); mantidos como **não confirmados** em `PENDENCIAS.md` para verificação no notebook real na etapa W11.
- **Testes de sistema e captura de tela local:** não executados localmente por regra do `PLANO.md` §4; validados pelos metadados, logs e PNGs reais do Actions `50174706920`.
- **Avisos de compilação `CA1416` pré-existentes:** permanecem apenas em `windows/Foco.Nucleo.Testes/PipeClienteSegurancaTestes.cs` (não introduzidos na W07).
