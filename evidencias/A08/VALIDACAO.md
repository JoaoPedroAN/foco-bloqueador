# Android · A06 rodada 3 e A08

[Casos do painel](../../android/CASOS-A06.md) e [casos de agenda](../../android/CASOS-A08.md). Execuções em runners descartáveis. Os números de run abaixo abrem os artefatos evidencias-unitarios e, quando chegou ao Android 17, evidencias-emulador. Nenhuma aprovação de revisão.

| SHA | Actions | Observação |
|---|---|---|
| 176ac68 | [50330246104](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50330246104) | 13/13 instrumentados. A05 externo falhou após P2. Em a05-falha.png, Informações do Foco Dev continuava aberta com Force stop e Uninstall. O log registra espera excedida por BloqueioActivity. |
| d232685 | [50330777302](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50330777302) | Dois erros JVM entre 200 em DEV. O controlador recusava início offline e não retornava a recusa correta de minuto alterado. O emulador não chegou a rodar neste vermelho. |
| 0a86396 | [50364492140](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50364492140) | JVM 399 passaram, 1 ignorado. Instrumentados 13/14. A sessão integrada passou. Na lista isolada o callback recebeu zero itens. Causa do clique perdido não isolada. |
| 10f464a | [50364739383](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50364739383) | 26 falhas em 231 testes com a agenda inativa. Casos de master, blob bbab595d0053fd92d4b98581ba49822a8cb347e0. |
| 48ffef3 | [50365136392](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50365136392) | Falha ao resolver plugin Compose. Não é prova funcional. |
| 8429fef | [50365592303](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50365592303) | 31 casos compartilhados passaram. Único erro entre 232 foi a primeira gravação de agenda em ControleSessaoTeste. |
| 4ff92b7 | [50366287310](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50366287310) | JVM 463 passaram, 1 ignorado. Emulador 15/17. A06 passou inclusive lista. Agenda_ApagarDuranteJanela_Recusado passou. Faltaram o item Alarmes exatos e o túnel após 20 s. |

## Resultado de d9fcc6715d9993ddbed5acfe456f110916c7b18c

[Run 50369508750](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50369508750) **vermelho no script externo A05**. [JVM](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50369508750/artifacts/17260130219) com 467 sucessos e 1 ignorado. [Emulador](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50369508750/artifacts/17261016208) com 18/18 instrumentados. APK DEV 17259865405, exclusivo de teste.

[Capturas e resumos conferidos](50369508750/). A06-01 a 05 repetem os cenários abaixo. O teste isolado confere o campo e aciona a semântica do botão. A prova integrada mantém clique, revogação por appops e recriação, nova verificação e sessão real. O aviso offline e a reabertura do diálogo são simulados em Compose. O teste não percorreu um diálogo real de recusa da VPN pelo usuário.

- [Horários](50369508750/a08-01-horarios.png) mostra dias, 22h–06h, botão de salvar, aviso de alarmes pendentes e orientação de Acessibilidade. O checklist foi localizado por texto.
- [Janela simulada](50369508750/a08-02-bloqueio.png) mostra Bloqueado até 13h05. Agenda_JanelaComeca_VpnLiga avança o relógio do controlador até 13h, chama a verificação diretamente, exige túnel 10.77.0.2, abre o alvo e exige retirada do túnel no fim. Agenda_ApagarDuranteJanela_Recusado exercita a recusa no controlador. As regras compartilhadas e a restauração após reinício lógico são testes JVM.
- [Informações do app](50369508750/a05-falha.png) continuou acessível. a05-provas.log registra sucesso de P2_InicioRecusadoComDnsEstrito_ERedeLivre e P2_DnsAutomatico_FiltragemSeletiva antes do tempo excedido aguardando BloqueioActivity.

Não se comprovou entrega de alarme exato pelo Android, disparo periódico após 15 minutos, autorização pelo atalho, cadastro completo pela UI ou boot real com agenda. A edição de uma nova regra enquanto há mudança pendente exige cancelar a pendência ou aguardar sua aplicação. Sem permissão exata o sistema pode atrasar a verificação. A08 não está liberada.

## Leitura visual e assertivas

No run 50366287310, a06-01 mostra estados e orientação, a06-02 mostra 17h05 e os dois avisos, a06-03 mostra 42 segundos simulados, a06-04 mostra a edição com teclado e campo limpo, a06-05 mostra 58 segundos reais em DEV. A confirmação de VPN é explícita. Administrador e bateria pendentes geram avisos. A contagem menor, a comparação do minuto, a presença e retirada de 10.77.0.2, a adição e a remoção após expiração são assertivas de PainelFocoIntegradoTeste. A ressíncronia offline e a recusa de gravação atrasada são provas JVM.

## Limites

A proteção A05 continua bloqueada. Na terceira rodada a identificação no diálogo genérico e a recuperação do leitor DNS ficaram pendentes. O teste externo de Informações do app pode falhar mesmo com os instrumentados verdes. Não houve teste de substituição de outra VPN real, instalação física nem liberação de produção. O [roteiro A07](../../android/ROTEIRO-TESTE-CELULAR.md) é preparatório.
