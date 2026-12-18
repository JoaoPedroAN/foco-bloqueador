# A03 — Revisão independente da rodada 2

**APROVADO** para o código `c9b5a682792a8c0ac9681cb046733d2c6ff929aa`. Revisei `9bb21a2..e2d51f1`, o parecer anterior, a resposta e os registros Android. Os dois achados impeditivos foram resolvidos. O alvo abriu antes e depois da sessão e as duas medições com sessão ativa ficaram abaixo de 1.000 ms.

## Regressão e ordem das mudanças

- `85441c8` alterou apenas `AcessibilidadeBloqueiaAppTeste.kt`. Restaurou primeiro a abertura fria, manteve uma segunda abertura aquecida e exigiu o limite individual para ambas. A falha de 1.004,84 ms é histórica (`50181491183`), não uma execução isolada desse commit.
- `16171b4` simplificou a tela, antecipou recursos e reforçou a guarda da prova. O registro intermediário `50197623491` ainda mostra 1.026,80 ms a frio.
- `c9b5a68` alterou apenas `BloqueioActivity.kt` para preparar o renderizador. `e2d51f1` acrescentou documentação e evidências sem mudar a implementação ou a prova.

## Conferência independente do Actions

Consultei [50200233342](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50200233342) com `gh run view`. O SHA é o aprovado. Ambos os jobs terminaram com sucesso. Comparei em memória os ZIPs de emulador (17185201451) e unitários (17183393176) com [os arquivos versionados](../../evidencias/A03/rodada2-50200233342/). Os 13 arquivos conferem byte a byte. O GitHub informa visibilidade **PRIVATE** para `JoaoPedroAN/foco-bloqueador`.

- JVM dev/prod com 326 testes, **325 aprovados**, zero falhas e um ignorado. O único `Assume` em `PersistenciaTeste.listaDevUsaDominiosDeTesteFocoLocal` exige `EH_DEV`, excluindo intencionalmente prod.
- Emulador Android 17 com **3/3 instrumentados aprovados**. A exceção anterior no log é de `com.google.android.gms`, PID 1550. As duas medições do Foco ocorreram no PID 5361.

Recalculei cada intervalo subtraindo a abertura dos marcos do [logcat](../../evidencias/A03/rodada2-50200233342/emulador/logcat-app.txt) e dividindo por 1.000.000.

| Caso | Abertura (ns) | Quadro (ns) | UI (ns) | Até o quadro | Até a confirmação |
|---|---:|---:|---:|---:|---:|
| Frio | 391024970069 | 391694732993 | 391735876977 | 669,76 ms | 710,91 ms |
| Aquecido | 397145533427 | 397650036789 | 397875142962 | 504,50 ms | 729,61 ms |

`AlvoActivity.onResume` lê `elapsedRealtimeNanos` antes de chamar a superclasse. A prova usa a primeira abertura após cada pedido. O callback da janela de `BloqueioActivity` verifica visibilidade e título, com zero descartes nos dois casos. O teto vale até a submissão do quadro. A consulta posterior do UI Automator confirma pacote e texto separadamente. Ambas as capturas mostram “Bloqueado até 01:34” e “Voltar ao início”. O quadro de preparação terminou antes, em 388148995730 ns, resultado 0, fora da janela observada.

## Início da sessão e alcance da prova

O contexto e a decisão 26 agora correspondem ao teste. A chamada direta a `controle.iniciar` inicia um minuto. A primeira abertura precede a abertura explícita de `MainActivity`. O teste usa o botão de retorno, abre `MainActivity` sem extras e mede novamente na mesma sessão. A captura 03d mostra o alvo livre após expirar. Só depois, às 01:34:12, a VPN aceita outra sessão. Em P4, `VpnBloqueiaInstagramTeste` libera a VPN por `appops` e chama `FocoVpnService.iniciar`. A notificação 03b mostra “Sessão até 01:35”.

## Produção e ciclo de vida

A preparação é chamada na conexão do serviço pela thread principal, uma vez por processo, inclusive se não houver sessão. A lista é antecipada somente com bloqueio ativo. O trabalho gráfico usa uma cópia de Paint e um quadro de 384 × 80 em thread própria. Não encontrei referência persistente ao serviço ou às Views temporárias. A gravação termina em `finally`, a imagem adquirida é fechada, o renderizador é destruído em `finally` e `use` fecha o ImageReader dono da superfície. As APIs são compatíveis com minSdk 29. Uma RuntimeException na thread é registrada e a janela pode inicializar o renderizador pelo caminho normal. A preparação síncrona das Views fica fora desse tratamento.

A tarefa separada conserva `singleTask` no manifesto. A atividade atualiza o título na retomada, remove a verificação periódica na pausa e finaliza ao voltar ao início. O log mostra uma decisão, criação e retomada por abertura. Não identifiquei vazamento ou regressão impeditiva na inspeção. Não houve perfilamento de memória.

`prova-app.sh` sai com código 1 quando `GITHUB_ACTIONS` difere de `true`, inclusive se ausente, antes do primeiro adb. Exige os dois registros de tempo e as duas capturas.

## Observações sem impedimento

- Frio significa primeira janela de bloqueio com serviço conectado. A preparação já havia terminado. O teste não força processo novo nem fixa a ordem da suíte, que também contém `AppAbreTeste` com MainActivity. Para reforçar a reprodução futura, registrar a primeira criação de MainActivity ou isolar esse teste. Uma amostra por cenário não estabelece o pior tempo após reinício ou em hardware real (A05/A07).
- A captura 03c comprova Chrome em primeiro plano. Navegação, troca de launcher/discador durante a conexão e expiração com a tela de bloqueio visível continuam registradas em pendências. A interface definitiva de início fica no A06.
- Revisão por leitura e artefatos existentes, sem instalação, bloqueio local ou nova execução de CI.
