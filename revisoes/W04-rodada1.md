# W04: revisão, rodada 1

**REPROVADO.** Embora o núcleo puro (`MontadorPoliticas`), o aplicador com manifesto (`AplicadorPoliticas`), a integração no serviço (`MotorServico`) e a restauração do Registro estejam bem estruturados e o GitHub Actions `50186187094` esteja verde, **CI verde não basta**: a alteração do teste de sistema em `bb9b651` e `77f7318` ocultou um **descumprimento direto de R4** no navegador já aberto (o site continuou bloqueado após 16,4 s mesmo com o Registro limpo, exigindo clique manual em `Reload policies` em `chrome://policy` ou abertura de nova instância) e há **divergência não formalizada com o objetivo da W04** quanto a abas previamente carregadas, além de lacunas de prova real para Edge e Firefox (ambos instalados no runner) e fragilidades de atomicidade/persistência na criação do manifesto.

- **Escopo revisado:**
  - Worktree: `C:\Users\usuario\Documents\claude code\foco-bloqueador` (`master`, `HEAD` esperado e confirmado `a6ea98b`).
  - Diferencial completo: `W07-aprovado..a6ea98b` (base `80adfec` — parecer W07):
    - `15b3b93` — testes vermelhos antes da implementação (`windows/Foco.Nucleo.Testes/PoliticasTestes.cs`, `evidencias/W04/01-teste-falhando.{log,png}`);
    - `59e1005` — implementação de `MontadorPoliticas`, `AplicadorPoliticas`, `RegistroWindowsPoliticas`, integração em `MotorServico`/`Program`, `RegistroFalsoPoliticas`, 3 testes de sistema em `PoliticasSistemaTestes` e 1 teste de serviço em `ServicoSistemaTestes`;
    - `d497edb` — regressão vermelha de limpeza de chave-pai no registro (`evidencias/W04/01b-regressao-falhando.{log,png}`);
    - `bb9b651` — correção de escopo de limpeza de chave-pai do fornecedor em `RegistroWindowsPoliticas` e ajuste de verificação no Chrome;
    - `77f7318` — drenagem de eventos CDP e troca da asserção/print de restauração para uma **nova instância** do Chrome (`cdpNovo`);
    - `a6ea98b` — atualização de `CONTEXTO-DO-PROJETO.md`, `DECISOES-AUTONOMAS.md`, `PENDENCIAS.md` e provas do Actions `50186187094` (`[skip ci]`).
  - Nenhuma alteração em `android/` nem início de W08.
- **Actions verificados independentemente (via `gh run view` e artefatos):**
  - `50180523377` (SHA `59e1005`): `unitarios` = `success`; `sistema` = `failure` (**16 aprovados, 4 falhas**: `Servico_SessaoEAdicaoR3EReinicio_AplicaERevertePoliticasSemResiduos`, `Politicas_Preexistentes_...` com `InvalidOperationException` em `SOFTWARE\Policies\Microsoft`, `Politicas_Drive_PendenciaW02_...` e `Politicas_Chrome_URLBlocklist_...` falhando em `"Após reverter políticas, example.com deve voltar a abrir no Chrome."`).
  - `50183339504` (SHA `bb9b651`): `unitarios` = `success`; `sistema` = `failure` (**18 aprovados, 2 falhas**: `Politicas_Drive_PendenciaW02_...` e `Politicas_Chrome_URLBlocklist_...` falhando na instância aberta porque `voltouDinamico` foi `false` e o seletor `#reload-policies` não atravessava o Shadow DOM).
  - `50186187094` (SHA `77f7318`): `unitarios` = `success` (**431** unitários + **1** DEV); `sistema` = `success` (**20** testes de sistema aprovados).
- **Repositório:** `JoaoPedroAN/foco-bloqueador` confirmado privado (`isPrivate: true`).
- **Tag de aprovação:** **não criada** nesta rodada (reprovado).
- **Revisor:** verificador independente W04 rodada 1 (via T3). Data: 17/12/2026.

---

## Achados (por gravidade)

### 1. [CRÍTICO — BLOQUEANTE] Descumprimento de R4 ocultado pela troca do teste final para nova instância do Chrome (restauração do Registro ≠ liberação efetiva)
- **Evidências:**
  - `PLANO.md:20` (regra **R4**): *"Fora da sessão, o computador e o celular funcionam normalmente, sem nenhum bloqueio."*
  - `evidencias/W04/runner/politicas-chrome-resumo.log:7-9`:
    - `voltou dinamico sem reload manual: False (16.4 s)`
    - `voltou apos reload policy: True`
    - `voltou nova instancia: True`
  - `windows/Foco.Sistema.Testes/PoliticasSistemaTestes.cs:245-277` (e diff `bb9b651..77f7318`):
    - Em `59e1005`, o teste exigia que a instância já aberta do Chrome voltasse a abrir `example.com` após `aplicador.Reverter()`, e **falhou** no Actions `50180523377`.
    - Em `bb9b651`, o teste passou a abrir `chrome://policy` e clicar em `#reload-policies` como fallback, ainda exigindo `Assert.True(voltouAposReloadPolitica)`.
    - Em `77f7318`, o teste removeu `Assert.True(voltouAposReloadPolitica)`, manteve apenas `Assert.True(voltouNovaInstancia)` (linha 276) e trocou a captura `politicas-3-depois-reverter.png` para `cdpNovo` (linha 277) — uma **nova instância** do Chrome.
  - `windows/Foco.Servico/AplicadorPoliticas.cs:325-371,491-551`: `Reverter()` remove/restaura os valores e chaves no Registro HKLM, mas **não envia nenhuma notificação oficial de recarga de políticas** ao Windows/navegadores.
- **Análise (fato observado vs. inferência):**
  - **Fato observado:** após o serviço/aplicador limpar completamente o Registro e remover o manifesto (`TemManifesto == false`), o Chrome que já estava aberto continuou bloqueando `https://example.com` por **16,4 s** (8 tentativas consecutivas) até intervenção manual (`Reload policies` em `chrome://policy`) ou abertura de nova instância.
  - **Impacto real em R4:** na prática, quando uma sessão termina, o usuário que está com o Chrome (e, por extensão, Edge/Brave) aberto continua com os sites bloqueados indefinidamente até fechar/reabrir o navegador ou recarregar políticas manualmente. **Restaurar o Registro não equivale a liberar o navegador sem intervenção do usuário.** Passar o CI validando apenas uma nova instância (`cdpNovo`) mascarou essa falha.
  - **Causa técnica provável (inferência):** o `PolicyLoaderWin` do Chromium acompanha atualizações de máquina via notificação oficial de Diretiva de Grupo do Windows (`RegisterGPNotification(..., bMachine=TRUE)`) e ciclo periódico longo do Windows, não recarregando imediatamente após remoção direta de valores/subchaves em `HKLM\SOFTWARE\Policies\...` sem disparo de atualização de política.

### 2. [ALTO — BLOQUEANTE] Divergência não formalizada com o objetivo W04: aba previamente carregada permanece renderizada até recarregar
- **Evidências:**
  - `PLANO.md:63` (§2.1): *"adicionam a lista em `URLBlocklist` no Chrome, Edge, Brave e Firefox. **Vale também para abas já abertas.**"*
  - `PLANO.md:337` (§6 W04): *"Objetivo: durante a sessão, Chrome, Edge, Brave e Firefox ficam com DNS seguro desligado e a lista em `URLBlocklist`; **abas já abertas passam a mostrar a página de bloqueio do navegador**; ao fim, as políticas gravadas pelo Foco são removidas e as preexistentes ficam intactas."*
  - `evidencias/W04/runner/politicas-chrome-resumo.log:5`: `aba parada antes de reload permaneceu renderizada: True`.
  - `windows/Foco.Sistema.Testes/PoliticasSistemaTestes.cs:206-229`: o teste apenas registra `paradaMantida` no log e passa a validar o bloqueio somente após `cdp.RecarregarAsync()`.
  - `DECISOES-AUTONOMAS.md:66-68`: não há nenhuma decisão registrada tratando ou formalizando essa divergência em relação ao objetivo literal de `PLANO.md` §6 W04.
- **Análise:**
  - **Fato observado:** uma aba previamente carregada e parada (`https://example.com`) permaneceu renderizada na tela após a aplicação das políticas; o bloqueio `net::ERR_BLOCKED_BY_ADMINISTRATOR` só apareceu após `Page.reload` (ou nova navegação).
  - **Limite técnico sob as restrições de segurança:** políticas corporativas nativas (`URLBlocklist` no Chromium e `WebsiteFilter` no Firefox) atuam em navegações e requisições de rede, e não substituem retroativamente o DOM estático já renderizado de uma aba ociosa — e **não** é aceitável forçar o fechamento do navegador nem alterar o perfil pessoal do usuário (ou injetar extensões) para contornar isso.
  - **Por que bloqueia nesta rodada:** a divergência contra o objetivo escrito da W04 não foi formalizada como decisão autônoma (`PLANO.md` §9.1) nem foi demonstrado o alcance real na aba aberta além de `Page.reload` (ex.: que navegação/sub-requisição subsequente na mesma aba aberta passa a ser bloqueada imediatamente após aplicação + notificação de política).

### 3. [MÉDIO] Lacuna de prova real em Edge e Firefox (ambos presentes no runner) e distinção incompleta por navegador
- **Evidências:**
  - `evidencias/W04/runner/politicas-navegadores-runner.log:4`: `Navegadores no runner: Chrome=SIM; Edge=SIM; Brave=NAO; Firefox=SIM`.
  - `windows/Foco.Sistema.Testes/PoliticasSistemaTestes.cs:24-31,199-204,242-243`: apenas `chrome.exe` foi efetivamente aberto via CDP no runner. Para Edge e Firefox, somente a escrita/remoção de Registro (`Edge`) e `policies.json` (`Firefox`) foi conferida.
- **Análise:** estando **Edge** e **Firefox** instalados no runner descartável (`Edge=SIM`, `Firefox=SIM`), deixar ambos sem nenhuma validação de execução real do navegador deixa sem prova que: (a) o Edge efetivamente aplica e reverte `URLBlocklist` + `DnsOverHttpsMode=off` (especialmente na instância aberta); e (b) o Firefox aceita o `policies.json` gerado sem erro de formato e bloqueia/libera o domínio. Além disso, a limitação conhecida de o Firefox só ler `policies.json` na inicialização (sem hot-reload em instâncias abertas) não está registrada em `DECISOES-AUTONOMAS.md` nem em `PENDENCIAS.md`.

### 4. [MÉDIO] Criação inicial do manifesto/policies.json não é atômica e falha/queda após `GarantirChave` pode deixar chaves órfãs no Registro
- **Evidências:**
  - `windows/Foco.Servico/AplicadorPoliticas.cs:650-659` (`GravarTextoAtomico`):
    - Linha 655: `if (!File.Exists(caminho)) { File.WriteAllBytes(caminho, bytes); return; }` — grava diretamente no arquivo final quando ele ainda não existe, sem `.tmp` + rename/move atômico.
    - Em `CarregarManifesto()` (linhas 623–628) e `Reverter()` (linhas 330–334), se `politicas-manifesto.json` ficar corrompido/truncado, ele é movido para `.corrompido` e `Reverter()` retorna `new(false, 0)` sem desfazer as políticas gravadas no Registro (risco a R4).
  - `windows/Foco.Servico/AplicadorPoliticas.cs:375-397,441-462`:
    - `GarantirChave(alvo.CaminhoChaveBase)` e `GarantirChave(subLista)` criam chaves no Registro e chamam `RegistrarNovasChaves` apenas em memória, sem persistir o manifesto imediatamente. Em uma 2ª chamada de `Aplicar` (quando `ValoresOriginais` já contém `DnsOverHttpsMode`, pulando a linha 396) ou em caso de exceção/queda antes da linha 420/320, subchaves criadas (como `URLBlocklist`) podem ficar fora do manifesto persistido e não serem removidas na reversão.
    - Além disso, `manifesto.Registros[alvo.CaminhoChaveBase] = regMan` é inserido antes de `GarantirChave`, deixando uma entrada vazia no manifesto caso a primeira operação do navegador falhe.

### 5. [BAIXO — NÃO BLOQUEANTE] Robustez de tipos raros/JSON de terceiros e duplicidade em `PENDENCIAS.md`
- **Evidências:**
  - `PENDENCIAS.md:14-15`: linhas duplicadas de `W09 (vinda da W02)` e `W07` (já registradas nas linhas 8–9).
  - `windows/Foco.Servico/AplicadorPoliticas.cs:683-700` (`SnapshotValor`): se um valor preexistente no Registro tiver `TipoValorRegistro.Outro` (ex.: `REG_NONE`), `ParaValor()` o restaura como `TipoValorRegistro.String` vazio (`""`).
  - `windows/Foco.Nucleo/MontadorPoliticas.cs:294,370`: `item?.GetValue<string>()` em `WebsiteFilter.Block` lança `InvalidOperationException` (em vez de `PoliticaExternaInvalidaException`) se um `policies.json` externo tiver elemento não-string no array `Block`.

---

## Matriz de comprovação por navegador (geração vs. aplicação real vs. restauração)

| Navegador | No runner | Geração / Registro / Arquivo | Aplicação real no navegador | Restauração do Registro/Arquivo | Liberação efetiva em instância já aberta | O que continua sem prova |
|---|---|---|---|---|---|---|
| **Chrome** | `SIM` | **Provado** (unitários + sistema + `servico`) | **Provado** (`03-chrome-bloqueado-politica.png`, `03b-chrome-politicas-ativas.png`, `ERR_BLOCKED_BY_ADMINISTRATOR`, distinto de `ERR_ADDRESS_INVALID`) | **Provado** (valores, tipos, preexistentes, terceiros, chaves-pai e manifesto limpos) | **FALHOU** (`voltouDinamico = False` em 16,4 s; só liberou após `Reload policies` manual ou nova instância) | Liberação automática sem intervenção na instância aberta; efeito de rede do `DnsOverHttpsMode=off` além de `chrome://policy`. |
| **Edge** | `SIM` | **Provado** (unitários + Registro real no runner + `servico`) | **Não provado** (executável não aberto no teste) | **Provado** (Registro real, incluindo preservação de tipo `DWord`) | **Não provado** | Bloqueio real (`ERR_BLOCKED_BY_ADMINISTRATOR`), `edge://policy` e liberação em instância aberta no `msedge.exe` real. |
| **Firefox** | `SIM` | **Provado** (`policies.json` real criado/removido + unitários de `policies.json` e Registro HKLM pré-existente) | **Não provado** (executável não aberto no teste) | **Provado** (`policies.json` e `distribution` removidos sem resíduo) | **Não provado** (Firefox não faz hot-reload de `policies.json` em instância aberta; limitação não formalizada em `DECISOES-AUTONOMAS.md`/`PENDENCIAS.md`) | Leitura real de `policies.json` pelo `firefox.exe` no runner (bloqueio em nova instância e liberação após reversão) e comportamento com `HKLM\SOFTWARE\Policies\Mozilla\Firefox` real. |
| **Brave** | `NAO` | **Provado** (unitários + Registro real no runner + `servico`) | **Não provado** (ausente no runner `windows-latest`) | **Provado** (incluindo limpeza de `BraveSoftware\Brave` e chave-pai `BraveSoftware`) | **Não provado** (ausente no runner) | Execução real do Brave (depende do notebook real em W11; registrar pendência explícita). |

---

## Verificação dos demais critérios exigidos

### 1. Reversibilidade exata, conflitos, manifesto, chaves-pai, sobreposição H4, R3 e R4
- **Políticas preexistentes e alterações externas:** `MontadorPoliticas.PlanejarAplicacaoLista` / `PlanejarReversaoLista` e `AplicarEmPoliciesJson` / `ReverterDePoliciesJson` preservam corretamente valores e tipos distintos (`String`, `DWord`, `ExpandString`, `QWord`, `MultiString`, `Binary`), entradas preexistentes de `URLBlocklist`/`WebsiteFilter.Block`, exceções e adições/alterações feitas por terceiros durante a sessão (cedendo posse de slots modificados externamente). Validado nos unitários (`PoliticasTestes.cs`) e no Registro real do runner (`Politicas_Preexistentes_PreservaERestauraTiposEValoresExatos_EVerificaNavegadoresNoRunner`).
- **Chaves-pai do fornecedor:** a regressão do Actions `50180523377` (`InvalidOperationException` em `SOFTWARE\Policies\Microsoft`) foi corrigida em `bb9b651` separando `CaminhoPermitidoParaChave` (permite apenas remoção de chave vazia nos 4 fornecedores) de `CaminhoPermitidoParaValor` (restrito às chaves dos 4 navegadores), com teste de regressão dedicado (`PoliticasTestes.cs:290-304`).
- **Sobreposição manual + agenda (H4), adição R3, reaplicação e reinício:** cobertos no teste unitário `W04_MotorServico_SobreposicaoAgendaEManual_AdicaoR3_ReaplicacaoEReinicioSemResiduos` (`PoliticasTestes.cs:386-471`) e no teste de serviço real `Servico_SessaoEAdicaoR3EReinicio_AplicaERevertePoliticasSemResiduos` (`ServicoSistemaTestes.cs:250-295`).
- **Falha parcial por navegador:** isolada por `try/catch` em `AplicadorPoliticas.Aplicar` e `Reverter`, com retentativa no próximo `Tick`; ressalvas de atomicidade na criação inicial e persistência pós-`GarantirChave` listadas no Achado 4.
- **Guardas de segurança local:** `RegistroWindowsPoliticas` e `AplicadorPoliticas.ValidarCaminhoFirefox` recusam operar fora do serviço ou do GitHub Actions (`PoliticasTestes.cs:142-169`).

### 2. Verificação da pendência W02/W09 (`googlevideo.com` e Google Drive)
- **O que a prova do Drive realmente cobre (`evidencias/W04/runner/politicas-w02-drive-diagnostico.log`):**
  - Confirma que `drive.google.com` **não** é bloqueado por `URLBlocklist` (redirecionou normalmente para a tela de login `accounts.google.com`, `ok=True`), enquanto `www.youtube.com` e `r1---sn-test.googlevideo.com` foram bloqueados (`ERR_BLOCKED_BY_ADMINISTRATOR`).
  - **Não houve reprodução real de vídeo do Google Drive** (nenhum vídeo público de aula sem login/dados pessoais no runner).
- **Conclusão:** a pendência **W02/W09 permanece aberta** em `PENDENCIAS.md` (não encerrada; `listas/padrao.json` mantida inalterada conforme decisão correta).

### 3. Ordem dos testes, contagens e verificações independentes
- **Ordem teste-primeiro:** confirmada (`15b3b93` vermelho em `01-teste-falhando.{log,png}` → `59e1005` implementação → `d497edb` regressão vermelha em `01b-regressao-falhando.{log,png}` → `bb9b651` / `77f7318` correções).
- **Execução local independente (apenas testes puros, sem `Sistema` nem `Ferramentas_CapturarTela`):**
  - `dotnet test windows/Foco.sln --configuration Release --filter "Categoria!=Sistema&FullyQualifiedName!~Ferramentas_CapturarTela"`:
    - `Foco.Nucleo.Testes`: **399** aprovados, 0 falhas;
    - `Foco.App.Testes`: **23** aprovados, 0 falhas;
    - `Foco.Sistema.Testes` (não-sistema): **8** aprovados, 0 falhas;
    - **Total local:** **430** aprovados, 0 falhas (confere com o declarado).
  - Build DEV (`FOCO_ESPERA_DEV=true`, `dotnet test windows/Foco.Nucleo.Testes -p:Dev=true --filter "FullyQualifiedName~Limites_BuildDev"`): **1** aprovado, 0 falhas.
- **GitHub Actions `50186187094` (SHA `77f731804a1e84e12f707b6efd5309825f4d15c2`):**
  - `unitarios`: **431** aprovados (`400` Núcleo com `Ferramentas_CapturarTela` + `23` App + `8` Sistema não-sistema) + **1** teste DEV (`evidencias/W04/unitarios/{unitarios,dev}.log`).
  - `sistema`: **20** aprovados, 0 falhas (`evidencias/W04/runner/sistema.log`).
- **PNGs verificados:** `03-chrome-bloqueado-politica.png` ("This page is blocked — Your organization doesn't allow you to view this site"), `03b-chrome-politicas-ativas.png` (`DnsOverHttpsMode=off`, `URLBlocklist=["example.com","instagram.com","youtube.com"]`, `DefaultBrowserSettingEnabled=false` preservado), `politicas-1-aba-antes.png` e `politicas-3-depois-reverter.png` (este último gerado pela **nova instância** `cdpNovo`, não pela instância aberta).

---

## Lista numerada de correções e regressões exigidas (para rodada 2)

1. **Corrigir a liberação efetiva no navegador Chromium já aberto após `Reverter()` (R4, Achado 1):**
   - Implementar notificação oficial de recarga de políticas do Windows em `AplicadorPoliticas` (ex.: P/Invoke de `RefreshPolicyEx(true, RP_FORCE)` em `userenv.dll` e/ou `SendNotifyMessage(HWND_BROADCAST, WM_SETTINGCHANGE, 0, "Policy")` após alterações efetivas em `Aplicar` e `Reverter`, sem encerrar navegadores nem tocar em perfis pessoais).
   - **Regressão exigida (Actions):** restaurar em `Politicas_Chrome_URLBlocklist_BloqueiaComErroDePolitica_EAbasAbertas` a asserção de que a **instância já aberta** do Chrome volta a abrir `https://example.com` automaticamente (`voltouDinamico == true`) em tempo curto (ex.: ≤ 15 s) **sem** abrir `chrome://policy` e sem abrir nova instância, gerando `politicas-3-depois-reverter.png` a partir da instância já aberta (mantendo `cdpNovo` apenas como checagem adicional).
   - *Contingência técnica honesta:* caso seja comprovado empiricamente no runner que `RefreshPolicyEx` + `WM_SETTINGCHANGE` não provocam recarga da remoção no Chromium (por limitação do próprio Chromium ao remover `URLBlocklist`), testar se atualizar/limpar valores antes da remoção dispara o watcher; se mesmo assim for impossível sem fechar o navegador ou tocar no perfil pessoal, trazer evidência empírica dos mecanismos testados e proposta formal de mitigação/decisão §9.1 para avaliação na rodada 2.
2. **Tratar formalmente a divergência da aba previamente carregada e provar navegação/sub-requisição na aba aberta (Achado 2):**
   - Registrar decisão explícita em `DECISOES-AUTONOMAS.md` (conforme `PLANO.md` §9.1) explicando que políticas nativas (`URLBlocklist` / `WebsiteFilter`) não substituem retroativamente o DOM estático de uma aba ociosa já renderizada, e que não forçamos fechamento de navegadores nem edição de perfis pessoais para proteger dados do usuário.
   - Provar no teste de sistema que, na aba já aberta, a próxima navegação/reload após `Aplicar()` + notificação oficial é bloqueada por `ERR_BLOCKED_BY_ADMINISTRATOR`.
3. **Ampliar prova real para Edge e Firefox instalados no runner e formalizar limites de Brave/Firefox (Achado 3):**
   - Adicionar prova de execução real no **Edge** (`msedge.exe`, `Edge=SIM` no runner) validando bloqueio por política e liberação após reversão sem intervenção.
   - Validar execução real do **Firefox** (`firefox.exe`, `Firefox=SIM` no runner) lendo o `policies.json` gerado (ou, se houver limitação técnica comprovada do Firefox headless no runner, registrá-la com evidência) e documentar em `DECISOES-AUTONOMAS.md` e `PENDENCIAS.md` a ausência de hot-reload no Firefox para instâncias abertas e a pendência do **Brave** (ausente no runner) para W11.
4. **Tornar a persistência do manifesto realmente atômica e segura contra falha parcial após `GarantirChave` (Achado 4):**
   - Em `AplicadorPoliticas.GravarTextoAtomico`, usar gravação em `.foco.tmp` + `File.Move`/`File.Replace` também quando o arquivo de destino ainda não existir.
   - Em `AplicarChromium` e `AplicarFirefoxRegistro`, persistir o manifesto logo após `RegistrarNovasChaves` quando houver chaves criadas, e só registrar `regMan` em `manifesto.Registros` após a primeira mutação/criação efetiva.
   - **Regressões unitárias exigidas:** teste provando criação inicial atômica sem resíduo `.foco.tmp` e teste simulando falha após `GarantirChave(subLista)` numa 2ª chamada de `Aplicar`, confirmando que `Reverter()` remove a subchave criada.
5. **Higiene (Achado 5, aproveitando a rodada 2):**
   - Remover as duas linhas duplicadas em `PENDENCIAS.md:14-15`;
   - Tratar `TipoValorRegistro.Outro` de forma conservadora em `SnapshotValor` e elementos não-string em `WebsiteFilter.Block` lançando `PoliticaExternaInvalidaException`.

---

## Limites desta revisão
- Nenhum arquivo de implementação, teste, evidência, `PLANO.md` ou `android/` foi editado.
- Nenhuma operação tocou em Registro real, serviços do Windows, navegadores, arquivos de política reais ou configurações locais; não houve captura de tela local, definição de `GITHUB_ACTIONS` local nem disparo de novos runs no Actions.
- A pendência `W02/W09` (`googlevideo.com` vs. reprodução real de vídeo do Google Drive) permanece aberta por não haver reprodução de vídeo real no runner.
