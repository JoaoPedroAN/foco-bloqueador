# W09 · Recuperação após a rodada 2

Antes da alteração, os casos abaixo partem de uma rede simulada com DNS estático salvo. Cada teste usa uma pasta temporária. Nenhum requer privilégios.

* Ao iniciar com falha de redirecionamento, registrar erro e evitar bloqueio externo. Se já havia regra, tentar removê-la. Repetir no ciclo seguinte.
* Ao terminar com firewall residual, manter o caminho local sem filtro e os dados de recuperação. Após a remoção confirmada, devolver os endereços originais e limpar os arquivos. A simulação de regras não prova conectividade externa.
* Com duas placas e uma ausente, restaurar a disponível uma vez. Alterar manualmente seu DNS e reconectar a outra. Uma nova instância deve restaurar só a pendente e respeitar a escolha manual.
* Se a leitura dos arquivos lançar exceção após queda do resolvedor, iniciar encaminhamento sem filtro, registrar falha e tentar novamente no ciclo seguinte. Com arquivos acessíveis, confirmar restauração e desligar o resolvedor temporário.

## Vermelho sobre 35a4189

Em FiltroDnsTestes, filtro FullyQualifiedName~W09_R3|FullyQualifiedName~W09_R2_Motor, 4 falhas e 1 controle aprovado. Linhas 525, 533, 547 e 594. O firewall ficou ativo sem redirecionamento, o loopback saiu com regra residual, 192.0.2.99 voltou indevidamente a 192.0.2.53 e o encaminhador permaneceu desligado com manifesto inacessível.

## Casos de sistema e contenção da W08

Na execução 50330665218, SHA 35a4189, artefato evidencias, passaram 27 de 32. Vermelhos reaproveitados de sistema.log e servico-dev.log.

* Com sessão ativa, remover o marcador no runner com serviço parado e reiniciar. Dentro de 15 s exigir marcador restaurado e resposta não vazia de bloqueio. Host desconhecido é transição, nunca sucesso. A linha 258 abortou na primeira exceção.
* No Chrome em inglês, exigir domínio do Google, filtro ligado e impossibilidade explícita de mudança. Se faltar a prova, falhar e encerrar a sessão. 03b-chrome-busca-segura.png mostra cadeado gráfico, Filtering on e aviso de configuração controlada. A busca literal por lock falhou.
* Após controle externo positivo, exigir regras ativas, falha da consulta externa, consulta local funcional e recuperação após fim. 03-recurso-funcionando.png mostra Instagram zerado e aliases Google e Bing, mas nenhum grupo de firewall. Windows recusou 127.0.0.1,::1 em Allow-Loopback-UDP53. O intervalo externo já exclui loopback. Retirar permissões redundantes, mantendo limpeza de regras legadas.
* Com configuração de produção, iniciar pelo caminho do serviço com adaptador simulado. Nenhuma nova proteção W08 deve ser aplicada enquanto R4 estiver pendente. Manter reversão de instalações antigas e testes de simulação da implementação isolada.
Vermelho local W08_MotorServico_ProducaoNaoAplicaW08Pendente, linha 228. O descritor de serviço simulado passou de D: para D:P durante a sessão.
Verde local após f355915 e 2aa93c0. Compilação da solução sem erros. Passaram 503 testes do núcleo, 24 do app e 8 unidades da suíte de sistema. Excluídos cenários reais, experimentais, Ferramentas, Captura e NavegadorReal. O teste de sobreposição H4 continua exercitando as proteções no ambiente DEV simulado. A produção só conserva a reversão.

## Encaminhamento de consultas

Com portas efêmeras em loopback e sem internet, enviar uma pergunta IN. A cópia encaminhada deve ter identificador aleatório distinto. Ignorar datagramas de outra porta ou com ID divergente até receber o correto dentro do prazo original. Exigir pergunta única, nome, tipo e classe IN. Ao cliente devolver seu ID sem modificar sua consulta. Em truncamento repetir por TCP, em expiração seguir o tratamento de falha existente. Respostas rejeitadas não podem alimentar o cache.
Vermelho sobre ce8ec94. Cinco falhas W09_Encaminhamento. Porta errada retornou código 3, ID divergente retornou nulo, no controle o ID externo continuou 123 e as duas perguntas inválidas foram aceitas.
Verde depois de 7d0d70f. Regressão local isolada 513 Núcleo, 24 App e 8 unidades de Sistema. Inclui UDP truncado com nova consulta TCP.

## Saúde observada do encaminhamento

Com servidor em porta efêmera e interfaces simuladas, iniciar sessão e fazer consulta liberada sem resposta externa. Esperar SERVFAIL, listeners ativos e proteção incompleta no status. Consulta local bloqueada não deve apagar o aviso. Resposta externa NXDOMAIN prova disponibilidade do encaminhamento, assim como sucesso. Em nova falha, terminar a sessão, devolver DHCP, desligar servidor e retirar o aviso após limpeza. Sem sondagem externa no notebook.
Vermelho sobre 5b4c364. W09_SaudeDoEncaminhamento recebeu SERVFAIL nos dois caminhos com servidor ativo, mas DnsIncompleto permaneceu falso.
Verde após ac926ea. Passaram 515 Núcleo, 24 App e 8 unidades de Sistema. O status representa a última resposta externa das regras atuais, sem garantia de conectividade antes da primeira consulta.
## Categoria da lista no runner

Com a versão fixada pelo hash, usar um domínio adulto constante que pertença à fonte, ausente no hosts e fora da lista padrão. Exigir que sem a fonte a regra local encaminhe e com a fonte bloqueie. Consultar somente DNS no runner e conferir subdomínio, essenciais e restauração. Falhar se a amostra deixar de pertencer à fonte. Nunca abrir o domínio.
Checagem estática da amostra com o conteúdo fixado e SHA-256 confirmado. Falhou para ad.doubleclick.net e passou para pornhub.com. A solução compilou e a regressão isolada manteve 547 testes passando. O teste de sistema depende do Actions.

## Propriedade e escopo de firewall

Com inventário sintético, confrontar regras de mesmo nome e grupo com e sem o identificador registrado pelo Foco. Sem identidade persistida ou com descrição divergente, preservar a regra e recusar substituição. Se os nomes forem ambíguos, nunca remover pelo nome. Para uma regra própria, confirmar todas as interfaces e tipos de interface, rejeitar escopo parcial e reler após criação. A marca identifica propriedade operacional, sem pretensão de resistir a falsificação por administrador. Regras legadas sem marca exigem conferência manual.
Vermelho sobre 0902d56 após extrair a seleção de nomes do adaptador. As cinco regressões W09_Propriedade falharam. Seleção indevida com identificação ausente ou divergente, colisão não recusada e dois escopos restritos aceitos.
Verde após 02b7e66. Passaram 520 Núcleo, 24 App e 8 unidades de Sistema. O arquivo firewall-id.txt deve acompanhar os dados da instalação. Em caso de perda, preservar regras sem identidade verificável e encaminhar para conferência manual. Esta política substitui a seleção de nomes legados descrita anteriormente.

## Disponibilidade do status

Com sessão simulada e adaptador de DNS em espera controlada, consultar status durante o início e durante a restauração. A consulta precisa responder em até um segundo, mesmo sem liberar o adaptador. Uma nova escrita deve aguardar o ciclo anterior e nunca reaplicar a sessão vencida. Liberar a espera em finally, verificar fim, DHCP e ausência de pendência. Manter a publicação da lista serializada com as transições de sessão e agenda.
Vermelho sobre 1bdd112. W09_StatusDuranteRedeLenta expirou em 1 segundo tanto no início como na restauração.
Com sessão expirada e gravação do estado temporariamente indisponível, confirmar que a restauração do DNS simulado ocorre mesmo com erro de E/S. Liberar o arquivo e repetir o ciclo para gravar o fim.
Verde após 4591863 nos dois cenários de espera. O teste adicional de falha na gravação identificou DHCP ainda desligado no primeiro protótipo. A persistência voltou ao fim do ciclo, depois da tentativa de limpeza. Regressão final isolada 522 Núcleo, 24 App e 8 unidades de Sistema.

## Provas complementares

1. Com encaminhador simulado e servidor UDP em porta efêmera, expirar a sessão enquanto uma regra persiste. Confirmar por consulta que o mesmo nome antes bloqueado recebe a resposta normal, e após remoção confirmar DHCP e desligamento. O vermelho de f355915 documenta a perda do caminho local anterior.
2. Durante download simulado, iniciar uma janela por agenda e liberar a resposta. O arquivo não pode ser publicado. O teste amplia a prova da sessão manual para o caminho agendado. Não há mudança de produção prevista para este caso.
Os três casos complementares passaram na primeira execução, sem novas mudanças de produção. Consulta UDP local com encaminhador simulado respondeu 192.0.2.80 após fim. Agenda e sessão impediram publicação. Compilação e regressão isolada 524 Núcleo, 24 App e 8 unidades de Sistema.

## Runner 50365588863 · 406d03b

Artefato evidencias, sistema.log e servico-dev.log. Passaram 28/32, incluindo SafeSearch. A captura do terminal lista quatro regras de bloqueio e uma permissão. A conferência do firewall não reconheceu a configuração. O teste de reinício também não confirmou resolução com GetHostAddresses. Após restaurar o marcador, exigir endereço A explícito 0.0.0.0 pela ferramenta DNS do Windows, sem converter erro em sucesso. Registrar componentes divergentes das regras sem expor caminhos ou rede. Comparar também máscara IPv4 de host em notação decimal, sem aceitar prefixo mais amplo.

O serviço foi parado às 19h15min52 e voltou às 19h16min54 com nove segundos provisórios, embora a sessão de um minuto tivesse começado às 19h14min57. Simular relógio de rede indisponível enquanto a placa aponta ao resolvedor parado. Antes de consultar a hora, restaurar a configuração original pendente caso o serviço esteja parado. Com hora confiável depois da restauração, exigir fim e serviço ainda parado. Se a hora não voltar, conservar o tratamento provisório. Não tocar na rede de serviço em execução.

A janela agendada excedeu três segundos (3,04 s). A separação de travas em 83ca397 ainda não estava nesse runner.
Vermelho após 76f4490. O cenário com hora dependente do DNS retornou bloqueio ativo, o controle passou e a comparação com /255.255.255.255 falhou nos dois testes de escopo. A representação real no COM ainda exige confirmação.
Verde após 5f6ea31. 525 Núcleo, 24 App e 8 unidades de Sistema passaram. A recuperação antecipada consulta o estado parado pelo ServiceController e não supõe parada a partir de erro de leitura. Em reinício o runner exige marcador e resposta A 0.0.0.0 do Resolve-DnsName.

## Provas visuais das execuções intermediárias

No [runner de 406d03b](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50365588863), a [captura do Chrome](50365588863/03b-chrome-busca-segura.png) mostra Filtering on, o cadeado e a impossibilidade de alterar a configuração. O [terminal](50365588863/03-recurso-funcionando.png) mostra a resposta zerada para Instagram, o alias seguro do Google, strict.bing.com e quatro regras de saída de bloqueio. A presença das regras não demonstra a recusa da consulta externa. As duas imagens vieram do artefato evidencias e foram conferidas visualmente.

O [runner de 0902d56](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50367845245) passou nos unitários e em 28 de 32 testes de sistema. A captura do Chrome é idêntica por SHA-256 à anterior. O teste da categoria com amostra adulta, os de busca segura e de restauração das interfaces passaram. Falharam os mesmos quatro cenários de 406d03b. A asserção de firewall interrompeu o cenário antes da tentativa externa durante a sessão.

## Runner de afe8f13

No [Actions 50371772378](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50371772378), os 32 testes passaram. O job falhou na [conferência de permissões](50371772378/w10-conferencia.log) antes da limpeza de emergência. O diagnóstico, detalhado em [RECUPERACAO.md](../../RECUPERACAO.md), motivou a correção de identidade do arquivo.

- [Reinício](50371772378/servico-5-reiniciado-reaplicou.png) mostra serviço em execução e Instagram com endereço A zerado. O log sistema.log confirma o teste em seis segundos.
- [Expiração](50371772378/w08-vigia-limpou-expirado.png) mostra o serviço parado, SafeBoot ausente e resolução normal de example.com. A mensagem do agendador é a consulta de uma tarefa que já não existe.
- O teste Dns_ServidorExternoBloqueadoPeloFirewall passou nos controles de consulta antes e depois, na recusa durante a sessão e na resolução local. Também passaram janela agendada, categoria externa, SafeSearch e restauração das interfaces. A comparação global de permissões mede algo adicional ao teste do descritor da sessão.

## Primeira execução sem resíduos medidos

O [Actions 50377470929](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50377470929) em 83a090a passou em 562 unitários do runner (530 Núcleo, 24 App, 8 unidades de Sistema), no limite DEV, nos 13 casos do comparador e em 32 testes de sistema. O log w10-conferencia.log registra “Nenhum resíduo nos itens medidos.” antes da limpeza de emergência. A conferência completa de permissões voltou a passar depois da mudança na identidade do hosts. A divergência da versão anterior não foi isolada por campo.

O log de serviço mostrou tentativas concorrentes de escrita antes da recuperação final. A [regressão de concorrência](../W08/recuperacao.md) reproduziu o problema em memória. Não confundir sucesso no DEV com autorização de entrega.

## Resultado final no DEV

[Actions 50383003960](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50383003960) · SHA 782b80881a784455b1892257cc57aabc475c3950 · 18/12/2026.

O artefato evidencias-unitarios registra 531 Núcleo, 24 App e 8 unidades de Sistema, total 563, além do teste de limites DEV. O comparador PowerShell passou em 13 casos. Na última regressão local isolada passaram 560 testes .NET. A execução local excluiu a classe Ferramentas e as categorias de sistema e experimentais.

| Cenário | Prova do artefato evidencias |
|---|---|
| 32 de 32 testes de sistema | [Extrato de sistema.log](50383003960/sistema-extrato.log). Os quatro testes DNS passaram. A prova de firewall exige resolução externa antes e depois, recusa durante a sessão e consulta local bem-sucedida. |
| Bloqueio, aliases e regras | [Terminal](50383003960/03-recurso-funcionando.png) com Instagram zerado, Google e Bing redirecionados e cinco regras presentes. |
| SafeSearch | [Chrome](50383003960/03b-chrome-busca-segura.png) com filtro ligado e controle externo. Mesmo SHA-256 da captura conferida em 406d03b. |
| Reinício do serviço | [Serviço em execução e resposta A zerada](50383003960/servico-5-reiniciado-reaplicou.png). O teste levou cinco segundos. |
| Expiração com serviço parado | [Serviço parado, tarefa ausente e resolução normal](50383003960/w08-vigia-limpou-expirado.png). A consulta da tarefa ausente explica a mensagem em vermelho. |
| Comparação anterior à limpeza de emergência | [Resultado](50383003960/w10-conferencia.log) sem resíduos nos itens medidos, incluindo permissões completas do hosts. |

Não reapareceram as falhas de escrita concorrente do manifesto de permissões. Às 20h48min01 UTC, servico-dev.log registrou um timeout aguardando a trava de coordenação DNS. O vigia relatou limpeza pendente. A suíte concluiu com restauração e comparação limpas. Isso prova o resultado final medido, sem garantia de continuidade de resolução a cada instante.

Os dois jobs experimentais da W04 não rodaram. O parecer independente continua adiado. Consulte a [resposta técnica](../../revisoes/W09-resposta-rodada2.md) e as [pendências](../../PENDENCIAS.md).
