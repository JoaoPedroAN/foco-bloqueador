# W06: revisão, rodada 1

**REPROVADO.** São 3 correções pequenas, todas de prova. O código da W06 está correto e os testes do plano existem e passam. Faltam a prova da bandeja e o print da aba Lista, que o plano pede, e o teste de regressão que o AGENTS.md exige.

- Commits revisados: `d0dcfb5` (testes primeiro), `8f57917` (código), `5416652` (teste do impostor mais robusto) e `2ea693b` (evidências).
- Actions: execução 50054144957, no commit `5416652`.
- Revisor: Opus 5.5. Data: 17/12/2026.

## Correções obrigatórias

### 1. Não há prova do ícone da bandeja com o tempo restante (Tarefa 3)
- **O que o plano pede.** O objetivo da W06 diz: "vê a contagem regressiva na janela **e no ícone da bandeja**". A Tarefa 3 é "Ícone na bandeja com tempo restante. *Pronto:* print".
- **O que existe.**
  - `Foco.App/Bandeja.cs` desenha os minutos no ícone e mostra a dica "Foco: faltam … (até HH:MM)".
  - Nenhum print mostra esse ícone. Em `app-1` a `app-6`, a área de notificação do runner só tem os ícones do sistema; o do Foco deve estar escondido no menu "^".
  - Nenhum teste cobre o texto do ícone.
- **O que fazer.** Qualquer uma das duas opções serve:
  - **(a)** Tirar a regra de texto de `Bandeja.Atualizar` para uma função pura, por exemplo `TextoDaBandeja(StatusViewModel) -> (texto, dica)` no núcleo, e testar os casos:
    - 45 min → "45" e "Foco: faltam 00:45:00 (até HH:MM)";
    - ≥ 100 min → "Nh";
    - serviço indisponível → "!";
    - sem sessão → "F";
    - dica com no máximo 63 caracteres.
    Além disso, gerar o PNG do ícone desenhado (`Desenhar("45", true)` salvo em `evidencias/W06/03c-icone-bandeja.png`, ampliado para ficar legível).
  - **(b)** No teste de interface do runner, abrir o menu "^" da bandeja ou levar o ícone para a barra, e capturar a tela com o ícone mostrando os minutos.
- Prefiro a (a): é rápida, é determinística e não gasta Actions.

### 2. Falta o print da aba Lista (Tarefa 2: "Telas … *Pronto:* print revisado pelo Opus")
- Revisei 4 telas da aba Sessão: escolha, confirmação, sessão ativa e serviço indisponível, além do impostor. Gostei de todas (ver abaixo).
- Não existe nenhum print da **aba Lista**, que é a outra metade da Tarefa 2 e do objetivo ("edita a lista; durante a sessão, só o botão Adicionar fica habilitado"). Ela é provada por automação de interface (`Tela_ListaDuranteSessao_SoOBotaoAdicionarFicaHabilitado`), mas não posso aprovar o visual de uma tela que nunca vi.
- **O que fazer.** Em `TelaTestes`, gerar dois PNGs com `aba: 1`:
  - `03d-lista-durante-sessao.png`: Remover e grupos desabilitados, Adicionar habilitado, e a mensagem "Remoção travada até HH:MM", se ela aparecer;
  - `03e-lista-fora-da-sessao.png`.
- O mecanismo já existe (`Inspecionar(..., png:, aba: 1)`).

### 3. Falta o teste de regressão da correção do `capturar-tela.ps1`
- O construtor mesmo levantou isso. O AGENTS.md diz: "Todo bug corrigido ganha um teste de regressão". O bug era que `-Saida` com caminho absoluto era colado à pasta atual.
- **O que fazer.** Em `FerramentasTestes.cs`, criar um teste que rode `capturar-tela.ps1 -Saida <caminho absoluto numa pasta temporária>` e confira que o PNG foi criado nesse caminho, e não embaixo da pasta atual.
  - Pode rodar no notebook: só tira um print da tela e grava num arquivo temporário, sem mexer no sistema.
  - Se o ambiente não tiver tela, o teste pode ser `Skip`.
- O print 01 (vermelho) pode ser o do teste rodando contra a linha antiga.

Nenhuma das três exige nova execução dos testes de sistema. Basta o push com o Actions verde, os prints 01 e 02 da rodada 2 e os PNGs novos.

## O que conferi

### Testes do plano ("Teste que prova")
| Teste do plano | Onde | Situação |
|---|---|---|
| `Inicio_ExigeConfirmacaoAntesDeEnviar` | `InterfaceViewModelsTestes.cs:43` | existe e passa |
| `Inicio_RecusaDuracaoForaDosLimites` | `:80` (Theory) | existe e passa |
| `Tela_NaoExisteBotaoParar` | `Foco.App.Testes/TelaTestes.cs`: 4 situações (serviço indisponível, escolhendo, confirmando, sessão ativa) e mais a Lista | existe e passa |
| `Lista_SoAdicionarDuranteSessao` | `:240` | existe e passa |
| Tarefa 4: mensagem se o serviço não está rodando | `Status_ServicoIndisponivel_MostraMensagemClaraERecuperaDepois` e o print `app-4` | existe e passa |

- Há outros 16 testes de ViewModel: fuso, extremos dos limites, campo livre, atalhos fora do limite desabilitados, recusa do serviço, contagem pelo contador monotônico e nunca negativa, painéis exclusivos.
- Há também 5 testes de segurança do cliente do pipe: PID que confere, impostor, sem servidor, `PidDoServico` inexistente e ACL.
- No runner, `Interface_IniciaSessaoPelaJanela_BloqueiaMostraContagemEAvisaSeOServicoCai` usa o app DEV de verdade ligado ao serviço de verdade.

### Ordem teste → código
- `d0dcfb5` contém só os testes. O print `01` mostra a falha de compilação: faltam `StatusViewModel`, `IClienteServico` e, nos testes de sistema, `File`/`Path`, porque o SDK do WPF remove os usings implícitos.
- **Falta do `01b` (Actions vermelho): aceito.** O plano da W06 pede "01/02 `print-teste.ps1`" e não exige a execução vermelha no Actions. O vermelho local por falta de tipos basta, como nas W03 e W05.

### Testes locais (sem Sistema)
**278 aprovados, 0 falhas:**
- 264 em Nucleo.Testes;
- 7 em App.Testes;
- 7 em Sistema.Testes que não são de sistema.

### Actions 50054144957
- Verde: `unitarios` e `sistema` com `success`.
- O workflow agora exige `Passed: 11`.
- **Baixei o artefato `evidencias` e li o `sistema.log`:** `Total tests: 11 / Passed: 11`. Inclui o teste novo da janela (15 s) e os 10 anteriores.

### Prints: abri 16 PNGs
São os da pasta `W06/` e os `app-1` a `app-6` e `app-3b`:
- **01 e 02:** conferem com o descrito acima.
- **03-local-janela-servico-indisponivel:** desenhado na memória, sem mostrar janela no notebook e sem serviço.
- **03b:** contagem 00:45:00.
- **03 = app-3:** janela real no runner, contagem 00:00:57 e "Bloqueio até 12:45".
- **04:** Actions verde.
- **app-1:** escolha. Os atalhos aparecem desabilitados porque o DEV só aceita de 1 a 5 min, e o texto "Entre 1 min e 5 min" aparece.
- **app-2:** a confirmação mostra "Não será possível parar até 12:45…". Os botões são "Confirmar e iniciar" e "Voltar".
- **app-3b:** `instagram.com A 0.0.0.0` com `Foco.App` rodando.
- **app-4:** serviço parado e o aviso vermelho claro.
- **app-5:** impostor e o aviso "O programa que respondeu não é o serviço do Foco. Por segurança, nada foi enviado."
- **app-6:** o serviço volta e a sessão aparece de novo (00:00:55).

**Avaliação visual:** telas legíveis, em português, sem botão de parar, hierarquia boa (título, número grande, hora de fim) e uma explicação curta e honesta ("Não existe botão para parar: é assim que a sessão funciona"). Aprovadas, com a ressalva da aba Lista (correção 2).

### Checagem do dono do pipe contra impostor: **ACEITA**
- `ClientePipe.EnviarAsync` conecta, chama `GetNamedPipeServerProcessId` e compara com o PID do serviço (`sc queryex`, que qualquer usuário pode consultar). **Antes de escrever qualquer byte.** Se não conferir, lança `ServidorDoPipeInvalidoException`, que é uma `ServicoIndisponivelException`. A tela trata isso como indisponível, com uma mensagem específica.
- **Provas:**
  - unitário `ClienteServico_RecusaServidorQueNaoEOServico_ENaoEnviaNada`: o impostor registra se recebeu alguma linha, e não recebe;
  - runner, passo 5: com o serviço parado, `sc queryex` dá PID 0 e o validador recusa.
- **Análise de ameaça:**
  - Com o serviço de pé, um usuário comum não consegue criar uma instância concorrente, porque a ACL não dá `CreateNewInstance` (testado em `ServidorPipe_Seguranca_*`).
  - Com o serviço parado, o impostor só consegue negar serviço; não consegue enganar o app nem receber comandos.
  - Uma corrida em que o PID seja reaproveitado entre a consulta e a conexão é desprezível.
- Ver a sugestão 2 para fechar o caso "impostor cria o cano antes de o serviço subir".

### Teste de interface que procura botão de parar: **ACEITO**
- **Unitário (`TelaTestes`):**
  - Monta a janela real (`JanelaPrincipal` com os ViewModels) só na memória, sem mostrá-la, em 5 estados.
  - Percorre a árvore de automação (UI Automation peers) só pelos elementos visíveis.
  - Falha se algum botão casar com `parar|cancelar|encerrar|desistir|interromper|finalizar|stop|sair da sess`, e exige que existam botões nos estados em que deve haver.
- **Runner:** faz a mesma busca com UI Automation de verdade (`AutomationElement`) na janela do processo real, antes e durante a sessão.
- **Limite:** o menu de contexto da bandeja não é varrido (ver a sugestão 3). Hoje os itens são "Abrir o Foco" e "Fechar este programa (o bloqueio continua)". Nenhum deles para a sessão.

### Fechar a janela durante a sessão só esconde: **ACEITO**
- `JanelaPrincipal.OnClosing` cancela o fechamento e chama `Hide()` quando há sessão ativa. Sem sessão, a janela fecha de verdade.
- "Fechar este programa (o bloqueio continua)" na bandeja encerra só o app. O bloqueio é do serviço, então isso não enfraquece nada; o texto do menu é honesto.
- A instância única por mutex evita duas janelas.
- Não há teste (é código da janela). Ver a sugestão 4.

### Os pontos que o construtor levantou
- **`capturar-tela.ps1` sem regressão:** vira a correção 3.
- **Sem `01b`:** aceito (ver acima).
- **Acentos quebrados antigos:** não bloqueia. O "cÃ³digo" do `hosts-3` continua na saída do Chrome headless lida pelo PowerShell 5.1.

### Segurança e notebook
- O notebook está limpo:
  - 0 linhas FOCO no hosts;
  - nenhum serviço Foco;
  - nenhuma pasta `C:\ProgramData\FocoDev`;
  - nenhum processo `Foco.App` aberto.
- Os testes de interface locais não mostram janela nenhuma.
- Nada de segredo no diff.

## O MVP (F00 a W06) cumpre a Fase 1?

O objetivo da Fase 1: "o usuário consegue iniciar uma sessão no notebook e Instagram/YouTube/redes não abrem em nenhum navegador até o fim, mesmo reiniciando".

| Parte do objetivo | Provado? | Onde |
|---|---|---|
| Iniciar uma sessão pela interface, com aviso P4 | sim, no runner com app e serviço reais | `Interface_IniciaSessaoPelaJanela_*`, `app-1` a `app-3` |
| Instagram/YouTube/redes bloqueados enquanto dura | sim: DNS 0.0.0.0 e `ERR_ADDRESS_INVALID` no Chrome | W03, W05, `app-3b` |
| Sem como parar antes do fim | sim: não existe o comando (`parar` recusado pelo pipe), não existe o botão (UI Automation), remoção travada (W02), arquivo travado não solta (W05 r2) | W02, W05, W06 |
| Até o fim, e solta sozinho | sim: hosts volta com o hash idêntico | W05 `servico-6`, W03 `hosts-5` |
| Mesmo reiniciando | **simulado:** serviço parado, hosts limpo e religado; taskkill volta em 1,5 s; a sessão sobrevive sem rede | W05. É o que o plano define para o runner. |
| "No notebook" | **ainda não, por desenho do plano:** o usuário só instala depois da W10/W11 | PLANO, marco MVP |

**Conclusão:** de ponta a ponta, o MVP cumpre a Fase 1 **no ambiente que o plano definiu para prova** (o runner). Os limites são conhecidos e já têm recurso marcado:
1. reinício real da máquina e proteção contra administrador, na W08;
2. "em nenhum navegador": só o Chrome foi testado. Firefox e Edge com DNS seguro (DoH) e o `googlevideo.com` ficam para a W04/W09, como já está em `PENDENCIAS.md`;
3. bloqueio de aplicativos (processos), em recursos futuros.

Depois das 3 correções acima, o MVP pode receber a tag `mvp-windows`.

## Sugestões (não bloqueiam)
1. Os avisos CA1416 no Actions (`PipeClienteSegurancaTestes.cs`) vêm de APIs só do Windows num projeto multiplataforma. Para tirá-los: `[SupportedOSPlatform("windows")]` na classe, ou `net10.0-windows` no projeto de testes.
2. Na hora de subir, o serviço poderia criar o primeiro cano com `PipeOptions.FirstPipeInstance`. Se um impostor já tiver o nome, a criação falha, o serviço registra no log "nome do cano ocupado por outro processo" e tenta de novo. Isso deixa a negação de serviço visível, em vez de silenciosa.
3. Incluir os itens do menu da bandeja na varredura de palavras proibidas (é só testar o texto dos itens).
4. Levar a decisão "esconder ao fechar" para o ViewModel (`DeveEsconderAoFechar => Status.SessaoAtiva`) e testar, para não depender só do código da janela.
5. O passo 6 do teste de interface aceita `TextoContagem` **ou** `BotaoIniciar`. Se a sessão de 1 min ainda estiver ativa (está: 00:00:55 no print), vale exigir `TextoContagem`, para provar que a janela retoma a sessão.
6. Os acentos quebrados antigos (`hosts-3`) e o hosts em UTF-16 continuam pendentes. Podem ficar para a W11.
