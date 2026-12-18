# W09 · Revisão independente da rodada 1

**Reprovada por R4.** A revisão estática de `61a8482`, `0c74615` e `26b89bd` registrou três achados críticos, seis altos e quatro médios. O parecer foi emitido antes da conclusão do Actions.

| Achado | Evidência ou condição de correção |
|---|---|
| C01 · Crítico | Interface desconectada era descartada na restauração. A persistência deve manter sua configuração até confirmar o retorno, com identificação por GUID. |
| C02 · Crítico | DNS loopback de terceiros era tratado como resíduo mesmo sem manifesto. Preservar configurações originais, inclusive servidores secundários. |
| C03 · Crítico | Falha de restauração IPv6 ou de servidor secundário podia apagar manifesto e desligar o resolvedor. Reler a configuração e manter recuperação e resolução sem filtro enquanto pendente. |
| A01 · Alto | A origem de arquivo era controlada pelo cliente de pipe no DEV sob SYSTEM. Retirar esse parâmetro e limitar downloads. |
| A02 · Alto | O hash esperado era opcional na atualização normal. Conferir contra referência independente em toda leitura. |
| A03 · Alto | Um download iniciado fora da sessão podia publicar após o início do bloqueio. Revalidar sessão/agenda antes da troca e serializar atualizações. |
| A04 · Alto | Faltava UDP 853. A verificação das regras ignorava parte da configuração efetiva. |
| A05 · Alto | Falha de bind TCP podia deixar o socket UDP aberto e ocultar um filtro incompleto. |
| A06 · Alto | DEV e produção disputavam a porta 53. Validar prioridade de produção e transições nos dois sentidos. |
| M01 · Médio | Configuração IPv4 também alterava o registro dinâmico de DNS. Preservar a configuração da interface durante a troca. |
| M02 · Médio | A atualização de regras limpava cache em todo ciclo. Preservar cache enquanto as regras forem as mesmas. |
| M03 · Médio | Lista e metadados eram publicados em operações independentes. Uma interrupção podia invalidar a lista anterior. |
| M04 · Médio | A remoção por prefixo alcançava regras de terceiros. Limitar limpeza às regras de propriedade do serviço. |

A revisão também pediu controles antes e depois do teste de firewall, conferência independente da restauração, erro explícito na limpeza e evidência de busca segura no Chrome. A reprodução no Drive e o comportamento com DoH de terceiros continuam em aberto.

## Resultado coletado depois do parecer

[Actions 50326076354](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50326076354) em `26b89bd`. Os unitários passaram com 524 testes mais um teste de limites DEV. O sistema terminou com 11 aprovações e 21 falhas.

A primeira falha ocorreu no ensaio que interrompe o serviço durante uma sessão para comprovar o reinício. A consulta de controle ainda apontava ao DNS loopback e encontrou o resolvedor parado, lançando uma exceção antes do comando para reiniciar o serviço. O runner registrou depois tempo esgotado no pipe, serviço residual (`SC 1073`) e acesso negado ao hosts. As quatro provas W09 falharam na criação da fixture, antes de chegar às asserções. O log do serviço registra ainda rejeição repetida na configuração de firewall por valor fora da faixa. [Resumo anonimizado dos logs](../evidencias/W09/rodada1-50326076354.log)
