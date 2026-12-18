# W04 — Revisão independente da rodada 2

**REPROVADO.** Duas falhas de sistema e um terceiro bloqueio residual observado no Firefox impedem aceitar a integração. A produção ainda injeta o aplicador em `Program.cs:31–36` e o motor chama `Aplicar` e `Reverter` em `MotorServico.cs:228,268`. A proposta de retirar essa camada é adequada para proteger R4. A retirada deixa o objetivo específico de W04 bloqueado. Não há tag nem autorização para instalar.

## Base da decisão

Revisei o diferencial Windows `a154183..bf41d65` em master, o [parecer anterior](W04-rodada1.md), a [resposta](W04-resposta-rodada1.md), o contexto, as decisões e pendências e o [plano](../PLANO.md) §§2.1, 6, 9 e 9.1. Os testes de `8ad39d9` precedem `b511a4d` (7 falhas no log 01). A regressão de `daded8e` precede `a5e4516` (1 falha no 01b). `d27166d` troca dependência de texto pelo resultado da navegação. `bf41d65` registra evidências e proposta.

Conferi o [run 50200920284](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50200920284) com `gh run view`, inclusive o log do passo que saiu com código 1. SHA `d27166d8811fce970c8af29c17ff3fd5f0267f42`. Comparei em memória os dois ZIPs do Actions com a [cópia versionada](../evidencias/W04/rodada2-runner/50200920284/). Os 57 arquivos de sistema e os 4 de unitários coincidem byte a byte. Passaram 8 + 407 + 23 = 438 testes e 1 DEV. O [log de sistema](../evidencias/W04/rodada2-runner/50200920284/sistema/sistema.log) confirma 20 aprovados e 2 falhas nos 22 previstos pelo workflow. Nenhum teste ou run foi iniciado nesta revisão.

## Reavaliação dos cinco achados

### 1. Crítico, aberto — R4

A asserção estrita voltou. Em `PoliticasSistemaTestes.cs:195–278` a medição começa antes de reverter. O teste exige URL e HTTP 2xx na mesma conexão e aba, com cache desativado. A nova instância é controle. Conferi os resumos de [Chrome](../evidencias/W04/rodada2-runner/50200920284/sistema/politicas-chrome-resumo.log) e [Edge](../evidencias/W04/rodada2-runner/50200920284/sistema/politicas-edge-resumo.log).

| Após bloqueio confirmado de example.com | Chrome | Edge |
|---|---|---|
| Reversão direta, última observação ainda bloqueada | 14,2 s | 14,3 s |
| Substituição por domínio reservado, ainda bloqueado | 14,4 s | 14,6 s |
| Remoção de valores mantendo a chave, ainda bloqueado | 14,1 s | 14,2 s |
| Novo processo após reversão final | HTTP 2xx | HTTP 2xx |

As duas APIs retornaram sucesso e permaneceu o erro de administrador. Os controles reproduziram o bloqueio antes de cada alteração. A contingência da rodada 1 foi cumprida. **Precisão temporal:** o laço só inicia tentativas antes de 14.000 ms e admite sucesso até 15.000 ms. Há uma fração final sem amostra. A evidência prova falha no ensaio e não determina o instante de liberação nem sua impossibilidade permanente.

O [PolicyLoaderWin](https://github.com/chromium/chromium/blob/main/components/policy/core/common/policy_loader_win.cc) registra eventos de diretiva de usuário e máquina e solicita `Reload(false)` ao receber sinal. [RefreshPolicyEx](https://learn.microsoft.com/windows/win32/api/userenv/nf-userenv-refreshpolicyex) pede processamento. [gpupdate /target:computer /force /wait:15](https://learn.microsoft.com/windows-server/administration/windows-commands/gpupdate) é uma alternativa oficial ainda sem ensaio aqui. Pode esperar pelo processamento da diretiva de computador, sem confirmação de que cada navegador consumiu a mudança. Também reaplica diretivas alheias. O broadcast de `WM_SETTINGCHANGE` pelo serviço na sessão 0 tampouco garante entrega às janelas do usuário. O ensaio de navegador chama diretamente o aplicador, separado da prova do serviço.

Portanto há uma limitação estrutural de garantia de prazo nessa arquitetura. Os dados não provam defeito universal do Chromium. Não exigir gpupdate na rodada 3 nem incorporá-lo ao serviço. Um experimento futuro isolado no runner precisará medir o efeito no navegador, inclusive quando o emissor for o serviço. No Firefox, uma atualização de diretiva Windows não oferece uma garantia de releitura do arquivo já consumido na inicialização.

### 2. Atendido com decisão de escopo — aba ociosa

Ratifico a proposta de `DECISOES-AUTONOMAS.md:69` pelo §9.1. Preservar o conteúdo renderizado e avaliar a navegação ou recarga na mesma aba depois de a política entrar em vigor. As capturas [Chrome](../evidencias/W04/rodada2-runner/50200920284/sistema/03-chrome-bloqueado-politica.png) e [Edge](../evidencias/W04/rodada2-runner/50200920284/sistema/politicas-edge-bloqueado.png) mostram a página de bloqueio. Os logs registram DOM preservado na leitura imediata e `ERR_BLOCKED_BY_ADMINISTRATOR` na terceira tentativa em ambos. Não prometer troca espontânea da página, bloqueio da primeira tentativa ou interrupção de mídia já carregada. A prova usa example.com como domínio controlado pela lista de teste. Não demonstra Instagram real.

### 3. Cobertura solicitada atendida, risco de R4 permanece

Edge real falhou na liberação. O [Firefox real](../evidencias/W04/rodada2-runner/50200920284/sistema/politicas-firefox-resumo.log) usou BiDi e policies.json sem política Mozilla no Registro. Houve `NS_ERROR_BLOCKED_BY_POLICY` antes e depois da remoção no mesmo processo e documento carregado no novo. O teste verde exige a persistência do erro como caracterização. Não prova liberação nem aplicação a um Firefox aberto antes da sessão. Brave estava ausente. Registro real e geração não demonstram navegação no Brave. As limitações constam das decisões e pendências. Manter a verificação do Brave para W11 sem habilitar políticas inseguras no notebook.

### 4. Atendido para as falhas pedidas, com limite de atomicidade

`AplicadorPoliticas.cs:625–734` registra as chaves retornadas e persiste imediatamente em `GarantirChaveRastreada`. Se falhar o salvamento, tenta remover em ordem inversa apenas chaves novas vazias. `GravarTextoAtomico` cria temporário vizinho, força gravação, fecha e publica com Move na criação ou Replace na atualização. O finally limpa o temporário aberto. Manifesto e JSON usam a rotina. Os testes cobrem temporário indisponível, criação sem resíduo e falha na segunda aplicação com reversão por outro aplicador a partir do disco em Chromium e Firefox. A publicação de cada arquivo é atômica. Uma queda entre criar chaves e persistir, uma criação parcial que lance antes de retornar ou falha da compensação ainda pode deixar chave vazia. Registrar esse limite antes de reativar. Não há transação entre Registro e disco.

### 5. Atendido — higiene

As duas duplicatas saíram de `PENDENCIAS.md`. `SnapshotValor.De` rejeita tipo Outro antes da sobrescrita. `LerPadraoWebsiteFilter` exige string nos dois percursos da lista Block. Há regressões de preservação do valor e de exceção específica para itens inválidos na aplicação e reversão.

## Rodada 3 — instruções em ordem

1. **Escrever primeiro regressões que falhem na integração atual.** Exercitar a composição real do serviço com políticas externas sentinela e perfil descartável no Actions. Exigir invariância de valores, tipos, chaves, arquivo e ausência de novo manifesto ao iniciar, adicionar (R3), reaplicar, reiniciar, atravessar sobreposição manual/agendada (R6) e terminar. Manter duração, trava sem parada, lista e hosts (R1–R5). Testar separadamente a recuperação de manifesto anterior.
2. **Retirar toda aplicação automática de W04 do serviço distribuído**, inclusive no DEV que representa a produção no runner. Sem URLBlocklist, WebsiteFilter, DnsOverHttpsMode ou DNSOverHTTPS nos quatro navegadores. Sem opção de ativação pelo usuário. DoH desligado pode mudar privacidade e resolução fora da sessão e não foi provado reversível em memória. Um aviso não soluciona R4. Preservar somente recuperação de alterações anteriores identificadas pelo manifesto fora de sessão, com nova tentativa em erro e preservação de terceiros. Não apagar manifesto pendente nem reativar a camada no reinício.
3. **Substituir a expectativa de aplicação no teste do serviço pela de isolamento e liberação efetiva.** No Actions, testar Chrome e Edge abertos e Firefox, incluindo processo iniciado durante a sessão. Verificar acesso inicial, bloqueio atribuível ao hosts em domínio de teste sem conexão previamente reutilizável, e acesso automático ao domínio após o fim na mesma instância, sem ação manual. Usar controle acessível, domínio distinto para a prova de bloqueio se necessário, navegação nova sem cache e prova de documento válido. Medir desde o fim efetivo, usar todo o orçamento de 15 s com operações limitadas pelo tempo restante, registrar tempos, falhas e capturas. Se o hosts também deixar bloqueio residual, tratar como falha real. Não forçar fechamento, alterar perfis pessoais ou aceitar outro processo como liberação.
4. **Separar provas de produção e pesquisa.** Manter as verificações de montagem, preservação e reversão. Conservar os ensaios estritos de aplicação direta em suíte experimental explícita, executável somente no Actions descartável e obrigatória antes de qualquer reativação. Manter a caracterização do Firefox separada da exigência futura de liberação. Documentar comando/filtro e motivo. Substituir cada cenário retirado da suíte obrigatória pela respectiva prova do caminho realmente entregue. Não usar Skip, continue-on-error, inversão de voltouDinamico ou mera redução da contagem. Conferir nomes e total esperado, zero falhas e zero ignorados na suíte obrigatória. Publicar evidências vermelhas e verdes e identificar exatamente o que ficou fora.
5. **Formalizar em decisões, pendências e contexto** a decisão sobre abas, a desativação, como desfazê-la e a perda de cobertura. Manter Drive/vídeo pendente. Exigir para reativar prova por navegador do efeito de DoH, bloqueio e restauração das configurações e da navegação no mesmo processo com serviço real, inclusive início durante a sessão. W09 deve tratar explicitamente DoH via HTTPS. Bloquear 53/853 e usar hosts não garante conter DoH em 443.
6. **Voltar à revisão com CI verde do caminho entregue.** Se a camada continuar retirada, a orientação final é §9.1(c), W04 bloqueada e isolada, sem tag de aprovação. Retirar a camada inteira inviabiliza o objetivo próprio de W04, o que impede aceitar como simples pendência ou simplificação concluída. Prosseguir com W08 independente e com os componentes independentes de W09. Registrar como dependente a garantia de cobertura de todas as consultas com DoH ativo. Não declarar essa garantia até demonstrá-la. Se a integração ainda deixar bloqueio, não liberar o caminho afetado.

Este parecer é a única alteração da revisão. Não houve uso do Registro, serviços ou navegadores locais, instalação, mudança do plano ou de Android.
