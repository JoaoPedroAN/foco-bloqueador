# REPROVADO — A06, rodada 1

A interface apresenta uma boa base, mas ainda existem falhas independentes de A05 que impedem a aprovação, especialmente na confirmação do horário de término, na configuração das permissões e na preservação de R4.

Revisão estática exclusivamente sobre o material fornecido. Nenhuma ferramenta ou comando foi executado. As evidências de CI ficam para avaliação separada.

O bloqueio de produção decorrente de A05 foi considerado uma restrição deliberada e não foi contabilizado como defeito de A06.

## 1. Achados

### 1. ALTA — Horário confirmado pode divergir do término efetivo

**Arquivos**
- `PainelFoco.kt`
- `MainActivity.kt`

**Funções** — `PainelFoco`, `confirmarSessao`, callback `consentimentoVpn`.

**Cenário concreto**

Às 17h00, o usuário seleciona cinco minutos e recebe a confirmação:

> Não será possível parar até 17:05. Confirmar?

O horário é calculado ao pressionar “Revisar sessão” e armazenado em `fimConfirmar`.

```kotlin
fimConfirmar = DateTimeFormatter.ofPattern("HH:mm")
    .format(agora().plusSeconds(it * 60L).atZone(fuso))
```

Se o usuário aguardar três minutos antes de confirmar, o serviço receberá uma solicitação de cinco minutos às 17h03. A sessão terminará aproximadamente às 17h08.

O mesmo problema ocorre caso o usuário demore para conceder a autorização da VPN depois da confirmação.

A persistência de `fimConfirmar` com `rememberSaveable` amplia o cenário para recriações da Activity.

Como a sessão é irreversível, o usuário pode ficar bloqueado além do horário que autorizou.

**Correção**

- Concluir as permissões necessárias antes da confirmação definitiva.
- Recalcular o término no momento da confirmação.
- Se o horário apresentado tiver mudado, exigir nova confirmação com o horário atualizado.
- Invalidar confirmações antigas quando houver mudanças relevantes de estado.
- Utilizar uma referência temporal coerente com o motor de sessão.

**Teste de regressão**

- Abrir confirmação às 17h00 para cinco minutos.
- Avançar o relógio falso até 17h03.
- Pressionar “Confirmar”.
- Exigir nova confirmação para 17h08, sem iniciar anteriormente.
- Repetir com demora na autorização da VPN e recriação da Activity.
- Comparar o horário confirmado com o término registrado pelo controlador.

**Critérios afetados** — P4, R1 e A06.

---

### 2. ALTA — Consulta do checklist pode interferir na VPN existente fora da sessão

**Arquivo** — `MainActivity.kt`

**Funções** — `atualizarPainel`, `onResume`, `conferirPermissao`.

**Cenário concreto**

A atualização do painel utiliza:

```kotlin
PermissaoPainel.VPN to (VpnService.prepare(this) == null)
```

Essa chamada ocorre automaticamente ao abrir ou retomar a Activity e depois de alterações na lista.

`VpnService.prepare()` não é uma consulta puramente observacional. Dependendo da autorização previamente concedida e do estado do Android, a preparação pode alterar qual aplicativo está preparado para fornecer a VPN.

Considere um aparelho com autorização anterior para o Foco e outra VPN atualmente em uso. A simples abertura do painel pode provocar uma tentativa de preparação da VPN do Foco, com risco de interferência na conexão existente.

O problema também alcança a variante de produção, pois a chamada ocorre antes da avaliação de `BuildConfig.EH_DEV`.

O material não demonstra uma desconexão efetiva em uma versão específica do Android. O risco decorre do uso automático de uma operação potencialmente modificadora para consultar o checklist.

**Correção**

- Retirar `VpnService.prepare()` da atualização passiva do painel.
- Reservar a preparação para uma ação explícita do usuário ou para o fluxo autorizado de início.
- Quando não houver uma consulta confiável e sem efeitos colaterais, apresentar um estado neutro de verificação.
- Informar previamente sobre eventual substituição de outra VPN.

**Teste de regressão**

- Injetar uma implementação falsa da preparação de VPN e exigir zero chamadas ao abrir, retomar e editar o painel.
- Verificar que a ação explícita de configurar VPN executa a preparação.
- Em ambiente descartável, estabelecer outra VPN, abrir e retomar o Foco fora da sessão e verificar a preservação da conexão original.

**Critérios afetados** — R4, segurança operacional e A06.

---

### 3. MÉDIA — Configuração guiada permite iniciar com permissões importantes pendentes

**Arquivos**
- `MainActivity.kt`
- `PainelFoco.kt`

**Funções** — `atualizarPainel`, `confirmarSessao`, `PainelFoco`.

**Cenário concreto**

O checklist identifica corretamente os estados do administrador e da bateria. Entretanto, a disponibilidade do início considera somente:

```kotlin
val impedimento = when {
    !BuildConfig.EH_DEV -> ...
    FocoVpnService.usaDnsParticularEstrito(this) -> ...
    !acessibilidade -> ...
    else -> null
}
```

No build dev, com Acessibilidade habilitada e DNS compatível, o usuário consegue confirmar uma sessão mesmo com:

- Administrador do dispositivo pendente.
- Isenção de bateria pendente.
- VPN ainda sem autorização.

O próprio teste integrado utiliza esse caminho sem demonstrar a conclusão das demais etapas.

O plano descreve uma configuração guiada seguida pelo início da sessão. O código não estabelece claramente quando essa configuração está concluída nem explica ao usuário as consequências de iniciar com proteções pendentes.

O plano também não determina expressamente que toda permissão seja um impedimento absoluto. Por isso, classifico o problema como médio.

**Correção**

Definir explicitamente quais permissões são obrigatórias para iniciar e quais admitem funcionamento limitado.

Para as obrigatórias, impedir o início e direcionar à etapa pendente. Para as opcionais, informar claramente a consequência da ausência antes da confirmação.

Manter a indisponibilidade de produção enquanto A05 permanecer bloqueado.

**Teste de regressão**

Criar uma matriz de estados contendo:

- Acessibilidade ausente.
- Administrador ausente.
- Isenção de bateria ausente.
- VPN sem consentimento.
- Todas as permissões concedidas.
- Produção com proteção ainda indisponível.

Verificar a disponibilidade do início, o motivo apresentado e a ausência de solicitações indevidas ao serviço.

**Critérios afetados** — configuração guiada de A06 e clareza da proteção oferecida.

---

### 4. MÉDIA — Solicitação pendente de VPN é perdida na recriação da Activity

**Arquivo** — `MainActivity.kt`

**Funções** — `confirmarSessao`, callback `consentimentoVpn`, `onCreate`.

**Cenário concreto**

A duração aguardando autorização fica armazenada somente em um campo da Activity.

```kotlin
private var minutosPendentes = 0
```

O usuário confirma cinco minutos, abre o diálogo de autorização da VPN e ocorre uma recriação da Activity, por exemplo, durante uma mudança de configuração.

A nova instância começa com `minutosPendentes = 0`. Mesmo que a autorização retorne com sucesso, esta condição impede o início:

```kotlin
if (it.resultCode == RESULT_OK && minutos > 0)
```

O usuário retorna ao painel sem sessão iniciada e sem explicação específica.

Há ainda uma inconsistência entre a persistência da confirmação Compose e a duração pendente da Activity.

**Correção**

Preferencialmente, concluir a autorização da VPN antes da confirmação definitiva, eliminando a necessidade de armazenar uma sessão já confirmada durante o consentimento.

Caso a solicitação pendente seja preservada, utilizar estado recuperável, distinguir configuração avulsa de início de sessão e revalidar todas as condições antes de prosseguir.

**Teste de regressão**

- Solicitar autorização durante o fluxo de início.
- Recriar a Activity antes do resultado.
- Simular autorização concedida e negada.
- Confirmar que o fluxo retorna a um estado coerente, sem início silencioso, duplicado ou perdido.
- Verificar que configurar apenas a VPN nunca inicia uma sessão.

**Critérios afetados** — R1, P4 e confiabilidade de A06.

---

### 5. MÉDIA — Testes de lista não comprovam a integração com o controlador

**Arquivos**
- `PainelFocoTeste.kt`
- `PainelFocoIntegradoTeste.kt`
- `nucleo/ControleSessao.kt`

**Funções** — `Lista_SoAdicionarDuranteSessao`, `adicionarItem`, `editarLista`, `persistirAlteracao`.

**Cenário concreto**

O teste de lista fornece uma implementação artificial:

```kotlin
aoAdicionar = { adicionado = it; null }
```

E verifica se o item normalizado chegou ao callback.

Isso comprova a interação básica da interface, mas não demonstra que:

- O item foi persistido.
- O controlador passou a utilizar a nova lista imediatamente.
- O item permanece depois da recarga.
- A desativação de grupos está impedida durante a sessão.
- A remoção é recusada diretamente pelo controlador durante a sessão.
- A edição volta a funcionar após o término.
- Uma falha de gravação preserva a lista anterior.

O teste integrado inicia uma sessão real, mas não exercita nenhuma dessas operações.

A implementação de `editarLista` contém uma proteção positiva contra alterações durante o bloqueio. A lacuna está na comprovação dos novos caminhos introduzidos por A06.

**Correção**

Acrescentar testes JVM do controlador usando diretório temporário e relógios falsos, complementados por testes Compose dos controles de grupo e por uma prova integrada da edição.

**Teste de regressão**

1. Criar e remover domínio e pacote fora da sessão.
2. Desativar e reativar grupo fora da sessão.
3. Iniciar sessão.
4. Adicionar domínio e pacote.
5. Verificar a lista efetiva imediatamente e após recarga.
6. Tentar remover e desativar grupo diretamente pelo controlador.
7. Confirmar que o arquivo permanece inalterado nas recusas.
8. Expirar a sessão.
9. Confirmar que as operações de remoção e desativação voltam a ser aceitas.

**Critérios afetados** — R3, R4, A06 e §9.

---

### 6. MÉDIA — Teste integrado possui condições de corrida na atualização da interface

**Arquivo** — `PainelFocoIntegradoTeste.kt`

**Função** — `confirmacaoDevIniciaSessaoRealQueExpira`.

**Cenário concreto**

O teste aguarda a sessão e a interface de rede:

```kotlin
regra.waitUntil(25_000) {
    controle.bloqueioAtivo &&
        Shell.executar("ip -4 addr show").contains("10.77.0.2/")
}
```

Logo depois, exige imediatamente:

```kotlin
regra.onNodeWithText("Sessão em andamento").assertIsDisplayed()
```

Entretanto, a Activity atualiza a contagem por um laço com intervalo de um segundo.

```kotlin
delay(1_000)
```

A sessão e a VPN podem estar ativas antes da próxima atualização do painel. O mesmo ocorre na expiração, quando a interface de rede já desapareceu e o painel ainda mostra a sessão anterior.

Existe também uma possível corrida entre habilitar a Acessibilidade pelas configurações e recriar a Activity antes de o serviço aparecer na lista de serviços habilitados.

Essas condições podem produzir falhas intermitentes mesmo com comportamento funcional correto.

**Correção**

- Aguardar explicitamente a disponibilidade da Acessibilidade antes de confirmar.
- Aguardar o estado esperado da árvore semântica Compose após cada transição.
- Verificar a redução efetiva da contagem entre duas observações.
- Manter os limites de tempo e as verificações independentes do controlador e da VPN.

**Teste de regressão**

Executar repetidamente o cenário com atrasos controlados entre a atualização do controlador e a recomposição da interface. Exigir início, redução da contagem, expiração e retorno ao estado editável.

**Critérios afetados** — confiabilidade dos testes de A06 e §9.

## 2. Aderência aos critérios do plano

| Critério | Parecer estático |
|---|---|
| Interface Compose em português | Adequado |
| Escolha da duração | Adequado |
| Limites de duração por variante | Adequado no código apresentado |
| Checklist de permissões | Parcial |
| Indicadores verdes e vermelhos | Adequado |
| Configurações restritas no Android 13+ | Orientação presente, cobertura insuficiente |
| Confirmação com horário de fim | **Insuficiente** |
| Ausência de botão de parar | Adequado |
| Contagem regressiva | Implementada, prova dinâmica insuficiente |
| Adição durante sessão | Implementada, integração insuficientemente testada |
| Recusa de remoção durante sessão | Adequada no código apresentado |
| Recusa de desativação de grupos | Adequada no código apresentado |
| Edição fora da sessão | Implementada, cobertura insuficiente |
| Preservação de R4 | **Pendente de correção na consulta da VPN** |
| Bloqueio deliberado de produção | Adequado diante da dependência de A05 |

## 3. Avaliação dos quatro testes obrigatórios

| Teste | Avaliação |
|---|---|
| `Onboarding_MostraPendencias` | Parcial. Exercita somente dois estados artificiais, sem validar os demais passos e o retorno das permissões. |
| `Inicio_ExigeConfirmacao` | Parcial. Comprova cancelamento e confirmação imediata, mas utiliza relógio fixo e não identifica o vencimento da confirmação. |
| `Tela_SemBotaoParar` | Parcial. Confirma a ausência do texto exato “Parar”. Convém verificar também ações equivalentes e descrições de acessibilidade. |
| `Lista_SoAdicionarDuranteSessao` | Parcial. Comprova a remoção desabilitada e o callback de adição, sem comprovar persistência, grupos ou aplicação efetiva. |

Os quatro testes previstos existem. A cobertura ainda não demonstra integralmente os respectivos objetivos.

## 4. Segurança, regressões e R4

### Pontos positivos

- O serviço VPN permanece com `android:exported="false"`.
- O caminho de desenvolvimento continua condicionado a `BuildConfig.EH_DEV`.
- A confirmação da interface possui uma segunda verificação de disponibilidade na Activity.
- A edição destrutiva da lista é recusada pelo controlador sob sincronização.
- O cache da lista é atualizado depois da gravação bem-sucedida.
- Não foi introduzido comando de encerramento da sessão.
- Não identifiquei novas permissões excessivas, credenciais expostas ou transmissão indevida de dados no material apresentado.
- O teste integrado procura restaurar os estados anteriores da Acessibilidade e da autorização VPN.

### Observações adicionais

O acesso ao armazenamento da lista ocorre de forma síncrona a partir dos callbacks da interface. Recomendo transferir as operações de disco para execução em segundo plano, preservando a sincronização do controlador. Trata-se de uma melhoria de robustez, sem evidência suficiente para classificá-la como bloqueante nesta rodada.

O estado de configurações restritas é inferido pela disponibilidade da Acessibilidade. A indicação neutra “verificar se necessário” é uma solução aceitável quando o sistema não fornece uma consulta conclusiva. A orientação deve estar acessível antes de o usuário sair do aplicativo para realizar a configuração.

### R4

A principal pendência independente de A06 é a preparação automática da VPN durante a atualização do painel.

A liberação dos controles de lista quando `tempoRestante()` retorna `null` está coerente com R4. Ainda falta comprovar essa transição mediante edição efetiva após a expiração.

Não há evidência suficiente para afirmar que A06 deixa um bloqueio persistente depois do término. Também não considero demonstrada a preservação integral do funcionamento normal de outra VPN fora da sessão.

## 5. Delimitação do parecer

Não foram contabilizados como defeitos de A06:

- Os achados remanescentes da revisão de A05.
- A indisponibilidade deliberada do início em produção.
- A ausência de validação no Samsung real, reservada para A07.
- A ausência de alarmes exatos e agendamentos, reservados para A08.
- A exceção autorizada de push público anonimizado.
- Resultados, capturas e histórico vermelho/verde da CI, sujeitos à avaliação separada.

## 6. Decisão da rodada

| Severidade | Quantidade |
|---|---:|
| Crítica | 0 |
| Alta | 2 |
| Média | 4 |
| **Total** | **6** |

Para a segunda rodada, priorizar:

1. Garantir que o horário efetivo corresponda ao consentimento de P4.
2. Eliminar a preparação automática da VPN nas consultas passivas do painel.
3. Definir e testar a conclusão da configuração guiada.
4. Corrigir o fluxo de consentimento diante da recriação da Activity.
5. Comprovar R3 com persistência e controlador reais.
6. Eliminar as condições de corrida dos testes integrados.

**Parecer final — REPROVADO na rodada A06-1.** Não recomendo a tag `A06-aprovado`. Os motivos da reprovação pertencem ao escopo independente de A06 e permanecem válidos mesmo que a CI atual esteja verde.