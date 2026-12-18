# A04 — Resposta à revisão da rodada 1

## Alta — Retorno rápido ao navegador

Os 750 ms de supressão valem para eventos do mesmo domínio durante a mesma visita. O serviço confirma a mudança de pacote pelos metadados da janela ativa. Ao sair do navegador, descarta a leitura pendente e encerra a visita. Na volta, o evento do navegador entra no agrupamento de 150 ms. A leitura confirma a sessão ativa, o ID da janela e o pacote da raiz e só então consulta a barra visível e fora de edição. A primeira decisão nessa visita pode bloquear imediatamente.

Os testes JVM simulam o bloqueio em t=0, a saída para o Foco ou outro app, a volta em t=400 ms e a leitura em t=550 ms. A mesma suíte confirma a supressão de eventos repetidos até t=749 ms na mesma visita, o descarte de uma leitura antiga após nova saída e a liberação quando a sessão expira antes da leitura (R4). A estratégia de nova visita dispensa uma tarefa no fim dos 750 ms.

## Média — Barra invertida na consulta ou no fragmento

O extrator procura o primeiro delimitador `/`, `?` ou `#` após o esquema opcional e rejeita a barra invertida na autoridade. Os testes com e sem HTTPS confirmam a extração do domínio e o bloqueio de `instagram.com` com barra invertida na consulta e no fragmento. As mesmas variantes de `example.com` permanecem livres. A suíte também cobre a rejeição de `instagram.com\@example.com`, com e sem esquema, e de buscas textuais.

## Prova vermelha

O commit `2af8c76` adicionou os testes. O [run 50210923009](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50210923009) registrou 174 testes JVM dev, com 170 aprovados e quatro falhas esperadas: reentrada em 550 ms, leitura antiga em 750 ms e rejeição de consulta e fragmento. O emulador foi ignorado pela dependência do job de JVM. A evidência está em [log](../../evidencias/A04/rodada2-01-teste-falhando.log) e [PNG](../../evidencias/A04/rodada2-01-teste-falhando.png).

## Validação da rodada 2 e acompanhamento do A03

O [run 50211463752](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50211463752), commit `e030cb5`, concluiu `unitarios` e `emulador` com sucesso no perfil de quatro núcleos. A JVM reportou 348 testes dev/prod, com 347 aprovados, um ignorado intencionalmente no prod e zero falhas. No Android 17, passaram os quatro testes instrumentados.

| Medição do A03 | Frio | Aquecido |
|---|---:|---:|
| Da retomada do app-alvo ao primeiro quadro submetido (teto de 1.000 ms) | 847,38 ms | 522,25 ms |
| Da retomada do app-alvo à confirmação do título pelo UI Automator | 1.068,85 ms | 635,65 ms |

A medição cobre uma abertura fria e uma aquecida. O cenário instrumentado confirma a navegação no Chrome estável sem VPN, cobrindo site livre, tela de bloqueio e liberação após expirar. O log registra duas decisões de URL a aproximadamente 913 ms de distância, sem repetição adicional até confirmar a tela. A supressão da rajada e a volta cronometrada são verificadas em JVM. A validação dos demais navegadores e a repetição da medição no aparelho ficam registradas para A07.

Os dois artefatos de evidência foram arquivados em [rodada2-50211463752](../../evidencias/A04/rodada2-50211463752/), com os [resultados JVM](../../evidencias/A04/rodada2-50211463752/unitarios/unitarios-resumo.txt), os [resultados instrumentados](../../evidencias/A04/rodada2-50211463752/emulador/instrumentados-resumo.txt), o [logcat](../../evidencias/A04/rodada2-50211463752/emulador/logcat-app.txt) e as capturas do emulador.
