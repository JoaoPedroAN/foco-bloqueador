# A05 — Trava no Android — revisão independente, rodada 1

**REPROVADO.** O Android pode manter a rede bloqueada depois da sessão com “Bloquear conexões sem VPN” ligado, em desacordo com R4. O run verde também demonstra em uso real apenas duas das páginas de Configurações e não comprova a proteção do Device Admin pela interface do sistema.

## Escopo e ordem de implementação

Revisei o diff de A04-aprovado a 1e41934 no ramo android, as seções 3.2, 4, 6 e 9.1 de PLANO.md, o contexto, as decisões e as pendências do Android. R2 e R4 são centrais ao A05. R1, R3 e R5 foram considerados no fluxo existente de sessão e lista. R6 está previsto no A08. O diff contém também registros e evidências da rodada 2 do A04. Nenhum arquivo de windows/, PLANO.md ou workflow mudou no intervalo.

O commit 300523d adicionou testes e scripts antes da implementação. O [run 50214860123](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50214860123) falhou nesse SHA. O vermelho foi registrado em f938490 antes da implementação em 11f3899. O log vermelho mostra falha de compilação JVM por referências aos componentes ainda inexistentes. O código verde está em 58308b8, seguido apenas de documentação e evidências até 1e41934.

## Achados de gravidade alta

### 1. R4 falha quando “Bloquear conexões sem VPN” está ligado

FocoVpnService.kt:91–124 mantém o túnel durante a sessão e o fecha no fim. A VPN instala apenas a rota para o DNS virtual (linha 130). O Android bloqueia conexões fora do túnel quando essa opção de sistema está ligada. No encerramento, a disponibilidade da rede fica condicionada a intervenção nas Configurações. OrientacaoVpnActivity.kt:54 reconhece o efeito e sugere manter a opção desligada. A configuração descrita pelo §3.2 e a liberação integral de R4 permanecem incompatíveis no desenho atual. Fim_TudoLiberado confirma o fechamento do túnel e o acesso a duas páginas, sem medir conectividade com a opção ligada. [VPN sempre ativa e bloqueio de conexões no Android](https://developer.android.com/develop/connectivity/vpn#blocked-connections).

### 2. A prova de Configurações deixa de fora parte do critério A05

prova-a05.sh:110–127 abre Informações do app e Acessibilidade. A primeira página mostra “Forçar parada” antes da sessão, e a captura durante a sessão mostra a tela do Foco. A ação e sua confirmação não foram exercitadas separadamente. Administradores do dispositivo, VPN, DNS particular, Opções do desenvolvedor, Data e hora e Redefinição de fábrica aparecem no catálogo JVM. Esse teste passa títulos já extraídos ao decisor. A tarefa 2 do A05 pede teste por tela para demonstrar o reconhecimento no emulador. Manutenção do aparelho e Pasta Segura têm previsão em classes e títulos pt/en, com validação da One UI 9 real prevista para A07.

O manifesto do Device Admin declara BIND_DEVICE_ADMIN, metadado do administrador e XML com lista vazia de políticas. O run comprova a recusa de desinstalação enquanto o administrador estava ativo e o sucesso fora da sessão depois da remoção pelo caminho dev. A ativação no teste é feita via shell. FocoAdminReceiver.kt:11–12 devolve um aviso no pedido de remoção. A proteção pela interface depende do reconhecimento das páginas de administração e a prova atual não percorre esse fluxo. [Contrato de DeviceAdminReceiver](https://developer.android.com/reference/android/app/admin/DeviceAdminReceiver#onDisableRequested(android.content.Context,%20android.content.Intent)).

## Achados de gravidade média

### 3. A extração pode confundir título da página e identidade do app com textos secundários

LeitorConfiguracoes.kt:64–80 aceita paneTitle de qualquer nó percorrido e todo nó marcado como cabeçalho como candidato a título. A identidade do Foco pode vir dos primeiros 15 textos visíveis sem ID ou de qualquer cabeçalho. Um subtítulo homônimo pode satisfazer a regra de tela sensível, ou texto secundário pode satisfazer a identidade em Informações do app. A possibilidade decorre do código e não foi observada no run. Os testes negativos JVM recebem entradas já filtradas e não exercitam essa extração.

A leitura desta camada exige sessão ativa, pacote reconhecido e janela ativa. O leitor também valida ID e pacote na raiz, exclui nós invisíveis, editáveis e de senha, limita a travessia a 180 nós e não registra os textos. A camada de Configurações não lê a árvore fora da sessão. Apps e navegadores mantêm os caminhos existentes.

### 4. P2 registra o resultado sem impô-lo

No run, dns.google estava validado no Wi-Fi. instagram.com resolveu antes e retornou unknown host com a VPN e o DNS virtual ativos. prova-a05.sh:93–108 permite job verde quando o resultado é resolveu ou inconclusivo. O domínio livre de controle só é consultado antes, deixando sem controle concorrente uma possível falha geral de DNS durante a sessão.

### 5. Revogação e pedido de isenção de bateria têm prova parcial

FocoVpnService.kt:93–109 e :235–239 sinaliza a revogação ao executor, fecha o túnel anterior, grava o estado e tenta religar quando autorizada. A orientação encaminha ao consentimento oficial quando necessário. O run prova a subida pós-boot. Nenhum teste do run aciona onRevoke ou valida o retorno após consentimento. O manifesto declara a permissão de isenção de bateria, e IsencaoDeBateria.kt consulta PowerManager e prepara o pedido para o pacote do Foco. A captura demonstra o botão, sem confirmar diálogo, concessão ou retorno à atividade.

## Evidências conferidas

- [Run 50234299693](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50234299693) no commit 58308b8bbd565a2e949f1a8a1b323dfaa67e03d5, com unitarios e emulador verdes. Baixei os artefatos do Actions. SHA-256 idêntico em 26/26 arquivos do emulador e 2/2 da JVM arquivados em evidencias/A05/runner-50234299693. As 8/8 capturas de demonstração na raiz do A05 são idênticas aos PNGs oficiais correspondentes. Os PNGs 01 e 02 são registros locais de logs.
- **362 testes JVM**, com 361 aprovados, 0 falhas e 1 ignorado intencional no prod (listaDevUsaDominiosDeTesteFocoLocal). **5/5 instrumentados aprovados** no Android 17. O instrumentado novo verifica o manifesto. As provas de interface, desinstalação e reboot são executadas separadamente pelo script.
- O log confirma Trava_AbrirInfoDoApp_Fechada, Trava_AbrirAcessibilidade_Fechada, Trava_DesinstalarFalha (DELETE_FAILED_DEVICE_POLICY_MANAGER), Trava_RebootReaplica e Fim_TudoLiberado no escopo do script. Conferi visualmente Informações do app antes, durante e depois, e a orientação de VPN e bateria. No fim, o túnel some, Informações do app e Acessibilidade abrem, e a desinstalação sucede após a remoção do administrador.
- O reboot usa adb reboot. O runner aguarda sys.boot_completed, libera a tela do emulador e verifica foreground service, endereço do túnel, log de restauração e bloqueio do app-alvo. O reboot levou 58,825 s. A VPN ficou disponível 40,393 s depois da marca do boot, e o bloqueio foi confirmado 48,567 s depois da mesma marca. O receiver privado reutiliza o estado compartilhado em armazenamento privado após o primeiro desbloqueio.
- ControleSessao aplica o limite nominal de 12 h após a última gravação quando sessao.json está corrompido. A JVM cobre o vencimento com relógio controlado. Sem hora de rede, a comparação usa a hora de parede. A prova de reboot do runner envolve uma sessão válida.
- A03 registrou **897,07 ms a frio** e **628,12 ms a quente** do onResume do app-alvo ao primeiro quadro de bloqueio, ambos abaixo de 1.000 ms. A confirmação separada do título pelo UI Automator levou 1.032,45 ms e 942,15 ms.
- O GitHub confirmou que JoaoPedroAN/foco-bloqueador é privado. A identidade apresentada é Foco/Foco Dev. As referências a plataformas, fabricantes e serviços no diff são funcionais. O material consultado não contém uma lista nominal de marcas proibidas.

## Correções solicitadas para a rodada 2

1. Resolver a incompatibilidade entre R4 e o bloqueio de conexões sem VPN. Demonstrar no runner DNS e conectividade de um app livre após a expiração, com as configurações de VPN orientadas pelo Foco.
2. Provar no AOSP do runner cada página da seção 3.2, incluindo a proteção contra parada e o fluxo de administração. Verificar o estado inicial, o bloqueio durante a sessão e a liberação ao fim. Incluir páginas inofensivas e Informações de outro app durante a sessão. Manter para A07 a validação dos componentes específicos da One UI 9.
3. Restringir a extração ao título da página e ao cabeçalho que identifica o app, inclusive em Compose. Cobrir títulos incidentais, rótulos secundários homônimos e ausência de leitura desta camada fora da sessão.
4. Tornar P2 uma asserção do runner, com DNS particular estrito validado e, durante a mesma sessão, domínio livre resolvendo e domínio bloqueado falhando. Tratar explicitamente resultados inconclusivos.
5. Exercitar revogação e reconexão preservando a sessão, inclusive sem consentimento já concedido, e verificar o fluxo oficial de isenção de bateria.

Revisão feita por leitura do worktree e de artefatos existentes do Actions. Nenhum bloqueio foi instalado ou executado e nenhum run foi disparado durante a revisão.
