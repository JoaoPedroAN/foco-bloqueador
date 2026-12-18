# REPROVADO — A05, rodada 3 final

**Decisão técnica conforme §9.1(c) — A05 bloqueado.** Não recomendo a tag `A05-aprovado`.

A terceira rodada resolveu a maior parte dos achados anteriores. Entretanto, permanecem uma regressão na proteção contra parada forçada e uma falha de recuperação da VPN que comprometem objetivos centrais do recurso.

Revisão estática independente, exclusivamente sobre o material fornecido. Nenhuma ferramenta ou comando foi executado. O resultado da CI final permanece separado deste parecer.

## 1. Achados remanescentes

### 1. ALTA — Diálogo de parada forçada sem identificação fica desprotegido

**Arquivos**
- `nucleo/ExtratorConfiguracoes.kt`
- `nucleo/DecisorDeConfiguracoes.kt`
- `nucleo/ExtratorEReconexaoTeste.kt`
- `ferramentas/prova-a05.sh`

**Funções** — `telaSensivel`, `bloquear`, `dialogoForcarParadaExigeIdentidadeDoFocoNaPropriaJanela`.

**Cenário concreto**

O usuário consegue acionar a confirmação de parada antes que a tela de informações seja substituída pela tela de bloqueio. O diálogo contém apenas:

```text
Force stop?
If you force stop an app, it may misbehave.
```

A implementação agora exige que a própria janela contenha uma identidade reconhecida do Foco.

```kotlin
if (nome in titulosForcarParada) {
    return identificadores.any { normalizar(it) in identidadesFoco }
}
```

O teste JVM reproduz exatamente essa estrutura e exige `false`, inclusive imediatamente depois de reconhecer as informações do Foco.

A remoção do contexto residual corrigiu o falso positivo da rodada anterior, mas introduziu uma lacuna na defesa do diálogo sem identidade.

O script integrado verifica a existência do botão antes da sessão e o fechamento da página de informações durante a sessão. Não verifica se uma confirmação já aberta pode concluir a parada.

O caminho de exploração completo ainda depende do comportamento da interface e das proteções nativas do aparelho. A ausência de proteção no decisor está demonstrada pelo próprio teste.

**Correção**

Associar a confirmação à página de origem mediante contexto transitório validado, com identidade, continuidade de navegação e prazo curto. Invalidar o contexto diante de troca incompatível de aplicativo, perda de identificação ou expiração.

Uma identidade explícita de outro aplicativo deve prevalecer.

**Teste de regressão**

- Informações do Foco → diálogo genérico correspondente → bloquear.
- Informações do Chrome → diálogo genérico → permitir.
- Informações do Foco → navegação incompatível → diálogo genérico → permitir.
- Diálogo sem origem verificável → permitir.
- Prova integrada de que uma confirmação acessível durante a sessão não consegue interromper o Foco.

**Critérios afetados** — R2, §3.2 e objetivo explícito de A05.

---

### 2. ALTA — Encerramento inesperado do leitor DNS deixa a VPN aparentemente ativa

**Arquivos**
- `FocoVpnService.kt`
- `nucleo/EstadoReconexaoVpn.kt`

**Funções** — `lacoDeConsultas`, `abrirVpn`, `executar`, `avaliar`.

**Cenário concreto**

O túnel é estabelecido e `aoAbrirTunel()` registra `tunelAtivo = true`.

Posteriormente, a thread responsável pela leitura da interface virtual recebe EOF ou uma exceção.

```kotlin
if (n < 0) break
```

Ou:

```kotlin
catch (e: Exception) {
    if (rodando && tun.aberto)
        Log.w(TAG, "laço de consultas terminou: ${e.message}")
}
```

Nos dois caminhos, a thread termina sem comunicar a falha ao controlador da VPN.

O estado permanece ativo e a reconexão depende desta condição:

```kotlin
if (!tunelAtivo && (...)) {
```

Consequentemente, enquanto não ocorrer outro evento de recuperação, o serviço pode manter a interface e a notificação de funcionamento sem nenhum consumidor das consultas DNS.

Se a interface continuar instalada, inclusive domínios permitidos podem deixar de resolver durante o restante da sessão.

O problema já existia parcialmente no código anterior. A nova máquina de estados continua sem representar essa falha operacional.

**Correção**

Comunicar o término inesperado do leitor ao executor principal, identificar a instância do túnel que falhou, fechar seus recursos e permitir reconexão controlada.

O encerramento voluntário de um túnel antigo não pode invalidar um túnel novo.

**Teste de regressão**

- Simular EOF inesperado.
- Simular exceção de leitura.
- Confirmar fechamento e nova tentativa.
- Confirmar resolução de domínio permitido após recuperação.
- Confirmar manutenção do bloqueio e do horário original.
- Confirmar ausência de reconexão após expiração.

**Critérios afetados** — A02, A05 e disponibilidade da internet durante a sessão.

---

### 3. MÉDIA — Isolamento dos instrumentados permanece incompleto

**Arquivo** — `VpnReconexaoEBateriaTeste.kt`

**Função** — `vpn_RevogacaoEReconexaoPreservamSessao`.

**Cenário concreto**

O teste executa:

```kotlin
Shell.executar("pm grant $pacote android.permission.POST_NOTIFICATIONS")
```

O estado anterior dessa permissão não é capturado nem restaurado.

Além disso, a lista é substituída diretamente no armazenamento depois da obtenção de `ControleGlobal`. Caso o controlador mantenha uma lista em memória, a eficácia dessa substituição depende do comportamento de recarga, que não está demonstrado no material.

A restauração do arquivo, dos serviços de Acessibilidade e da autorização da VPN melhorou substancialmente. A pendência de isolamento é menor que na rodada anterior.

**Correção**

Preservar e restaurar a permissão de notificações. Garantir que a lista utilizada pelo controlador corresponda à configuração preparada pelo teste.

**Teste de regressão**

Executar com notificações inicialmente concedidas e inicialmente negadas, incluindo falha simulada durante a reconexão. Comparar o estado anterior e posterior.

**Critérios afetados** — §4 e confiabilidade dos testes.

---

### 4. MÉDIA — A prova de início duplicado ainda depende de log histórico

**Arquivo** — `ferramentas/prova-a05.sh`

**Trecho** — `InicioDuplicado_RecusadoSemFila`.

**Cenário concreto**

A asserção procura uma mensagem em todo o conteúdo disponível do logcat:

```bash
adb logcat -d -s FocoVpn:I |
    grep -F 'iniciar(1 min): aceita=false motivo=ja_ativa'
```

Uma mensagem equivalente de execução anterior pode satisfazer a condição.

Também não há comparação explícita do horário de término antes e depois do segundo pedido.

O defeito original da fila foi corrigido no serviço. A fragilidade restante pertence à prova automatizada.

**Correção**

Delimitar os registros produzidos pelo pedido atual e comparar o término persistido antes e depois da solicitação.

**Teste de regressão**

Preparar uma mensagem antiga idêntica, emitir um novo pedido e exigir evidência nova de recusa, horário preservado e ausência de sessão adicional após o vencimento.

**Critérios afetados** — R1, P2 e §9.

## 2. Reavaliação cumulativa das rodadas anteriores

| Achado anterior | Resultado na rodada 3 |
|---|---|
| R4 e bloqueio de conexões sem VPN | **Resolvido no escopo orientado** |
| Cobertura insuficiente das páginas AOSP | **Resolvido no desenho dos testes**, com ressalva da parada forçada |
| Proteção do Device Admin pela interface | **Melhorado substancialmente** |
| Extração ampla de títulos | **Resolvido para os casos apresentados** |
| DNS estrito sem validação anterior à sessão | **Resolvido** |
| Aprovação enganosa da filtragem DNS | **Resolvido para o modo suportado** |
| Contexto residual de outro aplicativo | **Resolvido**, com regressão no diálogo genérico |
| Identidade Compose secundária | **Resolvido para o cenário solicitado** |
| Pedido duplicado enfileirado | **Resolvido no serviço** |
| Revogação e reconexão | **Parcial**, falta recuperação do leitor DNS |
| Pedido oficial de isenção de bateria | **Resolvido no desenho do teste** |
| Isolamento dos instrumentados | **Parcial** |

## 3. DNS particular estrito

A estratégia adotada nesta rodada é tecnicamente defensável.

O serviço recusa uma nova sessão antes de chamar `c.iniciar()` quando detecta DNS particular estrito. Se a incompatibilidade surgir posteriormente, preserva a sessão, fecha o túnel e mantém as demais camadas de bloqueio.

O script agora diferencia três situações:

- Recusa de início com DNS estrito.
- Filtragem seletiva em configuração compatível.
- Degradação temporária e retomada após alteração externa.

A prova de filtragem seletiva exige simultaneamente domínio permitido resolvendo e domínio bloqueado falhando.

**Considero encerrados os achados anteriores referentes à aprovação enganosa do DNS.**

Permanece uma limitação de cobertura durante a pausa da VPN. A filtragem DNS fica indisponível enquanto durar a incompatibilidade. Essa decisão deve constar em `DECISOES-AUTONOMAS.md`, juntamente com o impacto sobre navegadores não reconhecidos.

Não classifico uma alteração externa via ADB como uma burla comum do usuário, pois o próprio plano reconhece esse limite.

## 4. Avaliação específica de R4

**R4 está substancialmente atendida pelo desenho apresentado, sob a configuração orientada.**

São pontos favoráveis:

- Recusa de manter o serviço aberto fora da sessão.
- Fechamento do túnel no encerramento.
- Remoção da notificação em primeiro plano.
- Cancelamento da leitura de Configurações fora da sessão.
- Verificação de resolução dos dois domínios após o término.
- Verificação de navegação pelo Chrome.
- Verificação das oito páginas de Configurações após o término.
- Desativação do administrador pela interface oficial e desinstalação posterior.

A orientação de manter **“Bloquear conexões sem VPN” desligado** é coerente com a arquitetura de VPN exclusiva de DNS. Deve ser registrada como alteração técnica da recomendação original do §3.2.

O Device Admin permanece ativo até sua desativação manual. A prova demonstra que o usuário recupera a possibilidade de desativá-lo fora da sessão. Não demonstra remoção automática dessa autorização.

Não classifico essa persistência, isoladamente, como violação bloqueante de R4, considerando que a autorização foi concedida pelo usuário e sua desativação volta a estar acessível.

A CI final deverá confirmar essas propriedades em execução.

## 5. Segurança e privacidade

Não identifiquei, no material apresentado:

- Exposição de credenciais.
- Transmissão indevida dos textos de Acessibilidade.
- Comando de encerramento de sessão disponível em produção.
- Remoção do administrador por extras de desenvolvimento em produção.
- Ampliação injustificada da leitura para aplicativos arbitrários.

A restrição por pacote, janela ativa e sessão, a exclusão de campos sensíveis e o limite de 180 nós são medidas positivas.

A permissão `ACCESS_NETWORK_STATE` possui finalidade compatível com a consulta apresentada.

A exceção autorizada de push público anonimizado foi considerada e não constitui impedimento.

## 6. Aderência ao A05

| Critério | Parecer estático |
|---|---|
| Device Admin | Adequado |
| Recusa de desinstalação | Adequado |
| Informações do Foco | Adequado |
| Acessibilidade | Adequado |
| Administradores do dispositivo | Adequado |
| VPN e DNS particular | Adequado no modo suportado |
| Opções do desenvolvedor | Adequado |
| Data e hora | Adequado |
| Redefinição de fábrica | Adequado |
| Forçar parada | **Insuficiente** |
| Reinício e reaplicação | Estratégia adequada |
| Serviço em primeiro plano | Adequado |
| Recuperação de falha do leitor DNS | **Insuficiente** |
| Isenção de bateria | Estratégia adequada |
| Orientação de VPN sempre ativa | Adequada |
| Samsung One UI 9 | Validação prevista para A07 |
| R4 | Adequada sob a configuração orientada, pendente de CI |

A ausência de validação em Samsung real não constitui defeito desta rodada. O plano reserva essa validação para A07.

## 7. Decisão definitiva conforme §9.1

| Severidade | Quantidade |
|---|---:|
| Crítica | 0 |
| Alta | 2 |
| Média | 2 |

**§9.1(a) — Aceitar com pendência:** descartado. Os achados altos atingem a proteção contra parada e a disponibilidade da camada DNS.

**§9.1(b) — Simplificar o escopo:** descartado. Retirar essas garantias comprometeria objetivos expressos de A05 e poderia regredir A02.

**§9.1(c) — Marcar como bloqueado:** decisão adotada.

### Encaminhamento

- Registrar A05 como bloqueado em `PENDENCIAS.md`.
- Registrar a decisão técnica e as mudanças de orientação da VPN em `DECISOES-AUTONOMAS.md`.
- Não criar a tag `A05-aprovado`.
- Permitir avanço das partes independentes de A06 e A08, preservando como bloqueadas as integrações que dependam das garantias pendentes de A05.
- Manter A07 bloqueado para instalação real até resolução dos achados altos.

Esta é a decisão final da terceira rodada. Não estou solicitando uma quarta rodada automática.

**Parecer final — REPROVADO. A05 BLOQUEADO conforme §9.1(c), independentemente do resultado da CI final.**