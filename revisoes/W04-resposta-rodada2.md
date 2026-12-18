# W04 — Resposta ao parecer da rodada 2

A W04 foi isolada do serviço distribuído, inclusive no DEV. A decisão proposta para a revisão final é **bloqueada (§9.1c)**. O bloqueio de domínios entregue usa hosts, e o serviço mantém a recuperação das alterações registradas por instalações anteriores.

## Atendimento às seis diretrizes

1. **Regressões antes da implementação.** O commit `8a23caa` registrou as regressões com `[skip ci]`. Contra a implementação anterior, o motor criou um manifesto durante o bloqueio e a recuperação apagou um manifesto com conteúdo JSON `null` quando a quarentena estava ocupada. A regressão com JSON malformado já passava na máquina local. O [log](../evidencias/W04/rodada3-01-teste-falhando.log) e a [captura](../evidencias/W04/rodada3-01-teste-falhando.png) registram as três execuções filtradas. Os testes de sistema foram preparados nesse commit para execução exclusiva no Actions.
2. **Aplicação automática removida.** O ciclo do serviço deixou de gravar `URLBlocklist`, `WebsiteFilter`, `DnsOverHttpsMode` e `DNSOverHTTPS` em Chrome, Edge, Brave e Firefox. Fora de sessão manual ou agendada, a recuperação usa as entradas do manifesto legado e conserva as alterações de terceiros. Falhas mantêm as entradas pendentes para nova tentativa. Um manifesto ilegível permanece no caminho original se a quarentena falhar. O serviço só retoma a recuperação depois que acabam todos os bloqueios ativos.
3. **Caminho entregue no runner.** Os testes obrigatórios `Servico_W04_MantemPoliticasExternasEmTodoOCiclo`, `Servico_W04_RecuperaManifestoLegadoAposSessaoEPreservaTerceiros` e `Servico_W04_HostsBloqueiaELiberaMesmosNavegadoresEm15s` são executados com o serviço DEV instalado no runner. O primeiro compara presença das chaves, valores e tipos do Registro, bytes do arquivo do Firefox e ausência de manifesto novo durante início, adição R3, reaplicação, reinício, sobreposição e término. O segundo semeia alterações legadas e confere a restauração ao fim da sessão. O terceiro usa `github.com/robots.txt` como controle independente e `example.org` como alvo de uma nova navegação, com perfis descartáveis. Mede a liberação automática no mesmo contexto em Chrome, Edge e Firefox, incluindo um Firefox aberto durante o bloqueio, com prazo compartilhado de 15 segundos e verificação da restauração do hosts. A aba ociosa preserva o conteúdo que já renderizou.
4. **Ensaios experimentais preservados.** O job manual `politicas_experimentais` executa os ensaios de Chrome e Edge com a asserção estrita de liberação, o diagnóstico Drive/`googlevideo.com` e a caracterização da leitura de políticas na inicialização do Firefox. Esta última tem o marcador `Objetivo=Caracterizacao`. O experimento de reiniciar o Firefox caracteriza o comportamento atual. A futura prova de liberação terá de usar o mesmo processo. A checagem `Politicas_Preexistentes_PreservaERestauraTiposEValoresExatos_EVerificaNavegadoresNoRunner` continua no fluxo obrigatório.
5. **Limitações e reativação.** A prova via hosts usa domínios de teste e cobre as configurações padrão do runner. Ela deixa em aberto a cobertura de DoH via HTTPS na porta 443 e a reprodução de vídeos do Drive. Brave segue para W11. A aplicação de políticas só pode voltar após prova de bloqueio, efeito de DoH, preservação e restauração exata de configurações e liberação automática em até 15 s, por navegador, com o serviço real. Isso inclui navegadores abertos antes ou iniciados durante o bloqueio. Reavaliar a janela entre criação de chaves e persistência do manifesto e testar falhas de compensação. W09 precisa tratar o caminho DoH por HTTPS explicitamente. W08 e os componentes independentes de W09 podem seguir.
6. **Validação e evidências.** A validação local passou 439 unitários em Release e 439 em DEV, com zero falhas e zero ignorados. Foram excluídos da execução local os testes de sistema, o experimento e o teste de captura de tela. O workflow exige 20 passagens de sistema, zero falhas e zero ignorados e confere explicitamente os nomes dos quatro casos obrigatórios ligados à W04.

## Execução experimental

Disparar apenas no runner descartável do Actions, com a opção `politicas_experimentais` habilitada.

```powershell
gh workflow run windows.yml --ref master -f politicas_experimentais=true
```

O job usa o filtro `Categoria=PoliticasExperimental` no projeto `windows/Foco.Sistema.Testes`. Os ensaios diretos são pré-requisito de pesquisa para reativação. A entrega também exige novas provas com a composição real do serviço.

## Resultado do Actions

A primeira execução, [50205911023](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50205911023), passou 440 unitários, 1 verificação DEV e 19 de 20 testes de sistema. A prova de navegação parou no controle inicial, antes de iniciar a sessão. O conteúdo servido aos navegadores descartáveis havia mudado para um aviso multilíngue. A verificação passou a exigir a URL solicitada, HTTP 2xx e documento com texto, independentemente da redação da página. No Firefox, o teste lê o status HTTP da entrada de navegação. [Documentação de responseStatus](https://developer.mozilla.org/en-US/docs/Web/API/PerformanceResourceTiming/responseStatus). O [log da falha](../evidencias/W04/rodada3-runner/50205911023/sistema/sistema.log) e a [captura do Firefox](../evidencias/W04/rodada3-runner/50205911023/sistema/w04-hosts-firefox-antes.png) registram o ensaio.

A execução [50208465354](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50208465354), em `b683d6c`, também passou 440 unitários, 1 verificação DEV e 19 de 20 testes de sistema. Chrome, Edge e Firefox carregaram o controle inicial. A prova parou em uma asserção auxiliar, que somava a latência do comando de início ao tempo da sessão e obteve 64,054 s para um limite de 64 s. A versão seguinte verifica o tempo restante informado pelo serviço e mede a liberação a partir do limite inferior para o fim estimado após observar o bloqueio. A margem de arredondamento e a latência da consulta constam do log de tempo. O orçamento de liberação segue em 15 s. [Log do segundo ensaio](../evidencias/W04/rodada3-runner/50208465354/sistema/sistema.log).

A execução [50210899991](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50210899991), em `e3e6ce5`, passou 440 unitários, 1 verificação DEV e 19 de 20 testes de sistema. Chrome e Edge retornaram `ERR_ADDRESS_INVALID` no alvo. O Firefox iniciado durante a sessão retornou `NS_ERROR_UNKNOWN_HOST`. O Firefox já aberto recebeu HTTP 200 no alvo enquanto o hosts estava ativo. Como controle e alvo eram domínios do mesmo serviço de exemplo, o ensaio seguinte usa um serviço independente para a página de controle. A mudança elimina a conexão com o controle como explicação para um possível acesso ao alvo. O resultado da fase de bloqueio continua obrigatório. A medição de liberação segue para todos os navegadores que concluíram as tentativas da fase ativa. [Log do ensaio](../evidencias/W04/rodada3-runner/50210899991/sistema/sistema.log).

### Resultado final da rodada

O run [50213342744](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50213342744), em `6236301`, passou **440 unitários e 1 verificação DEV**. O job `sistema` teve **19 aprovações, 1 falha e zero ignorados** de 20 previstos. Os testes de isolamento das políticas e de recuperação do manifesto legado passaram. A prova de navegação reprovou pelo acesso indevido no Firefox já aberto.

| Processo no runner | Durante o bloqueio | Primeira resposta válida após o fim estimado |
|---|---|---:|
| Chrome já aberto | `ERR_ADDRESS_INVALID` | 1,553 s |
| Edge já aberto | `ERR_ADDRESS_INVALID` | 1,552 s |
| Firefox iniciado durante a sessão | `NS_ERROR_UNKNOWN_HOST` | 1,140 s |
| Firefox já aberto | HTTP 200 no alvo, com documento válido | HTTP 200 em 0,380 s. O processo também teve acesso durante o bloqueio. |

O controle independente carregou durante a sessão nos quatro processos. Após a expiração, o serviço reportou a sessão inativa, o hash do hosts coincidiu com o original e a resolução do alvo voltou ao normal no Windows. O ensaio mede o prazo a partir da estimativa conservadora calculada com o tempo restante recebido pelo pipe. A causa do acesso durante o bloqueio no Firefox já aberto ficou em aberto.

O CI obrigatório permanece vermelho. **O caminho afetado segue bloqueado para entrega** e a W04 continua isolada (§9.1c). As condições de reativação da camada e a cobertura do DoH seguem pendentes. Estas evidências foram obtidas no GitHub Actions.

- [Log completo de sistema](../evidencias/W04/rodada3-runner/50213342744/sistema/sistema.log) e [referência de tempo](../evidencias/W04/rodada3-runner/50213342744/sistema/w04-hosts-tempo.log).
- [Firefox já aberto durante a sessão](../evidencias/W04/rodada3-runner/50213342744/sistema/w04-hosts-firefox-bloqueado.png) e [Firefox iniciado durante a sessão, após a liberação](../evidencias/W04/rodada3-runner/50213342744/sistema/w04-hosts-firefox-durante-liberacao.png).
- [Unitários](../evidencias/W04/rodada3-runner/50213342744/unitarios/unitarios.log) e [verificação DEV](../evidencias/W04/rodada3-runner/50213342744/unitarios/dev.log).
