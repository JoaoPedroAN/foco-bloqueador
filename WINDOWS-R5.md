# Windows · execução do parecer de 19/12/2026

**W11 continua bloqueada.** Base pública df760a4. A suíte principal usou 3cda26358f10eafef2892138053c4b04696ee4af. O último candidato foi compilado de 0f1ee39c2e5751c2ae3781f66600ddbf198a73e3. O commit e226e1e acrescenta a opção local separada e muda a espera da remoção nos testes. Nenhum arquivo do candidato mudou nesse último passo. A pasta local não está embutida no instalador.

## Segurança e instalação

- **C01.** No [runner do candidato](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50571965727), o pacote teve SHA-256 E8E010E45715C626FC6DDA016EB4E3C67B657670FD2FD0E00D77EA0812BE89F5. O instalador verificou as ações do SCM antes do primeiro início. Na sessão de cinco minutos, reinício em 1.488 e 1.361 ms. DNS e prazo de sessão confirmados em 1.747 e 1.629 ms. Na terceira queda o processo independente devolveu a rede em 4.001 ms com o serviço parado, conservando o bloco do hosts. O teste iniciou o serviço novamente para concluir a sessão. Isso não demonstra limpeza integral ao expirar se o serviço continuar parado. Falhas repetidas de inicialização, reinício do Windows e todas as interfaces físicas continuam sem prova.
- **C02, A06, M02.** Sessão e lista passam pelo disco antes da publicação. A gravação periódica da agenda não impede a tentativa de limpeza. Uma gravação falha mantém aviso até a confirmação. Há limites para duração, datas incoerentes e data futura de arquivo corrompido. A previsão usa a união da agenda carregada e do período manual. O prazo é provisório sem hora confiável. Faltam falhas físicas e quedas em todas as fronteiras entre disco, resposta e memória. Uma solicitação interrompida exige nova consulta.
- **C03.** A rotina offline exige SYSTEM, caminho da instalação de produção e serviço comprovadamente parado. Para a conferência e o reparo integral das camadas atendidas, exige saldo nulo ou ausência de sessão e nenhuma agenda ligada ou pendente. Retorna 0 para limpo no escopo medido, 1 para divergência e 2 para inconclusivo. Em teste simulado recusou serviço ativo, agenda, sessão e JSON inválido. Conservou originais com falha no firewall e restaurou DNS estático e hosts na retomada. Segunda execução não reescreveu o hosts. O retorno do modo exclusivo de rede do SCM vale só para a rede. O comparador de produção externo exige referência anterior à instalação e mede os resíduos após remoção. Faltam a conferência enquanto instalado, um fluxo de reparo de administrador utilizável pelo dono do notebook e reparo validado de permissões e políticas.
- **A01.** Somente o candidato descartável foi exercitado. Recusou remoção ativa, removeu lista editada depois da sessão e aceitou reinstalação e segunda remoção. Sem resíduos nos itens medidos pelo comparador e pelo ensaio. O candidato exclui os arquivos conhecidos de lista e cache. Não apaga arquivos desconhecidos. Faltam reversão de cada instalação parcial e distribuição pessoal. O artefato remoto contém evidências, não um instalador aprovado.

### Última repetição do candidato com lista baixada

A [execução 50573666736](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50573666736) compilou e testou o instalador SHA-256 EA2FE61057050E37B1B67374817E3E0FF23C8D925C07056D51D5350AB01D029A. A lista externa passou pela conferência com 168.522 domínios. O PDF foi renderizado antes, durante e depois. Remoção ativa recusada. Houve reinstalação e nova remoção, sem resíduos nos itens medidos pelas duas comparações. A referência de produção inclui as configurações estáticas por GUID e família, servidores efetivos, hosts, proprietário, grupo, permissões, políticas, pastas, serviço, cadastro, pontes do piloto, atalhos, tarefa e firewall. Não mede todos os estados possíveis do Windows.

| Queda | Serviço em execução | Resolução útil confirmada |
|---|---:|---:|
| Primeira | 1.455 ms | 3.655 ms |
| Segunda | 1.469 ms | 3.425 ms |
| Terceira | Permaneceu parado até intervenção do teste | 5.316 ms |

Nas duas primeiras quedas houve conferência do mesmo prazo. Na terceira, a restauração independente excedeu cinco segundos. O ensaio tem limite de 25 s nessa etapa e por isso passou. A comparação não demonstra prazo universal nem cobre HTTPS ininterrupto.

## Rede e estudo

- **A03, M04.** Recusa inclusão e substituição conflitantes, filtra listas antigas, domínios ancestrais e redirecionamentos indevidos. O hosts recusa UTF-16 e bytes nulos. O PDF do Drive foi renderizado nas três fases no Edge preparado. Vídeo de aula autenticada, áudio, Docs, e-mail e PubMed continuam sem prova completa nesta versão.
- **A05, A10.** Uma consulta sem cache ao Drive precisa obter endereço útil antes de alterar a placa. Duas falhas sucessivas após operação normal provocam tentativa de restauração. O retorno é simulado. O [diagnóstico de transportes](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50572049946) registrou 36 sucessos, nenhuma falha e intervalo máximo de 1.918 ms. TCP 53 e 853 recusados, UDP nessas portas sem resposta, duas consultas HTTPS IPv4 ao DNS Google recusadas. Bing passou de moderado a estrito e voltou a moderado. As regras de 443 abrangem apenas quatro endereços do Google. Faltam tráfego IPv6, UDP 443, outros resolvedores e falha real conjunta dos provedores com monitoramento HTTPS contínuo. O encaminhamento usa Cloudflare. Não foi imposto bloqueio genérico de HTTPS nem política de navegador. Grupo VPN/proxy continua pendente.
- **A04, M01, M03.** [Permissões personalizadas DEV](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50572055223) voltaram ao estado de referência. W08 segue suspensa em produção. Há retentativas limitadas em conflitos de compartilhamento e leitura do pipe em blocos. A configuração do serviço continua compartilhada entre usuários locais autenticados. Não foi demonstrado isolamento por proprietário, carga prolongada ou queda física em cada gravação.

## Interface, aplicativos e extensão

- **A07, B01.** Avisos também fora da sessão, bloqueio de novo início por pendência conhecida e orientação para atualizar páginas de erro. O estado de extensão na janela do app é conservador. A opção local mostra a conexão recente no ícone do próprio navegador. Ainda é preciso verificar visualmente a transição e fechar o intervalo entre o fim do relógio e a primeira confirmação da limpeza.
- **C04.** Encerramento forçado restrito a Telegram.exe nos dois níveis. Um executável desconhecido recebe fechamento normal e aviso. Identificação por nome não autentica o fornecedor. Falta teste com editor real modificado e diálogo de salvamento.
- **A02, A09.** [Extensão local](ferramentas/local/LEIA-ME.md) separada para Chrome e Edge com autorização manual por perfil. A ponte só consulta o serviço de produção. Conferidos manifestos, validade dos scripts, perda de conexão simulada e recusa de origem ou comando inválido. Não foi registrado nada no notebook. Faltam teste do vínculo real, permissões opcionais, reabertura do perfil e remoção. Não equivale à distribuição sem modo de desenvolvedor. Firefox e Brave continuam pendentes.
- No [Chrome preparado](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50572072284), a mídia de controle ficou em 348 quadros durante a tentativa de retomada e houve HTTP 200 após 1,338 s da expiração. No [Edge preparado](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50572065414), 289 quadros, HTTP 200 após 2,461 s e falha na remoção com código 10. Na [repetição do Edge](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50572788280) com espera pela persistência do fim, 425 quadros estáveis, HTTP 200 após 730 ms e desinstalação comprovada até a etapa ausente, código 0. O [YouTube](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50572077295) exigiu login e apresentou zero quadros antes do bloqueio. Pausa inconclusiva.
- **A08.** [Primeira repetição](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50571153545) e [segunda repetição](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50571973590) falharam. A janela inicial do Instagram manteve um controle e nenhuma proteção detectada. O TikTok exibiu proteção durante a sessão, sem documento novo confirmado no retorno. Telegram fechou. Observação do DOM e reenvio às abas abertas não resolveram o caso. Não substituir essa geometria por janelas maximizadas. Minimização, restauração e interação funcional ainda precisam de prova.

## Opção local experimental

O pacote pessoal é separado do instalador de laboratório. O ZIP local gerado a partir de e226e1e contém dez arquivos. SHA-256 do ZIP desta compilação local EA06600C08CBDE60DF318E926A33816C75813C86CCE534B437CA4861D4B69B87. É um artefato local, não um release. A chave pública do manifesto fixa o identificador e não autentica a procedência dos arquivos. Não confundir o resumo do ZIP com o do instalador do runner.

Para reproduzir a montagem em diretório novo, no Windows com SDK .NET 10 e Node, use os comandos abaixo na raiz pública. Eles geram arquivos e testam a rejeição de mensagens inválidas, sem vincular navegadores ou iniciar o serviço.

```powershell
dotnet publish ferramentas/local/Foco.PonteLocal.csproj -c Release -p:Dev=false -p:DebugType=None -o ../FocoLocal
node ferramentas/local/gerar.cjs ../FocoLocal
node ferramentas/local/verificar.cjs ../FocoLocal
```

## Verificação

Em e226e1e, 579 testes do núcleo, 24 do app e 27 isolados do projeto de sistema passaram localmente. Zero ignorados nesses lotes. Excluídas as categorias Sistema, PoliticasExperimental, HostsFirefoxExperimental e DiagnosticoR4. Dez testes JavaScript passaram. O ensaio de sistema usa Windows descartável. Os dois jobs experimentais permanecem separados. A [primeira suíte](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50571150361) expôs um falso alerta de gravação da agenda, corrigido em 3cda263.

A [suíte integrada de 3cda263](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50571969778) aprovou 579 + 24 + 27 testes isolados, 1 DEV e 32/32 de sistema. A conferência anterior à limpeza de emergência não encontrou resíduos nos itens medidos. Os jobs de políticas experimentais e hosts com Firefox pré-aberto foram ignorados. O log do serviço registrou IOException na gravação da agenda às 03h10min31s UTC, logo antes da parada e reinicialização. Não há prova direta de persistência daquela gravação específica. O ajuste posterior de espera na remoção foi exercitado pelo diagnóstico do Edge, sem repetir os 32 nessa revisão do teste.

**Decisão.** Preservar a branch para revisão. A instalação pessoal ainda depende de recuperação integral acessível ao administrador, desinstalação e reversão da instalação parcial, validação de perfil local, decisão independente e autorização para o equipamento. Não usar o notebook para reproduzir as falhas.
