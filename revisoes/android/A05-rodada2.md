# REPROVADO — A05, rodada 2

**Revisão estática independente, exclusivamente sobre o material fornecido.** Não executei comandos nem consultei ferramentas. A conferência das evidências de CI fica separada, conforme solicitado.

A rodada 2 melhora significativamente a cobertura de Configurações, a reconexão da VPN e a orientação sobre conectividade. Entretanto, permanecem problemas que impedem a aprovação.

## Achados

### 1. ALTA — DNS particular estrito pode inutilizar a internet durante a sessão

**Arquivos:** `DnsParticular.kt`, `OrientacaoVpnActivity.kt`, `FocoVpnService.kt`, `prova-a05.sh`

**Funções:** `avisoEstrito`, `onResume`, `executar` e bloco de validação P2.

**Cenário:** o usuário mantém `dns.google` como DNS particular estrito e inicia uma sessão. A implementação permite estabelecer o túnel mesmo conhecendo a incompatibilidade descrita pelo próprio projeto. Se ocorrer `PrivateDnsBroken`, inclusive domínios permitidos podem deixar de resolver. A tela necessária para corrigir a configuração estará bloqueada pela própria A05.

O script altera o DNS para `opportunistic` via ADB durante a sessão e somente então exige que `example.com` resolva. Isso demonstra o funcionamento da configuração alternativa, mas deixa sem solução o cenário original.

**Correção:** validar a incompatibilidade antes de efetivar uma nova sessão, oferecendo orientação e revalidação. Definir também tratamento seguro para incompatibilidade surgida durante uma sessão ou após reinício, preservando a sessão e a conectividade permitida.

**Teste:** iniciar com DNS estrito validado e comprovar que a sessão não entra em um estado irreversível de perda geral de DNS. Verificar também mudança de rede e reinício. A intervenção por ADB não pode constituir a solução do fluxo de produção.

**Critérios afetados:** A02, A05 e disponibilidade da rede.

### 2. ALTA — O teste de DNS estrito pode emitir aprovação enganosa

**Arquivo:** `android/ferramentas/prova-a05.sh`

**Trecho:** `P2_DnsParticularEstrito PASSOU`.

**Cenário:** `estrito_controle` e `estrito_alvo` são registrados, mas seus resultados não são validados. A única exigência durante o modo estrito é encontrar `PrivateDnsBroken` no relatório geral de conectividade.

O teste pode imprimir `PASSOU` mesmo que o Instagram resolva no modo estrito ou que toda a resolução esteja indisponível.

**Correção:** separar os resultados de diagnóstico da incompatibilidade e os de bloqueio seletivo. Vincular a verificação de `PrivateDnsBroken` à rede relevante e validar explicitamente os resultados de resolução esperados em cada configuração.

**Teste:** fornecer saídas simuladas em que ambos os domínios resolvem, nenhum resolve e somente o domínio permitido resolve. Cada cenário deve produzir o resultado correspondente, incluindo falha ou incompatibilidade identificada.

### 3. ALTA — Contexto residual pode bloquear a parada de outro aplicativo

**Arquivos:** `ExtratorConfiguracoes.kt`, `DecisorDeConfiguracoes.kt`, `LeitorConfiguracoes.kt`

**Funções:** `atualizarContextoAppInfo`, `telaSensivel`, `bloquear`.

**Cenário:** após reconhecer informações do Foco, `ultimoAppInfoFoco` permanece verdadeiro. Se a próxima tela relevante for um diálogo `Force stop?` de outro aplicativo, sem reconhecimento intermediário da identidade desse aplicativo, o decisor aceita o contexto anterior.

A variável não registra janela, momento da decisão, identidade do proprietário do diálogo ou transição de navegação. A ausência de raiz também retorna antecipadamente sem limpar o contexto.

O teste existente cobre a sequência em que o Chrome é identificado corretamente entre as duas telas. Não cobre a perda dessa identificação.

**Correção:** restringir o contexto à transição correspondente, invalidando-o diante de navegação incompatível, perda de janela, identidade desconhecida ou expiração. Uma identidade explícita de outro aplicativo deve prevalecer sobre o contexto anterior.

**Teste:** acrescentar sequências com informações do Foco seguidas de troca de janela, raiz indisponível ou diálogo de outro aplicativo. Confirmar que somente o diálogo pertencente ao Foco é bloqueado.

**Critério afetado:** A05, precisão do bloqueio de Configurações.

### 4. MÉDIA — Identidade secundária ainda pode causar falso positivo

**Arquivo:** `ExtratorConfiguracoes.kt`

**Função:** `telaSensivel`.

**Cenário:** uma árvore Compose contém, nesta ordem, `App info`, `Chrome`, `Foco (dev)` como texto secundário e um botão interativo. O extrator aceita os dois primeiros textos posteriores ao título como possíveis identidades. Assim, pode classificar as informações do Chrome como pertencentes ao Foco.

A coleta de `identidadesCompose` também não exclui genericamente elementos de coleções. O teste atual protege apenas determinadas disposições dos controles.

**Correção:** delimitar estruturalmente a identidade principal e impedir que texto secundário substitua uma identidade já determinada. Preservar o caso legítimo de cabeçalho dentro de `LazyColumn`.

**Teste:** reproduzir a árvore descrita, com e sem coleção, incluindo o nome e o pacote do Foco em textos secundários. Esperado `false`. Manter os testes positivos das árvores híbridas e Compose.

### 5. MÉDIA — Pedido de nova sessão pode ficar indefinidamente na fila

**Arquivo:** `FocoVpnService.kt`

**Funções:** `onStartCommand`, `executar`.

**Cenário:** com `rodando == true`, um pedido com duração positiva é enviado ao mesmo executor de thread única ocupado pelo laço completo da sessão. A chamada `controle?.iniciar(...)` não será processada enquanto esse laço estiver executando.

Dependendo do encerramento do executor, o pedido poderá ser descartado ou processado tardiamente. O comentário de que a regra de sessão ativa decidirá imediatamente não corresponde ao comportamento da fila.

O problema já aparece no código anterior mostrado no diff.

**Correção:** processar pedidos de início de forma serializada dentro do próprio ciclo de controle, com resposta imediata para duplicidades e descarte de solicitações vencidas.

**Teste:** iniciar uma sessão, solicitar outra durante sua vigência e verificar recusa imediata, preservação do horário original e ausência de nova sessão após o término.

**Critérios afetados:** R1, P2 e risco de regressão em R4.

### 6. MÉDIA — Configuração e isolamento dos testes de reconexão são insuficientes

**Arquivo:** `VpnReconexaoEBateriaTeste.kt`

**Funções:** `vpn_RevogacaoEReconexaoPreservamSessao`, `bateria_PedidoOficialConcedeIsencao`.

**Cenário:** o teste de reconexão precisa abrir Configurações de VPN durante a sessão, justamente uma página que A05 deve impedir. O teste não estabelece explicitamente o estado da Acessibilidade. Seu resultado pode depender da ordem de execução e do estado deixado pelos demais testes.

Também são alterados arquivos privados, autorização da VPN e isenção de bateria sem restauração integral em caso de falha.

**Correção:** estabelecer explicitamente as pré-condições de cada teste, separar a simulação de revogação da prova integrada da trava e garantir limpeza determinística no `finally`.

**Teste:** executar os instrumentados isoladamente, em ordem invertida e após uma falha simulada. Confirmar que os resultados permanecem iguais e que nenhuma sessão anterior contamina o caso seguinte.

## Aderência ao plano

| Critério | Parecer estático |
|---|---|
| Device Admin e recusa de desinstalação | Teste coerente com o objetivo. |
| Informações do Foco e Acessibilidade | Cobertura ampliada, com ressalvas no extrator. |
| Demais telas da seção 3.2 | Boa ampliação da cobertura no emulador. |
| Forçar parada | Parcial. Há testes de decisão, mas falta prova integrada específica do diálogo. |
| Samsung One UI 9 | Previsão de componentes presente. Validação real permanece para A07. |
| Reinício e reaplicação | Estratégia de teste coerente. |
| Isenção de bateria | Fluxo oficial coberto, com ressalva de isolamento. |
| Reconexão da VPN | Evolução positiva, ainda dependente de validação integrada. |
| DNS particular estrito | **Reprovado.** |
| R4 | Parcialmente atendida. |
| Segurança e privacidade | Melhorias presentes, com ressalvas sobre contexto e abrangência da leitura. |

## Avaliação específica de R4

A orientação para manter **“Bloquear conexões sem VPN” desligado** é tecnicamente coerente com a arquitetura apresentada e com a prioridade de preservar a conectividade fora da sessão. A divergência em relação à recomendação original da seção 3.2 deve ser registrada como decisão autônoma.

Também considero positivas as seguintes alterações:

- Encerramento do serviço iniciado automaticamente sem sessão ativa.
- Cancelamento da leitura de Configurações fora da sessão.
- Verificação de conectividade após o término.
- Abertura das telas anteriormente protegidas.
- Remoção do administrador pela interface e posterior desinstalação.

Há, contudo, uma distinção importante. O teste comprova que o administrador pode ser desativado manualmente após a sessão. Ele não comprova que a proteção contra desinstalação desaparece automaticamente. Essa interpretação de R4 precisa permanecer explícita na documentação.

O material fornecido também não permite verificar integralmente `encerrar()`, o tratamento final do executor e a implementação completa de restauração no boot.

## Segurança

Não identifiquei no diff evidência de transmissão indevida de conteúdo de Acessibilidade, exposição de credenciais ou introdução de comando de encerramento de sessão em produção.

A exclusão de campos de senha e edição, a restrição por pacote e a validação de sessão ativa são medidas positivas. A precisão da identificação de aplicativos continua sendo uma questão de segurança e de prevenção de bloqueios indevidos.

A exceção autorizada de push público anonimizado foi considerada e não constitui motivo de reprovação.

## Decisão para a rodada 3

**Correções prioritárias:** achados 1, 2 e 3. Os achados 4 a 6 devem receber testes de regressão e tratamento correspondente.

A aprovação permanece bloqueada mesmo que a CI desta rodada esteja verde, porque parte das asserções atuais permite sucesso sem demonstrar integralmente o comportamento exigido.

**Resultado final — REPROVADO.** Não recomendar a tag `A05-aprovado` nesta rodada.