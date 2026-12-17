# W12 — Resposta da implementação ao parecer da rodada 1

Rodada 2, 17/12/2026. Aguardando revisão independente. O parecer original permanece intacto.

## Reprodução

A base `d63acc0` só acrescenta o parecer a `a9cea84`. O commit `f331868` contém os testes e o par de evidências `rodada2-01-teste-falhando` antes de qualquer correção. Os 16 testes novos falharam (14 no núcleo e 2 no app). O código corrigido é `c15a5a9`.

## Resposta aos três achados confirmados

1. **Crítico.** Os três cenários do parecer foram aceitos na base. O núcleo agora verifica o mapa semanal do destino e, em edição mista, se ainda há algum minuto descoberto simultaneamente na agenda atual e na proposta. A união preserva todos os minutos de ambas até o prazo. Recusar antes de gravar garante que cancelar continue seguro. As recusas pelo pipe conservam o arquivo anterior, explicam que é necessário um intervalo livre e mantêm a sessão manual. Os três casos entram na especificação para A08. A regressão com domingo 23h59 livre inclui janela desligada, virada semanal, recusa na janela, espera exata e cancelamento.
2. **Leve, reconexão.** A leitura bem-sucedida depois da indisponibilidade remove o erro transitório. Atualizar uma agenda já carregada preserva a orientação sobre a edição recusada. A imagem `rodada2-interface/03-intervalo.png` mostra esse caso na árvore visual WPF renderizada em memória com cliente de teste.
3. **Leve, rede.** O primeiro ciclo chamou o atualizador uma vez mesmo com hora disponível. Agora a agenda só pede nova consulta sem hora válida. O teste simula indisponibilidade, primeira tentativa sem resposta e recuperação com relógio local divergente. A sessão provisória mantém sua própria condição de atualização.

## Dados antigos e limites da prova

O repositório rejeita vigência ou pendência integral na leitura e antes de escrever o temporário. O serviço preserva o original como `agenda.json.corrompida`. Se só a pendência for inválida, mantém a agenda vigente válida em disco. Se o estado em vigor já for integral, descarta a programação irrecuperável, sem adiantar o destino futuro. Nesse último caso é preciso recadastrar horários. Os testes usam diretórios temporários e verificam a liberação após o término manual.

## Verificação

- `evidencias/W12/rodada2-02-teste-passando.log` registra os 360 testes locais em Release. O filtro exclui sistema e captura de tela. O log 02e detalha os 64 de agenda. O 02b confirma o limite DEV e o 02d registra os hashes e a presença da referência ao relógio de teste só em DEV. Há avisos CA1416 nos testes antigos de permissões do pipe específicos do Windows.
- [Actions 50161866942](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50161866942) passou em `c15a5a9` com 361 unitários, 1 teste DEV adicional e 13 de sistema. A captura de tela só roda no runner. O par 02c mostra a consulta ao GitHub pela CLI. Os artefatos estão em `rodada2-unitarios` e `rodada2-runner`. O log 03b registrou instagram.com em 0.0.0.0 às 22h simuladas. O 03c registrou 157.240.254.174 às 06h e SHA-256 do hosts `488077DA6E45649A3295A17DA0120285747B046C921D5C3B05753598405D7C71`, igual ao original em `hosts-5-hash-igual-ao-original.log`.
- O notebook não recebeu serviço nem passou por captura de tela. Reinicialização real do Windows permanece para W11. Sem tag ou avanço de etapa.
