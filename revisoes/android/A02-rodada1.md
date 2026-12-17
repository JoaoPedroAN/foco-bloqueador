# A02 — VPN local de DNS — revisão, rodada 1

**Veredito: APROVADO** (com 4 pendências registradas em `android/PENDENCIAS-ANDROID.md`, nenhuma bloqueia o A02)

- Revisor: Claude Opus 5.5 (revisor fixo da frente Android)
- Ramo `android`, commits revisados: `88855d4` (testes), `61766a0` (código), `3bb9216`, `2fdc637`, `024669b`, `e263944`, `4e99072`, `a58f49f` (evidências e registros)
- Execução vermelha inicial: 50057724520 (`88855d4`). Execução verde de referência: 50070478866 (`4e99072`). Entre `4e99072` e `a58f49f` só mudaram `.md` e `evidencias/` (conferido com `git diff --stat 4e99072 a58f49f -- . ':!evidencias' ':!*.md'`, que veio vazio), como combinado no A00 r2.

## 1. Objetivo do PLANO contra o que foi entregue

| Pedido no PLANO (A02) | Entregue | Situação |
|---|---|---|
| Parser/montador de DNS puro, testado na JVM | `DnsPacote`, `PacoteIp` (IPv4+UDP com soma de verificação, pseudo-cabeçalho correto), `ResolvedorDns` (decide por pacote) | OK |
| `FocoVpnService` roteando só o IP do DNS virtual; repasse ao 1.1.1.3 | `addRoute(10.77.0.1/32)` + `addDnsServer(10.77.0.1)`; repasse por UDP com `protect()` a 1.1.1.3 (reserva 1.0.0.3) | OK |
| Permissão de VPN no teste via `appops` | `appops set ... ACTIVATE_VPN allow` no teste e no `prova-chrome.sh` | OK (ver pendência P1) |
| Teste `Vpn_InstagramNaoResolve_GoogleResolve` com `InetAddress.getByName` | `VpnBloqueiaInstagramTeste.vpn_InstagramNaoResolve_GoogleResolve`: sem sessão resolve; com sessão `instagram.com` e `www.instagram.com` não resolvem, `google.com` e `example.com` resolvem; depois do fim volta a resolver | OK, prova o objetivo inteiro (inclusive "ao fim, a VPN desliga") |
| Evidência 03: Chrome com erro em instagram.com e notificação "Sessão até HH:MM" | 03 = Chrome com `DNS_PROBE_FINISHED_NXDOMAIN` e o ícone de VPN (chave) na barra; 03b-dumpsys mostra a notificação "Sessão até 14:20" | OK com ressalva (ver seção 4) |

Regras gerais: não existe comando de parar (o serviço só desliga quando `bloqueioAtivo` fica falso; `ControleSessao` não tem operação de encerrar). Fora de sessão a VPN não abre: `executar` retorna antes de `abrirVpn()` se não houver bloqueio, e um `START_STICKY` sem sessão gravada termina sozinho. Isso atende R1/R5 e o item 5 do meu roteiro: nada prende o celular fora da sessão. O único caso sem sessão válida é o `sessao.json` ilegível, que segura o bloqueio por no máximo 12 h.

## 2. Teste antes do código

- `88855d4` traz só os 4 arquivos de teste. A execução 50057724520 falha na compilação dos testes JVM ("Unresolved reference" para `ControleSessao`, `RelogioRedeHttp`, `PacoteIp` etc.), e o print 01 mostra essa saída. O instrumentado também não compilaria sem `FocoVpnService`. É a mesma forma de "vermelho" aceita no A01.
- Dois testes mudaram depois do código. Conferi os dois, e nenhum foi enfraquecido:
  - `3bb9216`: o teste esperava que `DnsPacote.analisar` lesse uma **resposta**. O código, de propósito, só aceita **consultas**, e isso está certo, porque a VPN só deve tratar perguntas. O teste agora confere que a resposta é recusada (asserção nova) e ainda verifica a pergunta repetida dentro da resposta. A cobertura ficou maior, não menor. Vermelho correspondente: 50058384959 (NPE na linha 64).
  - `2fdc637`: o teste da lista dev só roda no sabor dev (`Assume`), porque o APK prod deixou de levar `padrao-dev.json` (decisão 23). Para compensar, o CI confere com `unzip -l` que o arquivo está só no APK dev. Vermelho correspondente: 50059057919.

## 3. Execuções do Actions

| Run | Commit | Resultado | O que mostra |
|---|---|---|---|
| 50057724520 | `88855d4` | vermelho (unitários; emulador pulado) | testes sem código |
| 50058384959 | `61766a0` | vermelho | 1 teste JVM errado (corrigido em `3bb9216`) |
| 50059057919 | `3bb9216` | vermelho | lista dev no sabor prod (corrigido em `2fdc637`) |
| 50059675338, 50062925817 | `2fdc637`, `024669b` | verdes | |
| 50067021510 | `e263944` | vermelho (1 instrumentado) | falha intermitente (seção 5) |
| **50070478866** | `4e99072` | **verde** | JVM 304 (303 passaram, 1 ignorado de propósito), instrumentados 2/2 |

Baixei os artefatos de 50070478866 e comparei byte a byte com `evidencias/A02/` e `evidencias/A02/runner/`. Os logs, os `.txt` e os 5 PNGs são idênticos.

## 4. Prints (abri cada um)

- **01-teste-falhando.png**: saída do run 50057724520 com os "Unresolved reference" e `BUILD FAILED`. Confere.
- **02-teste-passando.png**: resumo do run 50070478866: 304 JVM / 2 instrumentados, 0 falhas. Confere com `unitarios-resumo.txt` e `instrumentados-resumo.txt`.
- **03a-antes-da-sessao.png** (2:19): Chrome abre instagram.com normalmente, sem ícone de VPN. Confere.
- **03-recurso-funcionando.png** (2:20): Chrome em instagram.com com "This site can't be reached / DNS_PROBE_FINISHED_NXDOMAIN"; ícone de chave (VPN ativa) na barra. Confere.
- **03c-site-livre-abre.png** (2:20): example.com abre com a VPN ativa (chave na barra). Confere: o resto da internet funciona.
- **03b-notificacao.png** (2:20): a cortina abriu e mostra a chave da VPN, mas **a notificação não aparece na imagem**: só os blocos de Configurações rápidas e uma área borrada. A prova da notificação está em `03b-notificacao-dumpsys.txt`, da mesma execução: `pkg=br.foco.bloqueador.dev`, canal `foco_sessao`, flags `ONGOING_EVENT|NO_CLEAR|FOREGROUND_SERVICE`, texto **"Sessão até 14:20"**. Esse registro do sistema prova mais do que uma foto, por isso aceito. Ainda assim, a imagem não mostra o que o nome promete (pendência P4).
- **03d-depois-do-fim.png** (2:21): instagram.com volta a abrir, sem a chave na barra (VPN desligada). Confere. O `logcat-foco.txt` registra início às 14:19:39 e "sessão terminou: desligando a VPN" às 14:20:40.

## 5. Falha intermitente do run 50067021510

- A mensagem da falha se perdeu: o resumo daquela versão não imprimia detalhes, e o artefato não traz os XML. Por isso não dá para afirmar a causa. O que os tempos mostram:
  - na falha, a tarefa `connectedDevDebugAndroidTest` inteira levou **14 s** (13:55:26 → 13:55:40), incluindo a instalação dos dois APKs;
  - nas execuções verdes, a mesma tarefa leva ~88–92 s, porque o teste espera a sessão de 1 min acabar.
- Logo, o teste caiu **nos primeiros segundos**, antes de qualquer espera de 40 s. Nesse trecho só há três asserções:
  1. `assertNull(VpnService.prepare(ctx))`;
  2. `resolve("instagram.com")` **sem** sessão;
  3. no máximo, a primeira resolução de `www.instagram.com`/`google.com`. O `google.com` pode falhar em ~6 s se o repasse a 1.1.1.3 e 1.0.0.3 perder dois pacotes seguidos.
- Suspeita principal: o teste, não o app. `uiAutomation.executeShellCommand(...)` devolve um descritor e **roda o comando de forma assíncrona**; o teste chama `.close()` sem ler a saída e confere `VpnService.prepare` logo em seguida. Se o `appops set` ainda não tiver terminado, `prepare` devolve o pedido de consentimento e a primeira asserção falha na hora, o que bate com os 14 s.
- Suspeita secundária: o teste depende de DNS real da internet (o "sem sessão, instagram.com resolve" usa a rede do runner).
- Conclusão: instabilidade do **teste**, muito provavelmente. Não há sinal de defeito do bloqueio: nas 3 execuções verdes do emulador o comportamento foi idêntico, e a prova independente pelo Chrome (outro processo, outro caminho) confirma. A correção é barata e entra como pendência P1 para o A03, que vai ativar a Acessibilidade pelo mesmo `executeShellCommand` e herdaria a mesma corrida.

## 6. Limites conhecidos: algum é burla fácil demais para aceitar agora?

| Limite | Facilidade | Quem cobre | Aceito no A02? |
|---|---|---|---|
| DoH dentro do navegador (Chrome > Privacidade > "Usar DNS seguro" com provedor próprio) | **Fácil** (~5 toques, dentro do Chrome, fora das Configurações do Android) | A04 (Acessibilidade lê a barra de endereço e mostra a tela de bloqueio, independente do DNS) e A03 (navegadores com VPN embutida entram na lista de apps). O PLANO 3.2 já declara esse furo | Sim. A VPN de DNS é uma camada; o PLANO não promete que ela sozinha vença o DoH. **Até o A04 ficar pronto, o Android ainda não está pronto para uso real**, e isso já vale pela ordem de entrega |
| "DNS particular" do Android em modo "nome do provedor" | Fácil, mas pelas Configurações do Android | A05 bloqueia a tela "DNS particular" durante a sessão (PLANO 3.2) | Sim, com teste pedido (pendência P2): conferir no emulador se, com `private_dns_mode=hostname` já ligado **antes** da sessão, a VPN continua bloqueando. Se não continuar, o bloqueio da tela no A05 não basta, e o A06 precisa mandar desligar isso no passo a passo |
| IPv6 | Difícil para o usuário comum | — | Sim. O túnel só tem IPv4, mas o único servidor DNS anunciado é o IPv4 virtual, então o sistema pergunta tudo (inclusive AAAA) para ele. Só escapa um app com DNS IPv6 fixo no código, que é o mesmo caso de "app com DNS próprio" (coberto pelo bloqueio de apps no A03). Risco de funcionamento, não de burla: em rede só IPv6 sem 464XLAT o repasse a 1.1.1.3 falha e **toda** a internet fica sem DNS durante a sessão (sugestão S2, conferir no A07) |
| DNS por TCP | Não é burla | — | Sim. Consulta por TCP a domínio **bloqueado** fica sem resposta, ou seja, continua bloqueada. Domínio livre com resposta truncada (raro) falha, o que é limite de funcionamento, não furo |
| Apps com DNS próprio ou DoH embutido | Depende do app | A03 (bloqueio por app) | Sim, como o PLANO prevê |

Nenhum dos limites é uma burla fácil que o PLANO mande fechar **no A02**. Os fáceis (DoH do navegador, DNS particular) têm camada própria e já planejada (A04, A05).

## 7. As 3 pendências do A01

1. **Gravar o estado com frequência**: cumprida. `ControleSessao.tick()` grava a cada 1 min, e `gravarAgora()` roda em `onDestroy`, `onTaskRemoved`, `onRevoke` e no fim. Testes: `gravaOEstadoACadaUmMinutoNaoAntes`, `onDestroyGravaAgoraSemEsperarUmMinuto` e, o mais importante, `reiniciarSemInternetDepoisDeGravacoesNaoTrazASessaoInteiraDeVolta` (sessão de 30 min, 20 min corridos, reinício sem internet: sobram ~10 min, nunca ~30).
2. **`sessao.json` ilegível**: cumprida na parte do arquivo. Fica bloqueado até `lastModified + 12 h`, com log, sem virar "sem sessão" e recusando iniciar outra sessão. Teste `sessaoJsonIlegivelBloqueiaNoMaximo12HorasDepoisDaUltimaGravacao` confere que o bloqueio vale 1 h depois da gravação, com fim em +12 h, e cai em 12 h + 1 s. O resto, que depende do aparelho (boot), fica com o A05, como o construtor registrou.
3. **Hora da internet real + `ressincronizar`**: cumprida. `RelogioRedeHttp` existe e o `tick` pede a hora a cada 30 s enquanto a sessão está provisória ou foi iniciada sem rede, chamando `ressincronizar` quando ela chega. Testes `sessaoProvisoriaSeRessincronizaQuandoARedeAparece` (e a rede nunca alonga) e `sessaoIniciadaSemRedeRefazOFimQuandoARedeAparece`. O logcat do emulador mostra isso funcionando de verdade: "sessão iniciada sem rede: fim refeito com a hora da internet" 1,2 s depois do início.

## 8. `RelogioRedeHttp`

Comparei com `windows/Foco.Servico/RelogioRedeHttp.cs`. O porte é fiel:
- mesmos 3 sites (microsoft, cloudflare, google) por `HEAD`;
- consultas em paralelo com espera máxima de 8 s;
- ≥ 2 respostas, todas dentro de 5 min entre a menor e a maior, senão descarta;
- mediana `horas[size/2]` e cache de 1 h que anda com o relógio monotônico;
- `obterHoraUtc()` só lê o cache e nunca bloqueia.

Os 7 testes JVM cobrem: sem hora antes de consultar, mediana, 2 fontes bastando, 1 fonte não valendo, discordância > 5 min, cache que anda com o monotônico e expira em 1 h, e fonte travada que não impede as outras. As fontes falsas são injetadas, então os testes não dependem da internet. Sem redirecionamento (`instanceFollowRedirects=false`), basta o `Date` da primeira resposta. Correto.

Observação sem efeito prático: depois de 1 h sem nova consulta, `obterHoraUtc` volta a `null` e só é consultado de novo quando a sessão está provisória. Hoje o `ControleSessao` só usa essa hora no caso do arquivo ilegível, que cai para a hora do sistema. Idêntico ao Windows.

## 9. Decisões 18 a 25

| # | Avaliação |
|---|---|
| 18 | Só o DNS virtual no túnel. **Aceita**: é exatamente o que o PLANO pede ("roteando só o IP do DNS virtual") e evita que a VPN derrube a internet inteira |
| 19 | NXDOMAIN imediato + 1.1.1.3/1.0.0.3 com `protect()`. **Aceita**: igual à ideia do Windows; o `protect` evita o laço do repasse voltar ao túnel |
| 20 | Serviço em primeiro plano `specialUse` + `START_STICKY`. **Aceita**: exigência do Android 14+; o subtipo declarado no manifesto explica o uso. Atenção para a A07: a Play Store pede justificativa de `specialUse`, mas o app é instalado por APK, então não afeta |
| 21 | Pendências 1 e 3 do A01 resolvidas no A02. **Aceita**, conferido acima |
| 22 | Pendência 2 no `ControleSessao`; o resto, que depende do aparelho, fica no A05. **Aceita** |
| 23 | `padrao-dev.json` fora do APK prod, com prova no CI. **Aceita**: o passo do workflow falha se o prod levar a lista ou se o dev não levar |
| 24 | Extras de adb só no sabor dev. **Aceita**: `MainActivity` é exportada (lançador), mas `tratarPedidoDeDesenvolvimento` sai na primeira linha se `!BuildConfig.EH_DEV`; no prod, nenhum app de terceiros consegue iniciar uma sessão por intent |
| 25 | `ContagemDeCasosTeste` (29/7/7/34/26). **Aceita**. Aparece como `arquivosCompartilhadosTemOsCasosEsperados` em `ControleSessaoTeste.kt`, o que atende à sugestão do A01 |

## 10. Segurança

- Permissões novas: `INTERNET`, `FOREGROUND_SERVICE`, `FOREGROUND_SERVICE_SPECIAL_USE`, `POST_NOTIFICATIONS`, todas necessárias para VPN + notificação fixa. Não há permissão sobrando.
- `FocoVpnService` tem `exported="false"` + `BIND_VPN_SERVICE`: outro app não consegue iniciar, parar nem se ligar ao serviço. O sistema consegue, porque roda como `system`. A "VPN sempre ativa" do A05 deve ser testada com essa configuração.
- O repasse de DNS sai só para 1.1.1.3/1.0.0.3, e a hora vem dos 3 sites conhecidos. Nenhum dado do usuário sai do aparelho além das próprias consultas DNS, que já iriam para algum DNS.
- Nenhuma senha, chave ou token no diff (busquei por password/senha/token/api key/secret).
- Arquivos alterados em relação ao último commit revisado (`4c7b707`): só `android/`, `evidencias/A02/` e `.github/workflows/android.yml`.
- Nada prende o celular fora da sessão (seção 1). O `adb root` e o `hide_error_dialogs` do `prova-chrome.sh` só rodam no emulador do Actions.

## 11. Código: pontos conferidos e um defeito de borda

- `PacoteIp.lerUdp` recusa fragmentos, cabeçalho curto, protocolo diferente de UDP e comprimento UDP incoerente. `montarUdp` calcula as somas IP e UDP certas (o teste confere a soma).
- `DnsPacote.analisar` recusa respostas, mais de 1 pergunta, ponteiros de compressão na pergunta e nome com mais de 255 bytes. O nome sai em minúsculas.
- `respostaNaoExiste`:
  - copia o id, o opcode e o RD;
  - liga QR, RA e o RCODE 3;
  - zera as contagens de resposta, autoridade e adicionais e descarta o EDNS.
- `ControleSessao` usa uma trava única. O laço do túnel chama `lista()` e o laço principal chama `tick()`, os dois sob a mesma trava. `lista.json` é relido quando muda, então "adicionar vale na hora" na VPN.
- **Defeito de borda (pendência P3, para o A06):**
  - Com o serviço já rodando, um segundo pedido de iniciar é posto no executor `principal`. Esse executor tem uma thread só, que está presa no laço `while (rodando && c.bloqueioAtivo)` até a sessão acabar.
  - Resultado: o pedido não é respondido durante a sessão (deveria ser recusado na hora com "ja_ativa").
  - Quando a sessão acaba, há uma janela curta entre `encerrar()` e o `shutdownNow()` do `onDestroy` em que o pedido atrasado pode rodar e **gravar uma sessão nova sem a VPN ligada**. O próximo `START_STICKY` ou a abertura do app restauraria essa sessão.
  - Hoje só o sabor dev, via adb, chega a esse caminho. Por isso não bloqueia o A02, mas o A06 (botão de iniciar) precisa responder o pedido fora desse executor e religar a VPN se a sessão nova for aceita.

## Pendências registradas (não bloqueiam o A02)

- **P1 (A02 → A03)**: no teste instrumentado, esperar o comando de shell terminar antes de seguir. Hoje `executeShellCommand(...).close()` não espera o comando acabar. Exemplo: `ParcelFileDescriptor.AutoCloseInputStream(ua.executeShellCommand(cmd)).use { it.readBytes() }`. Vale para `appops`, `pm grant` e para o `settings put secure enabled_accessibility_services` do A03. Verificável: grep sem `executeShellCommand(...).close()` nos testes.
- **P2 (A02 → A05)**: teste no emulador com `settings put global private_dns_mode hostname` + `private_dns_specifier dns.google` ligados **antes** da sessão. Conferir se `instagram.com` continua sem resolver. Se resolver, registrar e levar ao passo a passo do A06 (desligar "DNS particular" antes de usar).
- **P3 (A02 → A06)**: pedido de iniciar com o serviço já rodando deve ser respondido na hora (recusado com "ja_ativa" durante a sessão). Não pode ficar na fila do executor do laço, nem rodar depois do fim sem religar a VPN (seção 11).
- **P4 (A02 → A03)**: no próximo print de notificação, ela precisa aparecer na imagem. Hoje o `03b-notificacao.png` mostra a cortina sem a notificação; a prova veio do `dumpsys`. Sugestão: `sleep` maior depois de `expand-notifications`, ou `cmd statusbar expand-notifications` seguido de um gesto para baixo.

## Sugestões (não bloqueiam)

- **S1**: a sessão sempre começa "sem rede", porque a hora da internet é buscada em paralelo e chega ~1 s depois (logcat). Funciona: o fim é refeito. Esperar até ~3 s pela primeira consulta antes de `iniciar` evitaria esse caminho na maioria dos casos e deixaria o log mais claro.
- **S2**: acrescentar repasse IPv6 (2606:4700:4700::1113/::1003) para redes só IPv6 sem 464XLAT. Conferir no celular real (A07) se as consultas resolvem em dados móveis.
- **S3**: a notificação mostra "Sessão até 14:20" para um fim às 14:20:39 (o horário é truncado em HH:mm). Igual ao Windows? Se o Windows arredonda para cima, alinhar.
- **S4**: se 1.1.1.3 e 1.0.0.3 ficarem inacessíveis (rede que bloqueia esses IPs), toda a internet fica sem DNS durante a sessão. Ela volta no fim, então não prende fora da sessão. Avaliar cair para o DNS da própria rede, mantendo a lista local, com registro no log.
