# W04 — Resposta à revisão da rodada 1

**Rodada 2 bloqueada em R4.** O último Actions passou os unitários e 20 dos 22 testes de sistema. A liberação na mesma instância falhou em Chrome e Edge. A contingência solicitada foi executada e a proposta do §9.1 está abaixo.

## 1. Liberação do Chromium na instância aberta (R4)

O aplicador pede atualização da política de computador com `RefreshPolicyEx(TRUE, RP_FORCE)` e envia `WM_SETTINGCHANGE` com `Policy`. Faz isso depois de mutações efetivas e registra os retornos das duas APIs. No Chromium para Windows, o carregador de políticas usa `RegisterGPNotification` para receber notificações de Diretiva de Grupo. [Código do carregador do Chromium](https://github.com/chromium/chromium/blob/main/components/policy/core/common/policy_loader_win.cc)

A asserção exige `voltouDinamico = True` em até 15 segundos desde a chamada a `Reverter()`, na mesma aba e na mesma conexão de depuração, sem abrir a página de políticas. A instância nova serve de controle adicional.


| Verificação no mesmo navegador | Chrome | Edge |
|---|---|---|
| Reversão direta com as duas notificações bem-sucedidas | `voltouDinamico=False` em 14,2 s | `voltouDinamico=False` em 14,3 s |
| Regra de `example.com` substituída por `foco-teste.invalid`, com a chave ainda presente e as duas notificações | Seguiu bloqueado até 14,4 s | Seguiu bloqueado até 14,6 s |
| Valores do Foco removidos, com a chave ainda presente e as duas notificações | Seguiu bloqueado até 14,1 s | Seguiu bloqueado até 14,2 s |
| Reversão final e navegação em processo novo | Sem erros e HTTP 2xx | Sem erros e HTTP 2xx |

Nos dois experimentos com valores, o runner confirmou novamente `ERR_BLOCKED_BY_ADMINISTRATOR` na mesma aba antes da alteração. As falhas subsequentes continuaram sendo o erro de política. O retorno bem-sucedido das APIs confirma o envio da solicitação de recarga. O resultado da navegação mostra que o Chromium não liberou o domínio na janela medida. As capturas de liberação dependem do êxito na instância aberta e não foram geradas. [Log do Chrome](../evidencias/W04/rodada2-runner/50200920284/sistema/politicas-chrome-resumo.log) · [Log do Edge](../evidencias/W04/rodada2-runner/50200920284/sistema/politicas-edge-resumo.log)

**Proposta ao revisor conforme §9.1.** Manter a W04 bloqueada para produção enquanto não houver liberação automática testada. Preservar os testes estritos. Se o revisor decidir simplificar o escopo, retirar a aplicação automática das políticas de navegador do caminho de produção e manter a proteção já comprovada via hosts até surgir um mecanismo reversível, considerando a camada DNS no próprio escopo da W09. A reversão dessa decisão exige um teste na mesma instância com erro de política na sessão e liberação dentro de 15 segundos ao encerrar. Evitar encerramento forçado, recarga manual e alterações de perfis pessoais como condição de liberação.

## 2. Aba previamente carregada

O teste carrega a página antes de aplicar a política e observa o conteúdo da aba ociosa. Em seguida, tenta recarregar ou navegar na mesma aba e exige `ERR_BLOCKED_BY_ADMINISTRATOR`, com captura do bloqueio. A proposta para a próxima revisão, conforme o §9.1 do plano, limita o objetivo à navegação ou recarga subsequente. O navegador mantém o DOM já renderizado enquanto a aba está ociosa. O Foco preserva os processos, abas e perfis pessoais. No runner, a aba ociosa permaneceu renderizada em ambos. O erro de política apareceu na terceira tentativa de navegação em Chrome e Edge. [Captura do Chrome](../evidencias/W04/rodada2-runner/50200920284/sistema/03-chrome-bloqueado-politica.png) · [Captura do Edge](../evidencias/W04/rodada2-runner/50200920284/sistema/politicas-edge-bloqueado.png)

## 3. Edge, Firefox e Brave

O teste do Edge exige `msedge.exe` e usa o mesmo procedimento do Chrome. O teste do Firefox usa WebDriver BiDi no `firefox.exe`, sem política Mozilla no Registro para isolar o arquivo, e verifica o código do bloqueio antes e depois da reversão e a abertura do site em um processo novo. No Firefox, o runner recebeu NS_ERROR_BLOCKED_BY_POLICY com o arquivo presente e na mesma instância após sua remoção. O processo novo carregou o documento de example.com. [Log do Firefox](../evidencias/W04/rodada2-runner/50200920284/sistema/politicas-firefox-resumo.log)

A limitação de recarga do Firefox e a prova pendente do Brave na W11 constam de `DECISOES-AUTONOMAS.md` e `PENDENCIAS.md`. O Firefox é uma limitação de R4 a decidir pelo revisor antes da instalação de produção.

## 4. Atomicidade e chaves órfãs

A criação de manifesto e `policies.json` grava em `.foco.tmp` no mesmo diretório e publica com `File.Move` ou `File.Replace`. O aplicador registra e persiste imediatamente as chaves recém-criadas. Se a persistência falhar, tenta remover as chaves novas vazias em ordem inversa. O cenário de falha após a criação da sublista executa uma reversão por um novo aplicador, lendo o manifesto do disco. Há cobertura para Chromium e Firefox no Registro.

## 5. Tipos externos e duplicidade

O aplicador recusa sobrescrever valores cujo tipo não pode restaurar. A leitura de `WebsiteFilter.Block` valida que todos os itens sejam strings durante aplicação e reversão e lança `PoliticaExternaInvalidaException` para itens inválidos. Foram removidas as duas entradas duplicadas de `PENDENCIAS.md`.

## Validação

- `8ad39d9` registrou os testes antes do código. O [log vermelho inicial](../evidencias/W04/rodada2-01-teste-falhando.log) registra 7 falhas esperadas.
- `daded8e` registrou a [regressão adicional](../evidencias/W04/rodada2-01b-persistencia-falhando.log) de falha na gravação inicial do manifesto.
- Localmente, **437** testes Release e **1** teste DEV passaram. Testes de sistema e a captura de tela foram excluídos dos comandos locais. [Release](../evidencias/W04/rodada2-02-release.log) · [DEV](../evidencias/W04/rodada2-03-dev.log)
- O Actions [50197809605](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50197809605) parou em um teste preexistente de relógio. O teste falhou após 8 segundos com resultado compatível com duas das três tarefas simuladas concluídas no prazo. O job de sistema foi pulado. [Log](../evidencias/W04/rodada2-runner/tentativa-50197809605/unitarios.log)
- O Actions [50198412690](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50198412690) passou **438** unitários e **1** DEV. No sistema, **19** passaram e **3** falharam pela dependência do texto da página de example.com. O Firefox já havia retornado o erro de política antes e após a reversão na instância aberta e o sucesso de navegação no processo novo. O commit d27166d troca a checagem de texto por HTTP 2xx no Chromium e confirmação da navegação e do documento no Firefox. [Sistema](../evidencias/W04/rodada2-runner/50198412690/sistema/sistema.log) · [Firefox](../evidencias/W04/rodada2-runner/50198412690/sistema/politicas-firefox-resumo.log)
- O Actions [50200920284](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50200920284) testou `d27166d`. `unitarios` ficou verde com **438** testes e **1** DEV. `sistema` executou os **22** previstos, com **20 aprovados** e **2 falhas**, ambas na liberação em instância aberta. Firefox, restauração do Registro e integração do serviço passaram. [Log do sistema](../evidencias/W04/rodada2-runner/50200920284/sistema/sistema.log) · [Log unitário](../evidencias/W04/rodada2-runner/50200920284/unitarios/unitarios.log) · [Log DEV](../evidencias/W04/rodada2-runner/50200920284/unitarios/dev.log)
