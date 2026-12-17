# W12: revisão, rodada 1

**REPROVADO.** A implementação da W12 está bem estruturada, cobre H1–H6, R3/R4, persistência atômica, proteção de relógio/offline, interface WPF e testes de sistema no Actions (`50156858448`, verde no SHA `8acae61`). Porém, há **1 achado bloqueante (crítico)** reproduzido com prova isolada: a ausência de bloqueio contra **cobertura semanal integral (10.080/10.080 minutos)** cria **retenção indefinida sem saída ordinária** em três cenários — janelas contíguas, janelas sobrepostas e edição mista cuja união temporária cobre a semana inteira (que se torna permanente ao clicar em "Desfazer redução pendente").

- **Commits revisados (`W06-aprovado..a9cea84`):**
  - `ceb5e60` — base documental pós-W06;
  - `3eebc46` — testes vermelhos prévios pelo pipe contra a base W06 (`AgendaPipeTestes.cs`, `01-teste-falhando.{log,png}`);
  - `8acae61` — implementação completa da W12 (núcleo, serviço, pipe, interface WPF, especificação compartilhada e testes);
  - `a9cea84` — registro de decisões autônomas, contexto e evidências do Actions `50156858448`.
- **Actions verificado:** execução `50156858448` no SHA `8acae61d3e68c3973abed0f563152755915818ea` (`unitarios`: success; `sistema`: success).
- **Repositório:** `JoaoPedroAN/foco-bloqueador` confirmado privado (`isPrivate: true`).
- **Revisor:** revisão independente W12 rodada 1 (via delegate T3). Data: 17/12/2026.

---

## Correções obrigatórias

### 1. [BLOQUEANTE / CRÍTICO] Retenção indefinida por cobertura semanal integral (janelas contíguas, sobrepostas e união de mudança pendente)

- **Onde:**
  - `windows/Foco.Nucleo/Agenda.cs:15-16` (`Horario.Valido()`), `:36` (`Agenda.Valida`), `:38` (`Agenda.Cancelar`), `:56-73` (`Agenda.Salvar`);
  - `windows/Foco.Nucleo/RepositorioAgenda.cs:14-16` (`RepositorioAgenda.Carregar`);
  - `windows/Foco.Servico/ProcessadorComandos.cs:74` (validação genérica antes de chamar `_motor.AlterarAgenda`);
  - `especificacao/casos-agenda.json` (falta cobrir a recusa de cobertura semanal integral para manter paridade com A08).
- **Problema:** o limite de 12 h (`Duracao <= 720`) vale por horário individual, mas nada impede que a composição de vários horários cubra todos os 10.080 minutos da semana (`Semana(x).All(m => m)`). Combinado à regra H3 (`Agenda.cs:66-67`), como `atual[Indice(agora, fuso)]` passa a ser `true` em todos os minutos da semana, qualquer pedido para apagar, desligar, encurtar ou remover dia é recusado para sempre com `"Não é possível reduzir a agenda durante um horário ativo."`. Além disso, `JanelaAtiva()` fica permanentemente verdadeiro: a remoção de itens na Lista fica travada para sempre (`MotorServico.cs:199-206`), o painel exibe `"Contínuo"` / `"sem intervalo"` (`StatusViewModel.cs:33,35`), e nos recursos futuros (W08/W10) o próprio desinstalador recusará durante o bloqueio. Não há saída ordinária no produto.
- **Reprodução comprovada** (teste puro isolado contra `Foco.Nucleo.dll` compilada em `a9cea84`, varrendo todos os 10.080 minutos da semana em UTC):
  1. **Janelas contíguas:** `[1..7] 00:00–12:00` + `[1..7] 12:00–00:00`.
     - `Salvar`: `erro = null` (aceito).
     - `Consultar`: `Ativa = True`, `Fim = null`.
     - `Salvar([])` testado minuto a minuto nos 10.080 minutos da semana: **10.080/10.080 recusas**.
  2. **Janelas sobrepostas:** `[1..7] 00:00–12:00` + `[1..7] 10:00–22:00` + `[1..7] 20:00–02:00`.
     - `Salvar`: `erro = null` (aceito).
     - `Consultar`: `Ativa = True`, `Fim = null`.
     - `Salvar([])` nos 10.080 minutos da semana: **10.080/10.080 recusas**.
  3. **Edição mista / mudança pendente + "Desfazer redução pendente" (`Cancelar()`):**
     - Base válida (50% da semana): `[1..7] 00:00–12:00`.
     - Fora da janela (segunda 13:00 UTC), proposta também válida isoladamente (50% da semana): `[1..7] 12:00–00:00`.
     - `Salvar` aceita (`erro = null`, `ValeEm = 2026-12-22 13:00:00Z`) e grava `Horarios = uniao` (100% da semana) durante a espera; nesse estado, o bloqueio já fica contínuo por 35 h seguidas (`Fim = 2026-12-23 00:00:00Z`).
     - Se o usuário aciona o botão ordinário **"Desfazer redução pendente"** (`Agenda.Cancelar()` em `Agenda.cs:38`), `Pendente` e `ValeEm` somem, mas `Horarios` permanece com a `uniao` (100% da semana): `Ativa = True`, `Fim = null`, e `Salvar([])` passa a dar **10.080/10.080 recusas** — retenção permanente gerada a partir de duas agendas individualmente válidas.
- **Proteção mínima recomendada (mantendo H3 intacta):**
  1. Em `Agenda.cs`, acrescentar verificação de cobertura integral (`static bool CobreSemanaInteira(bool[] mapa) => mapa.All(m => m);` ou `Array.IndexOf(mapa, false) < 0`).
  2. Em `Agenda.Salvar`:
     - Após validar os horários individuais (`Valida`), verificar `CobreSemanaInteira(destino)`: se verdadeiro, recusar com mensagem clara em português (ex.: `"A agenda precisa deixar pelo menos um intervalo livre na semana."`).
     - No ramo de edição mista / pendência, após montar `uniao`, verificar também `CobreSemanaInteira(Semana(uniao))`: se verdadeiro, recusar com mensagem clara em português (ex.: `"Essa alteração deixaria a semana inteira bloqueada durante a espera de 24 horas. Deixe ao menos um intervalo livre."`), sem gravar a união nem abrir pendência.
  3. Em `ProcessadorComandos.cs:74`: evitar que a checagem genérica devolva apenas `"Horários inválidos."` antes da mensagem específica de `Agenda.Salvar` (ou delegar a validação de domínio a `_motor.AlterarAgenda(horarios)` depois de desserializar o array não nulo), garantindo que a mensagem clara chegue à UI (`AgendaViewModel.Erro`).
  4. Em `RepositorioAgenda.Carregar()` (`RepositorioAgenda.cs:14-16`): rejeitar também `Agenda` cujo `Horarios` ou `Pendente` cubra a semana inteira, para que um `agenda.json` adulterado/corrompido não trave o serviço no boot.
  5. Atualizar `especificacao/casos-agenda.json` com casos de recusa de cobertura semanal integral (contíguas, sobrepostas e edição mista com união integral), para que o Android (A08) herde exatamente a mesma proteção.
  6. Remover o aviso operacional de `CONTEXTO-DO-PROJETO.md:72` após a correção e registrar a regra em `DECISOES-AUTONOMAS.md`.

### Testes exigidos para aprovação na rodada 2
1. **Teste vermelho antes da correção** (print `01` da rodada 2 + `.log`) reproduzindo os 3 casos acima falhando na base `a9cea84`.
2. **Casos em `especificacao/casos-agenda.json`** (executados por `AgendaCasosCompartilhadosTestes`):
   - recusa de janelas contíguas cobrindo 100% da semana;
   - recusa de janelas sobrepostas cobrindo 100% da semana;
   - recusa de edição mista cuja união temporária cobriria 100% da semana (mantendo a agenda anterior intacta).
3. **Testes unitários em `AgendaPipeTestes` / `AgendaCasosCompartilhadosTestes`:**
   - provar pelo `ProcessadorComandos` (`salvar-agenda`) que os 3 casos são recusados com mensagem explicativa (não genérica `"Horários inválidos."`) e que o estado anterior permanece inalterado;
   - provar que `RepositorioAgenda.Carregar()` rejeita `agenda.json` com cobertura semanal integral;
   - confirmar que combinações quase cheias (ex.: com 1 minuto livre na semana) continuam aceitas e que H3 continua intacta (redução recusada na janela ativa e sujeita a 24 h fora dela).
4. **Execução completa** dos testes locais (sem `Sistema` e sem captura de tela) e novo Actions verde após o commit da correção (não exige mudar testes de sistema, mas o workflow rodará para confirmar verde no novo SHA).

---

## Sugestões (não bloqueiam)

1. **[Baixa] Limpar erro transitório ao reconectar na aba Horários (`windows/Foco.Nucleo/Interface/AgendaViewModel.cs:69,77-82`):** quando `CarregarAsync()` falha com `ServicoIndisponivelException`, `Erro` recebe `"Não foi possível consultar a agenda. Confira a conexão com o serviço."`. Quando o serviço volta e `CarregarAsync(forcar: true)` tem sucesso (`comando == null`), `Erro` não é limpo (`if (comando != null) { Erro = ""; ... }`), mantendo o texto vermelho na tela até o usuário fazer alguma ação. Limpar `Erro = "";` após `LerAgendaAsync()` bem-sucedido resolve.
2. **[Baixa] Evitar consultas HTTP a cada 30 s com cache de rede válido (`windows/Foco.Servico/MotorServico.cs:227`):** quando `Horarios.Length > 0`, `Tick()` aciona `_atualizarRede` a cada ciclo (limitado a 30 s por `LimitadorDeTentativas` em `Program.cs:24`), mesmo quando `RelogioRedeHttp.ObterHoraUtc()` já possui hora em cache (válida por 1 h). Verificar `_rel.Rede.ObterHoraUtc() is null` antes de chamar `_atualizarRede` reduz tráfego de rede em segundo plano sem perder proteção de relógio.

---

## O que foi conferido e comprovado

### 1. Aderência ao PLANO.md (W12, H1–H6, R3/R4)
| Item | Situação | Onde |
|---|---|---|
| **H1** (dias ISO 1–7, início/fim, cruza meia-noite, liga/desliga, 5 min–12 h) | OK (com ressalva da correção 1 para composição semanal integral) | `Agenda.cs:8-26`, `AgendaCasosCompartilhadosTestes.cs:38-46` |
| **H2** (apertar vale na hora) | OK | `Agenda.cs:62-63`, `MotorServico.cs:105`, casos `criar`, `ampliar`, `ligar`, `incluir dia` |
| **H3** (afrouxar recusado na janela ativa; fora dela vale em 24 h; cancelar pendência) | OK para agendas com intervalo livre; **quebrado por retenção indefinida em cobertura 100% (correção 1)** | `Agenda.cs:64-73`, `AgendaPipeTestes.cs:115-147` |
| **H4** (soma sessão manual + agenda; fim é o mais tardio; iniciar manual dentro da janela) | OK | `Agenda.cs:77-102`, `MotorServico.cs:110-123`, `InicioViewModel.cs:84-86`, `TelaTestes.cs:152-164` |
| **H5** (mesma lista de bloqueios) | OK | `MotorServico.cs:187,199-211,217-218` |
| **H6** (fuso do aparelho; proteção de relógio e rede) | OK (decisão documentada em `DECISOES-AUTONOMAS.md:56` de preferir sempre a hora da rede, ainda mais estrita que a tolerância de 5 min) | `AgendaServico.cs:29-59`, `AgendaPipeTestes.cs:45-62` |
| **R3** (durante janela ativa: só adicionar à lista; remover/desligar recusado) | OK (UI e serviço) | `ListaViewModel.cs:32-33`, `MotorServico.cs:199-206`, `AgendaPipeTestes.cs:123-125` |
| **R4** (fora de sessão e agenda: hosts restaurado com hash original, sem bloqueio) | OK | `MotorServico.cs:252`, `03c-agenda-liberada.log`, `hosts-5-hash-igual-ao-original.log` |
| **Virada semanal** (domingo 22:00 → segunda 06:00, fim exclusivo) | OK | `Agenda.cs:24,48-52`, `casos-agenda.json:4-8` |
| **Integridade da espera de 24 h** (não aceita `ValeEm`/`Pendente` forjados pelo pipe; offline não adianta prazo nem ao reiniciar/reconectar; ampliar pendência não antecipa outra redução) | OK | `ProcessadorComandos.cs:68-77`, `AgendaServico.cs:49-53`, `AgendaPipeTestes.cs:45-77`, `AgendaCasosCompartilhadosTestes.cs:49-62` |
| **Persistência e corrupção** (gravação atômica; JSON inválido preservado em `.corrompida` sem travar sessão manual; erro transitório de I/O sobe para nova tentativa) | OK | `RepositorioAgenda.cs:9-34`, `AgendaServico.cs:36-42`, `AgendaCasosCompartilhadosTestes.cs:65-78`, `AgendaPipeTestes.cs:80-88` |
| **Separação DEV/produção** (`hora-agenda-dev.txt` compilado apenas com `#if DEV`) | OK | `AgendaServico.cs:15-18`, `Foco.Servico.csproj:12`, `evidencias/W12/02d-isolamento-dev.log` |

### 2. Especificação compartilhada para A08 (`especificacao/casos-agenda.json`)
- **28 casos** presentes (exigência do plano: ≥ 15), cobrindo virada de meia-noite/semana, dias da semana, desligado, sobreposição, soma com sessão manual (maior, menor, antes), H2, H3 dentro/fora da janela, edição mista, cancelamento, fronteira 23h59/24h, relógio de rede atrasado/adiantado e fuso UTC-3.
- Falta apenas acrescentar os casos de recusa de cobertura semanal integral (correção 1).

### 3. Ordem teste → código (teste vermelho antes da implementação)
- Commit `3eebc46` contém exclusivamente `AgendaPipeTestes.cs` e `evidencias/W12/01-teste-falhando.{log,png}` sobre a base `ceb5e60`.
- `01-teste-falhando.log` e `01-teste-falhando.png` comprovam os 2 testes falhando com `{"ok":false,"erro":"comando_desconhecido"}` em `salvar-agenda`.
- `01b-regressoes.log` e `01c-regressoes.log` comprovam mais 4 regressões reproduzidas em vermelho durante a implementação antes da correção.

### 4. Resultados locais (reexecutados de forma pura e isolada nesta revisão)
Comando executado: `dotnet test windows/Foco.sln --filter "Categoria!=Sistema&FullyQualifiedName!~Ferramentas_CapturarTela" --verbosity minimal`
- `Foco.Nucleo.Testes`: **320** aprovados, 0 falhas;
- `Foco.App.Testes`: **17** aprovados, 0 falhas;
- `Foco.Sistema.Testes` (não-sistema): **7** aprovados, 0 falhas;
- **Total local:** **344** aprovados, 0 falhas (confere exatamente com os 344 declarados).

### 5. GitHub Actions `50156858448` (conferido via `gh run view` e logs baixados)
- **SHA:** `8acae61d3e68c3973abed0f563152755915818ea` (commit de implementação correto).
- **Status:** `completed` / `success` nos dois jobs (`unitarios` e `sistema`).
- **Contagens verificadas nos logs:**
  - `unitarios/unitarios.log`: 321 (`Foco.Nucleo.Testes`, incluindo `Ferramentas_CapturarTela`) + 17 (`Foco.App.Testes`) + 7 (`Foco.Sistema.Testes`) = **345 unitários aprovados** (confere).
  - `unitarios/dev.log`: **1 teste DEV aprovado** (`Limites_BuildDev_ProvaMaximoDe5Min`, confere).
  - `runner/sistema.log`: **13 testes de sistema aprovados**, 0 falhas (confere, incluindo `Servico_JanelaAgendadaComeca_BloqueiaInstagram` e `Servico_JanelaAgendadaTermina_Libera`).

### 6. Inspeção visual dos PNGs e logs reais
- `evidencias/W12/03-recurso-funcionando.png`: aba **Horários** legível, em português, mostrando `22:00–06:00 Todos os dias`, seletores de dias, campos Início/Fim, Ligado, `Adicionar horário`, `Novo horário`, `Apagar selecionado` (desabilitado sem seleção) e aviso claro da regra de 24 h. Sem botão de parar.
- `evidencias/W12/runner/03b-agenda-bloqueada.png` e `.log`: `FocoServico Running`, `hora-agenda-dev.txt` em `2026-12-20T22:00:00+00:00` e `Resolve-DnsName instagram.com` retornando `0.0.0.0` após reinício do serviço.
- `evidencias/W12/runner/03c-agenda-liberada.png` e `.log`: `hora-agenda-dev.txt` em `2026-12-21T06:00:00+00:00`, `instagram.com` resolvendo para `157.240.254.174` e SHA-256 do `hosts` (`00471E0FC873B11F17DF969DD13C58E7EB205C49A05CBFCC2A53E82560ADBB65`) idêntico ao original registrado em `runner/hosts-5-hash-igual-ao-original.log`.
- `evidencias/W12/01-teste-falhando.png`, `02-teste-passando.png`, `02c-actions.png`: íntegros e coerentes com os `.log`.

### 7. Segurança do notebook e o que não foi verificável
- **Notebook limpo (verificado):** 0 linhas `FOCO` no `hosts`, 0 serviços `FocoServico*`, sem `C:\ProgramData\FocoDev` nem `C:\ProgramData\FocoBloqueador`.
- **Não verificável nesta rodada (por limite do plano/regras):**
  - **Reinício real do Windows:** não testável no runner (simulado apenas por `sc stop`/`sc start`); permanece para W11.
  - **Testes de sistema e captura de tela local:** não reexecutados localmente por proibição do PLANO §4; verificados pelos artefatos e metadados da execução `50156858448` do Actions.
  - **UI da faixa de pendência ("Vale a partir de dd/mm HH:mm"):** validada em testes de ViewModel (`Agenda_EditarApagarCancelar`), sem PNG específico (não exigido pelo plano, que pediu o print da aba Horários com 22h–06h).
