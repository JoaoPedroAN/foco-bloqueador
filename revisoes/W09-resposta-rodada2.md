# W09 · Resposta técnica à rodada 2

Referência inicial 35a4189. Os resultados intermediários e casos de prova estão em [recuperação da W09](../evidencias/W09/recuperacao-r3.md). As revisões posteriores estão adiadas. Não há autorização de entrega.

| Item | Resposta e limite |
|---|---|
| C01 | A remoção do firewall precisa ser confirmada antes de devolver as placas ao DNS externo. Consulta em loopback comprovou encaminhamento sem filtro com regra residual simulada. Acesso externo indisponível ainda pode impedir resolução. |
| C02 | Após recuperação parcial restam apenas as placas pendentes no manifesto, backup e coordenação. O teste recria o aplicador e preserva a escolha posterior do usuário. Os três arquivos são gravados separadamente, sem transação conjunta contra queda abrupta. |
| C03 | Uma exceção na leitura não pula a tentativa de religar o encaminhador sem filtro. Com serviço confirmado parado, a recuperação tenta devolver a rede antes de consultar a hora. |
| C04 | A composição do motor em produção não aplica novas proteções W08. Conserva a reversão. Ver [permissões](../evidencias/W08/recuperacao.md). |
| A01 | Falha no redirecionamento tenta reverter a rede e impede prosseguir para novas regras de bloqueio. |
| A02 | O status acompanha o último encaminhamento das regras atuais, incluindo SafeSearch. NXDOMAIN distingue resposta negativa de falha. Antes da primeira consulta não há medida externa. |
| A03 | Aberto. DoH de terceiros na porta 443 permanece fora da cobertura demonstrada. A quarentena W04 não foi retirada. |
| A04 | Confere origem e porta, identificador aleatório e pergunta única IN. Ignora respostas divergentes dentro do prazo e restitui o ID do cliente. |
| A05 | A marca persistida por instalação distingue as regras próprias. Colisão ou perda de identidade exige intervenção. O procedimento não é prova contra falsificação administrativa da marca. |
| A06 | Leituras do motor não esperam a operação de rede. As escritas continuam serializadas. Os testes de espera medem o motor, sem garantia de latência de todos os clientes do pipe. |
| M01 | A verificação inclui escopo de interfaces e releitura do Windows. Os controles da consulta externa usam porta 53. Falta controle funcional isolado para cada transporte em 853. |
| M02 | A nova amostra pertence à categoria adulta e à revisão com hash fixado. O teste distingue a decisão com e sem a fonte externa. |
| M03 | Chrome exige o domínio do Google, filtro ativo e texto de controle externo. Bing tem prova DNS. Não foi validada a interface do Bing. |
