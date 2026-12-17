# W12: revisão, rodada 2

**APROVADO.** Todos os três achados da rodada 1 (1 crítico bloqueante e 2 leves) foram reproduzidos em vermelho antes da correção, corrigidos de forma limpa e mínima sem regressões, cobertos por testes unitários, de interface, de especificação compartilhada (A08) e de sistema no GitHub Actions (`50161866942`, verde no SHA `c15a5a9`), e comprovados independentemente nesta revisão.

- **Escopo revisado:**
  - Diferencial da rodada 2: `d63acc0..d3ccb00`
    - `f331868` — testes vermelhos prévios antes da correção (16 falhas declaradas e comprovadas: 14 em `Foco.Nucleo.Testes` e 2 em `Foco.App.Testes`) + `evidencias/W12/rodada2-01-teste-falhando.{log,png}`;
    - `c15a5a9` — correções nos 6 arquivos (`Agenda.cs`, `RepositorioAgenda.cs`, `AgendaViewModel.cs`, `AgendaServico.cs`, `MotorServico.cs`, `ProcessadorComandos.cs`);
    - `d3ccb00` — atualização de `CONTEXTO-DO-PROJETO.md`, `DECISOES-AUTONOMAS.md`, `revisoes/W12-resposta-rodada1.md` e artefatos locais/Actions.
  - Resultado integrado: `W06-aprovado..d3ccb00` (sem alterações em Android e sem W07).
- **Actions verificado:** execução `50161866942` no SHA `c15a5a9270186275f3fb89a7e28e901b434b2c8e` (`unitarios`: success; `sistema`: success).
- **Repositório:** `JoaoPedroAN/foco-bloqueador` confirmado privado (`isPrivate: true`).
- **Tag de aprovação:** `W12-aprovado` apontando para `d3ccb00` (conjunto revisado incluindo provas).
- **Revisor:** revisão independente W12 rodada 2 (via delegate T3). Data: 17/12/2026.

---

## Avaliação dos três achados da rodada 1

### 1. [CRÍTICO / BLOQUEANTE — RESOLVIDO] Cobertura semanal integral (contíguas, sobrepostas e união transitória em edição mista + cancelamento)

- **Evidência no código:**
  - `windows/Foco.Nucleo/Agenda.cs:36-38,61-75`: `SemIntervalo(bool[] mapa)` verifica `Array.IndexOf(mapa, false) < 0` sobre os 10.080 minutos da semana. `Agenda.Valida` exige formato válido e ao menos 1 minuto livre. `Agenda.Salvar` recusa destino integral (`"Deixe pelo menos um intervalo livre na semana para poder reduzir a agenda."`) e, no ramo de redução/edição mista, recusa antes de gravar se `atual[i] || destino[i]` cobrir toda a semana (`"A espera de 24 horas bloquearia a semana inteira. Deixe um intervalo livre em comum com a agenda atual."`), garantindo que `Cancelar()` nunca produza cobertura permanente.
  - `windows/Foco.Servico/ProcessadorComandos.cs:74`: removida a barreira genérica `if (!Agenda.Valida(horarios))`, permitindo que a mensagem específica de domínio de `Agenda.Salvar` chegue intacta ao pipe e à UI.
  - `windows/Foco.Nucleo/RepositorioAgenda.cs:7-24,40` e `windows/Foco.Servico/AgendaServico.cs:37-50`: `Validar` rejeita vigência ou pendência integral na leitura e antes de gravar `.tmp`. Na leitura, vigência integral cai em `JsonException`, move o arquivo legado para `agenda.json.corrompida` e segue com agenda vazia sem manter bloqueio permanente nem afetar sessão manual; pendência inválida com vigência válida lança `PendenciaInvalidaException`, copia o original para `agenda.json.corrompida`, descarta a pendência e regrava atomicamente apenas os horários vigentes válidos.
  - `especificacao/casos-agenda.json:32-34`: adicionados os 3 casos compartilhados para A08 (`sem intervalo contiguas`, `sem intervalo sobrepostas com virada`, `sem intervalo uniao mista`), totalizando **31 casos** (meta do plano: ≥ 15).
- **Verificação independente:** todos os cenários foram reproduzidos isoladamente em harness puro contra `Foco.Nucleo.dll` e `Foco.Servico.dll` compilados em Release (ver seção de comprovações abaixo).

### 2. [LEVE — RESOLVIDO] Limpeza do erro de reconexão na aba Horários

- **Evidência no código:** `windows/Foco.Nucleo/Interface/AgendaViewModel.cs:78` (`if (!carregado) Erro = "";`). Após falha de conexão (`carregado = false`), a leitura bem-sucedida limpa o erro transitório de conexão; já em atualizações periódicas com a agenda carregada (`carregado = true`), uma mensagem de recusa de edição permanece visível.
- **Evidência visual e de teste:** `Agenda_ReconexaoLimpaErroDeConsulta` e `Agenda_TelaExplicaIntervaloLivreMesmoAposAtualizacao` passando; `evidencias/W12/rodada2-interface/03-intervalo.png` inspecionado e legível com a mensagem `"Deixe pelo menos um intervalo livre na semana para poder reduzir a agenda."`.

### 3. [LEVE — RESOLVIDO] Consultas de rede redundantes com cache válido

- **Evidência no código:** `windows/Foco.Servico/MotorServico.cs:227-228` (`(_agenda.Ler().Agenda.Horarios.Length > 0 && _rel.Rede.ObterHoraUtc() is null) || _sessao is { Provisoria: true } or { IniciadaSemRede: true }`). Evita consultas HTTP enquanto o cache de rede é válido, mantém a condição independente da sessão provisória/sem rede e aciona a recuperação quando o cache fica nulo.
- **Evidência de teste:** `Agenda_CacheValidoEvitaConsulta_MasRecuperaHoraQuandoVolta` passando e confirmado no harness independente.

---

## Correções exigidas

Nenhuma. Não foram encontrados achados bloqueantes nem regressões.

---

## Comprovações realizadas nesta revisão

### 1. Ordem teste vermelho → correção → verde
- Commit `f331868` sobre `d63acc0` contém exclusivamente casos de teste e o par de evidências `rodada2-01-teste-falhando.{log,png}` (conferido via `git diff --stat d63acc0..f331868`).
- `evidencias/W12/rodada2-01b-falhas.{log,png}` comprova as **16 falhas** antes da correção (2 em `Foco.App.Testes` e 14 em `Foco.Nucleo.Testes`).

### 2. Execução local isolada (Release + DEV)
- **Testes unitários/interface/não-sistema** (`dotnet test windows/Foco.sln -c Release --filter "Categoria!=Sistema&FullyQualifiedName!~Ferramentas_CapturarTela" --verbosity minimal`):
  - `Foco.Nucleo.Testes`: **334** aprovados, 0 falhas;
  - `Foco.App.Testes`: **19** aprovados, 0 falhas;
  - `Foco.Sistema.Testes` (sem `Categoria=Sistema`): **7** aprovados, 0 falhas;
  - **Total local:** **360** aprovados, 0 falhas (confere exatamente com o declarado).
- **Build DEV** (`FOCO_ESPERA_DEV=true`, `dotnet test windows/Foco.Nucleo.Testes -p:Dev=true --filter "FullyQualifiedName~Limites_BuildDev"`):
  - **1** aprovado, 0 falhas (`Limites_BuildDev_ProvaMaximoDe5Min`).
- **Isolamento DEV em Release:** verificado diretamente em `windows/Foco.Servico/bin/Release/net10.0/Foco.Servico.dll` — ausência confirmada da string `hora-agenda-dev.txt` (`False`).

### 3. Reprodução independente de cenários (harness puro fora do repositório)
Executadas **29 verificações independentes** (29/29 `[OK]`) contra os binários Release compilados, cobrindo:
1. Janelas contíguas 100% recusadas com mensagem `"intervalo livre"` e referência de estado intacta.
2. Janelas sobrepostas com virada 100% recusadas com mensagem `"intervalo livre"` e estado intacto.
3. Edição mista cuja união temporária cobriria 100% recusada antes de gravar; `Cancelar()` subsequente não trava a agenda.
4. Lacuna válida de 1 minuto (domingo `23:59` UTC) com horário inativo (`Ligado = false`) cruzando a virada semanal (`23:55–00:05`): aceita; redução recusada 1 s antes da lacuna (H3); redução aceita na lacuna com prazo exato de 24 h (ativa em 23h59m59s, liberada em 24h00m00s); cancelamento válido mantém cobertura e preserva a lacuna; tentar ligar o horário inativo fechando a lacuna é recusado.
5. Pipe (`salvar-agenda`) recusa união integral com mensagem clara e mantém `agenda.json` byte a byte idêntico.
6. Reabertura após reinício (novo `MotorServico` na mesma pasta temporária) preserva a agenda.
7. Cache de rede válido evita chamadas ao atualizador no `Tick`; ao perder o cache, aciona recuperação e aplica hora da rede sobre relógio local divergente (H6), voltando a silenciar consultas quando o cache é restaurado.
8. R3 durante janela ativa: remover/desligar lista recusado (`"travada"`); adicionar domínio aceito e aplicado imediatamente ao `hosts` temporário.
9. H4: iniciar sessão manual dentro de janela ativa aceito e combinado (`Ativa = true`, `SoAgenda = false`).
10. Arquivo legado com agenda vigente integral: isolado em `agenda.json.corrompida`, agenda zerada (sem bloqueio permanente), sessão manual preservada e, ao término manual, `hosts` restaurado integralmente ao conteúdo original (R4).
11. Arquivo legado com pendência inválida e vigência válida: original preservado em `.corrompida`, pendência descartada e vigência válida mantida em memória e em disco após novo reinício.
12. `AgendaViewModel`: erro de indisponibilidade limpo ao reconectar; mensagem de recusa `"intervalo livre"` preservada após `CarregarAsync(forcar: true)`.

### 4. GitHub Actions `50161866942` e artefatos reais
Conferido via `gh run view 50161866942 --repo JoaoPedroAN/foco-bloqueador`:
- **SHA:** `c15a5a9270186275f3fb89a7e28e901b434b2c8e` (`status: completed`, `conclusion: success`).
- **Job `unitarios`:** `success` — `rodada2-unitarios/unitarios.log`: 335 (`Foco.Nucleo.Testes`, incluindo `Ferramentas_CapturarTela`) + 19 (`Foco.App.Testes`) + 7 (`Foco.Sistema.Testes` não-sistema) = **361 unitários**; `rodada2-unitarios/dev.log`: **1 teste DEV** (`Limites_BuildDev_ProvaMaximoDe5Min`).
- **Job `sistema`:** `success` — `rodada2-runner/sistema.log`: **13 testes de sistema** aprovados, 0 falhas (incluindo `Servico_JanelaAgendadaComeca_BloqueiaInstagram` e `Servico_JanelaAgendadaTermina_Libera`).
- **Logs e PNGs inspecionados visualmente:**
  - `rodada2-interface/03-intervalo.png` e `03-recurso-funcionando.png`: íntegros, legíveis, em português, sem botão de parar.
  - `rodada2-runner/03b-agenda-bloqueada.{log,png}`: `FocoServico Running`, `2026-12-20T22:00:00+00:00`, `instagram.com -> 0.0.0.0`.
  - `rodada2-runner/03c-agenda-liberada.{log,png}`: `2026-12-21T06:00:00+00:00`, `instagram.com -> 157.240.254.174`, SHA-256 `488077DA6E45649A3295A17DA0120285747B046C921D5C3B05753598405D7C71`.
  - `rodada2-runner/hosts-5-hash-igual-ao-original.log`: confirma `identicos: True` para o mesmo SHA-256 e `0 linhas com FOCO no hosts`.
  - `rodada2-01b-falhas.png` e `rodada2-02c-actions.png`: coerentes com os respectivos `.log`.

### 5. Integridade do notebook e escopo
- **Notebook local limpo:** 0 linhas `FOCO` no `hosts`, 0 serviços `Foco*`, 0 diretórios `C:\ProgramData\Foco*`.
- **Escopo preservado:** nenhuma alteração em `android/` nem início de W07 (`git diff --name-only W06-aprovado..d3ccb00`).

---

## Ressalvas e limitações (não bloqueantes)

- **Reinício real do Windows:** não testável no runner do GitHub Actions (simulado por `sc stop`/`sc start` e `taskkill`); permanece para W11 conforme `PLANO.md` e `CONTEXTO-DO-PROJETO.md`.
- **Testes de sistema e captura de tela local:** não executados localmente por regra do `PLANO.md` §4; validados pelos metadados, logs e PNGs da execução `50161866942`.
- **Avisos de compilação `CA1416` pré-existentes:** presentes em `windows/Foco.Nucleo.Testes/PipeClienteSegurancaTestes.cs` (APIs de ACL de pipe específicas do Windows em projeto multi-alvo); não introduzidos na W12 e não bloqueantes.
