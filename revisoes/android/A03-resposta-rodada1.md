# A03 — Resposta à revisão da rodada 1

## Alta — Regressão fria e latência

O commit `85441c8` restaurou o caso frio antes da mudança de produção. O teste inicia a sessão de 1 minuto com `controle.iniciar` e mede a primeira abertura de `BloqueioActivity` antes de abrir `MainActivity`. Usa o botão “Voltar ao início” para sair do bloqueio e depois abre `MainActivity` sem extras. Em seguida mede a abertura aquecida na mesma sessão. Os dois casos verificam `Bloqueado até HH:MM`, registram o primeiro quadro submetido via `registerFrameCommitCallback` e confirmam o título pelo UI Automator. O teto de 1.000 ms vale em cada caso da entrada em `AlvoActivity.onResume` até o quadro. A consulta separada do UI Automator tem seu próprio tempo no log.

O run vermelho histórico [50181491183](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50181491183) (`340bedc`) registrou **1.004,84 ms** até o quadro e **1.156,64 ms** até a confirmação pelo UI Automator. O código de produção era idêntico ao do run aquecido da rodada 1 (`bec158a`). Os artefatos do run frio estão em [rodada2-base-fria-50181491183](../../evidencias/A03/rodada2-base-fria-50181491183/).

O log da falha fria indica 247,68 ms entre a abertura do alvo e a decisão e 757,16 ms entre a decisão e o quadro, dos quais 529,94 ms vieram após a retomada da tela de bloqueio. O serviço já inicializava o decisor e resolvia Home e discador ao conectar. A tela já usava Views nativas.

O commit `16171b4` passou a preparar os recursos da tela na conexão do serviço, incluindo a fonte das duas Views. A conexão também aquece a lista quando restaura uma sessão ativa. A tela agora monta título e botão com construtores nativos simples. A abertura usa o modo `singleTask` do manifesto e registra o instante de recebimento do evento para separar a entrega do custo de decidir.

O primeiro run da rodada, [50197623491](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50197623491), registrou **1.026,80 ms** a frio e **520,03 ms** a quente. Os marcos mostram 0,38 ms para decidir após receber o evento frio e 684,48 ms da retomada da atividade ao quadro. Os artefatos estão em [rodada2-50197623491](../../evidencias/A03/rodada2-50197623491/).

O commit `c9b5a68` passou a preparar a RenderThread com um único quadro fora da tela, em segundo plano, uma vez por processo ao conectar a Acessibilidade. A superfície temporária e o renderizador são liberados após a preparação. O teste continua medindo o quadro visível da atividade real, com o título da sessão e confirmação independente.

O [run 50200233342](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50200233342), commit `c9b5a68`, passou nos dois jobs. O job `unitarios` reportou 326 testes (325 passaram, 0 falharam, 1 ignorado intencionalmente no prod). No job `emulador` (Android 17), 3 de 3 testes instrumentados passaram.

| Caso | De `AlvoActivity.onResume` ao quadro | Confirmação pelo UI Automator | Quadros descartados |
|---|---:|---:|---:|
| Frio | **669,76 ms** | 710,91 ms | 0 |
| Aquecido | **504,50 ms** | 729,61 ms | 0 |

O log registra a preparação do renderizador com resultado `0` antes da abertura fria. Nesse caso, foram 147,44 ms da abertura até a entrega do evento, 0,31 ms da entrega até a decisão e 331,86 ms de `BloqueioActivity.onResume` até o quadro. As capturas mostram o título `Bloqueado até 01:34` e o botão de retorno nos dois casos. A notificação da sessão de VPN mostra `Sessão até 01:35`.

- [Resumo JVM](../../evidencias/A03/rodada2-50200233342/unitarios/unitarios-resumo.txt) e [resumo instrumentado](../../evidencias/A03/rodada2-50200233342/emulador/instrumentados-resumo.txt)
- [Log dos marcos](../../evidencias/A03/rodada2-50200233342/emulador/logcat-app.txt)
- [Captura fria](../../evidencias/A03/rodada2-50200233342/emulador/03-recurso-funcionando-frio.png), [aquecida](../../evidencias/A03/rodada2-50200233342/emulador/03-recurso-funcionando-aquecido.png) e [notificação](../../evidencias/A03/rodada2-50200233342/emulador/03b-notificacao-sessao.png)

## Média — Início da sessão e prova da notificação

O contexto Android e a decisão 26 descrevem o início por `controle.iniciar` na sessão medida. O teste da notificação (P4 da revisão do A02) abre a interface sem extras, concede acesso à VPN por `appops` e chama `FocoVpnService.iniciar` diretamente em outra sessão, que também serve para verificar o DNS. A interface definitiva de início está prevista no A06.

## Baixa — Guarda do script e alcance das provas

`prova-app.sh` exige `GITHUB_ACTIONS=true` antes do primeiro `adb` e verifica a presença dos dois registros de latência e das duas capturas. Em uma checagem isolada com `adb` simulado, a guarda recusou o valor vazio, `false`, `1` e `True` antes de qualquer chamada. A prova do app livre verifica o pacote em primeiro plano com a sessão ativa. Os casos de navegação, troca de launcher ou discador durante a conexão e expiração com a tela de bloqueio em primeiro plano estão registrados em `android/PENDENCIAS-ANDROID.md`.

Build, JVM e instrumentação executados no GitHub Actions. Aguardando revisão independente da rodada 2.
