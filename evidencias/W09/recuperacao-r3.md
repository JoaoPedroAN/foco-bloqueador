# W09 · Recuperação após a rodada 2

Antes da alteração, os casos abaixo partem de uma rede simulada com DNS estático salvo. Cada teste usa uma pasta temporária. Nenhum requer privilégios.

* Ao iniciar com falha de redirecionamento, registrar erro e evitar bloqueio externo. Se já havia regra, tentar removê-la. Repetir no ciclo seguinte.
* Ao terminar com firewall residual, manter o caminho local sem filtro e os dados de recuperação. Após a remoção confirmada, devolver os endereços originais e limpar os arquivos. A simulação de regras não prova conectividade externa.
* Com duas placas e uma ausente, restaurar a disponível uma vez. Alterar manualmente seu DNS e reconectar a outra. Uma nova instância deve restaurar só a pendente e respeitar a escolha manual.
* Se a leitura dos arquivos lançar exceção após queda do resolvedor, iniciar encaminhamento sem filtro, registrar falha e tentar novamente no ciclo seguinte. Com arquivos acessíveis, confirmar restauração e desligar o resolvedor temporário.

## Vermelho sobre 35a4189

Em FiltroDnsTestes, filtro FullyQualifiedName~W09_R3|FullyQualifiedName~W09_R2_Motor, 4 falhas e 1 controle aprovado. Linhas 525, 533, 547 e 594. O firewall ficou ativo sem redirecionamento, o loopback saiu com regra residual, 192.0.2.99 voltou indevidamente a 192.0.2.53 e o encaminhador permaneceu desligado com manifesto inacessível.
