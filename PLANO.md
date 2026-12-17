# Plano do projeto — Foco Bloqueador

> Versão 1 do plano, escrita em 16/12/2026 pelo Opus 5.5 (sessão de planejamento).
> Este arquivo é a **fonte de verdade** do que construir. Mudanças de regra de negócio só com o ok do responsável.
> Quem constrói: Sonnet 5.5. Quem revisa: uma sessão separada do Opus 5.5.

---

## 1. Objetivo e regras de negócio já decididas

**Objetivo:** dois apps, um para o notebook (Windows 11 Home) e outro para o celular (Android), que bloqueiam Instagram, YouTube, sites pornográficos e redes sociais durante uma **sessão de estudo** cuja duração o próprio usuário escolhe.

Regras (decididas pelo usuário; não mudam sem perguntar):

| # | Regra |
|---|---|
| R1 | O usuário escolhe a duração e inicia a sessão. |
| R2 | Depois de iniciada, a sessão **não tem botão de parar**. Só termina quando o tempo acaba. Burlar deve exigir "medidas extremas". |
| R3 | A lista de bloqueios é editável pelo usuário fora da sessão. **Durante uma sessão ativa só é possível adicionar** itens (deixa mais rígido; aplicado na hora); remover ou desligar itens é recusado. (Ajuste confirmado em 16/12/2026, resposta Q4.) |
| R4 | Fora da sessão, o computador e o celular funcionam normalmente, sem nenhum bloqueio. |
| R5 | Bloqueios iniciais: Instagram, YouTube, sites pornográficos e redes sociais em geral (lista na seção 5). |
| R6 | **Horários agendados** (pedido do usuário em 16/12/2026): além das sessões manuais, o usuário cadastra bloqueios recorrentes (ex.: "todo dia, 22h00–06h00", "seg–sex, 13h–15h"). Durante um horário agendado vale a mesma trava da sessão (sem parar). |

Regras que eu (Opus) propus e que o **usuário confirmou em 16/12/2026** (P1–P4):

| # | Padrão proposto | Motivo |
|---|---|---|
| P1 | Duração mínima 5 min, máxima 12 h por sessão (**confirmado pelo usuário em 16/12/2026**). | Evita travar o notebook por dias por erro de digitação (ex.: 120 horas em vez de 120 minutos). |
| P2 | O fim da sessão é um horário absoluto ("termina às 18h40"). Desligar o aparelho não pausa nem encerra a sessão; ao ligar de novo, se ainda não deu a hora, o bloqueio volta. | É o que o usuário espera de "tempo de estudo"; não dá para "esperar desligado" e voltar com o bloqueio pausado. |
| P3 | Adiantar o relógio do sistema não encerra a sessão (ver 3.4). | Senão o burlar mais fácil seria mudar a hora. |
| P4 | Antes de iniciar, o app mostra uma confirmação clara: "Não será possível parar até HH:MM. Confirmar?". | Evita sessões iniciadas por engano, já que não há volta. |

Regras dos horários agendados (R6), propostas pelo Opus e **confirmadas pelo usuário em 16/12/2026** (inclusive a espera de 24 h do H3):

| # | Regra | Motivo |
|---|---|---|
| H1 | Cada horário tem: dias da semana, hora de início, hora de fim (pode passar da meia-noite, ex.: 22h–06h), liga/desliga. Duração de cada janela: 5 min a 12 h (mesmo limite de P1). | Cobre "antes de dormir" e blocos de estudo fixos. |
| H2 | Mudanças que **apertam** (criar horário, aumentar janela, ligar, incluir dia) valem na hora. | Só deixam mais rígido, como Q4. |
| H3 | Mudanças que **afrouxam** (apagar, encurtar, desligar, tirar dia) são **recusadas durante uma janela ativa** e, fora dela, **só passam a valer 24 h depois** (aparece "Vale a partir de dd/mm HH:MM"; dá para cancelar a mudança pendente). | Sem isso, às 21h55 bastaria apagar o horário das 22h — a trava viraria enfeite. |
| H4 | Sessão manual e horário agendado se somam: bloqueia enquanto qualquer um estiver ativo. Se uma sessão manual for iniciada dentro de uma janela, o fim é o mais tardio dos dois. | Nenhum encurta o outro. |
| H5 | A lista de bloqueio é a mesma das sessões. | Simples; listas separadas por horário ficam para depois, se o usuário pedir. |
| H6 | Hora avaliada no fuso do aparelho, com a mesma proteção de relógio de 3.4: se houver internet e a hora do sistema divergir mais de 5 min da hora da rede, vale a hora da rede. | Atrasar o relógio para "sair" da janela não funciona com internet; sem internet, não há site para abrir (só apps — limite honesto). |

---

## 2. Arquitetura recomendada

### 2.1 Windows 11 (notebook)

**Tecnologia:** C# com .NET 10 (versão de suporte longo, LTS), em três peças:

| Peça | O que é | Roda como |
|---|---|---|
| `Foco.Nucleo` | Biblioteca com as regras puras: sessão, tempo, lista, montagem do arquivo hosts. Não toca no sistema, por isso é 100% testável. | — |
| `Foco.Servico` | **Serviço do Windows** (programa que roda em segundo plano, sem janela, iniciado pelo próprio Windows) executando como **SYSTEM** (a conta mais poderosa do Windows, acima do administrador). Aplica e mantém os bloqueios. | SYSTEM, início automático |
| `Foco.App` | Janela + ícone na bandeja (WPF, a biblioteca de janelas oficial do .NET). Escolhe a duração, mostra a contagem regressiva, edita a lista (durante a sessão, só adicionar). | Usuário comum |

As duas últimas conversam por **named pipe** (um "cano" de comunicação local entre programas, sem rede). O serviço só aceita estes pedidos: `status`, `iniciar-sessao`, `ler-lista`, `adicionar-a-lista` (aceito sempre), `salvar-lista` (substitui a lista inteira; recusado se houver sessão ativa). **Não existe comando de parar** na versão de produção; ele nem é compilado.

**Como bloqueia sites (em camadas, porque cada uma sozinha tem furos):**

1. **Arquivo hosts** (`C:\Windows\System32\drivers\etc\hosts`): o "catálogo telefônico" local do Windows. Apontamos `instagram.com` para `0.0.0.0`, e o site não abre em nenhum navegador. Simples e entra no MVP (versão mínima).
2. **Políticas de navegador** (configurações que empresas usam para controlar navegadores, gravadas no registro do Windows): desligam o "DNS seguro" (DoH, que faria o navegador ignorar o hosts em alguns casos) e adicionam a lista em `URLBlocklist` no Chrome, Edge, Brave e Firefox. Vale também para abas já abertas.
3. **Filtro DNS local** (fase posterior): o serviço vira o "catálogo telefônico" da máquina (escuta em `127.0.0.1:53`), bloqueia a lista e repassa o resto ao **Cloudflare for Families** (`1.1.1.3`), que já bloqueia sites adultos por categoria. Regras de **firewall** (o porteiro de rede do Windows) impedem consultas DNS a outros servidores durante a sessão. É o que resolve a categoria "pornografia" sem um hosts gigante.

**Como bloqueia apps:** o serviço verifica os processos a cada 1–2 s e encerra os que estão na lista (ex.: app do Instagram da Microsoft Store, TikTok), mostrando um aviso.

**Por que essa escolha:**
- C#/.NET é a linguagem "nativa" do Windows para serviços, registro, permissões (ACL) e firewall; gera um executável sem precisar instalar nada a mais no notebook; tenho alta familiaridade e há ferramenta de teste madura (xUnit).
- Separar núcleo puro + serviço + interface permite testar quase tudo sem mexer no sistema.

**Alternativas descartadas:**

| Alternativa | Por que não |
|---|---|
| Só extensão de navegador | Desinstalável em 2 cliques; não cobre outros navegadores nem apps. |
| Script PowerShell agendado | Fácil de matar e editar; sem interface; difícil de testar bem. |
| Electron / Python | Pesado (Electron) ou exige instalar runtime (Python); serviço SYSTEM fica mais frágil. |
| Driver de rede próprio (WFP callout) | Muito poder e muito risco: um erro trava a rede ou dá tela azul; precisa assinatura de driver. Exagero para o objetivo. |
| Proxy HTTP/HTTPS com inspeção | Exige instalar certificado raiz e quebrar HTTPS — risco de segurança desnecessário. |

### 2.2 Android (celular)

**Tecnologia:** Kotlin + Jetpack Compose (linguagem e biblioteca de telas oficiais do Android), um app só, instalado por APK (fora da Play Store, porque a Play restringe o uso de Acessibilidade).

| Componente | O que faz |
|---|---|
| `SessaoRepositorio` (núcleo) | Mesmas regras de sessão e lista do Windows. Testes JVM rápidos. |
| **VpnService local de DNS** | Uma "VPN" que não sai do celular: só captura as consultas DNS, responde "não existe" para domínios bloqueados e repassa o resto ao Cloudflare for Families (`1.1.1.3`). Bloqueia sites em todos os navegadores e apps. |
| **AccessibilityService** | Serviço de acessibilidade (feito para leitores de tela; enxerga qual app/tela está aberta). Usamos para: (a) fechar apps bloqueados e mostrar a tela "Em sessão até HH:MM"; (b) ler a barra de endereço do Chrome e de outros navegadores conhecidos; (c) bloquear telas de Configurações que desligariam o bloqueio. |
| **Device Admin** | "Administrador do dispositivo": enquanto ativo, o app não pode ser desinstalado. Para desativar é preciso entrar numa tela de Configurações, que a Acessibilidade bloqueia durante a sessão. |
| Serviço em primeiro plano + `BOOT_COMPLETED` | Notificação fixa "Sessão até HH:MM" e religar tudo ao reiniciar o celular. |

**Por que essa escolha:** é a combinação que apps conhecidos de bloqueio usam sem precisar de root nem de apagar o celular; Kotlin é a linguagem oficial e tem testes instrumentados (rodam no emulador) bem estabelecidos.

**Alternativas descartadas:**

| Alternativa | Por que não |
|---|---|
| **Device Owner** (modo "celular corporativo") | É o mais forte (bloqueia modo de segurança, desinstalação e Configurações de verdade), mas exige **celular sem nenhuma conta Google** na hora de ativar — na prática, apagar o celular ou remover todas as contas. Fica como **"modo forte" opcional** (pergunta em aberto). |
| Só DNS privado (Configurações > DNS particular = family.cloudflare-dns.com) | Bom complemento manual, mas o usuário desliga em 3 toques; não bloqueia apps. |
| Flutter / React Native | Acessibilidade, VPN e Device Admin são APIs nativas; um intermediário só adiciona camada e risco. |
| Bem-estar digital do próprio Android | Sem trava: dá para estender o tempo com um toque. |

### 2.3 Especificação compartilhada

As regras de sessão e lista ficam descritas uma vez em `especificacao/casos-sessao.json` (casos de teste: entrada → saída esperada). Os testes do Windows (xUnit) e do Android (JUnit) leem o **mesmo arquivo**, garantindo que os dois apps sigam as mesmas regras.

---

## 3. Estratégia "travado até o fim" e limites honestos

> Nenhum software comum consegue ser impossível de burlar por quem é dono e administrador do aparelho. A meta realista é: **burlar exige mais esforço e tempo do que a vontade passageira de abrir o Instagram**, e não existe atalho de poucos cliques.

### 3.1 Windows — camadas de trava

| Camada | Como | Fase |
|---|---|---|
| Sem comando de parar | O serviço não tem a função; a interface não tem o botão. | MVP |
| Serviço SYSTEM com recuperação | Configurado para reiniciar sozinho em 1 s se for encerrado (`sc failure ... restart`). | MVP |
| Sobrevive a reinício | Início automático; o estado da sessão fica em `C:\ProgramData\FocoBloqueador\sessao.json` gravável só pelo SYSTEM. Ao ligar, se ainda não deu a hora, reaplica tudo. | MVP |
| Reaplica se mexerem | A cada 5 s, o serviço confere hosts, políticas e firewall e restaura o que foi alterado. | Endurecimento |
| Serviço protegido | Permissões do serviço negam "parar" e "apagar" a administradores e usuários (só SYSTEM). `taskkill` em processo SYSTEM é negado para admin comum. | Endurecimento |
| Arquivo hosts protegido | Durante a sessão, ACL do hosts só permite escrita ao SYSTEM. | Endurecimento |
| Vigia mútuo | Tarefa agendada (SYSTEM, a cada minuto e no logon) reinstala/religa o serviço se ele sumir. | Endurecimento |
| Modo de segurança | Serviço registrado em `SafeBoot\Network` para rodar também no Modo de Segurança com rede. | Endurecimento |
| DNS alternativo | Firewall bloqueia DNS (53) e DNS-sobre-TLS (853) para servidores que não sejam o filtro local; políticas desligam DoH dos navegadores. | Filtro DNS |
| Relógio | Tempo contado com relógio monotônico (que não muda quando alguém altera a hora) enquanto ligado; ao ligar, compara com a hora da internet (cabeçalho `Date` de 3 sites) quando houver rede; sem rede, nunca encerra antes do previsto. | Motor de sessão |
| Desinstalação | O desinstalador recusa durante sessão ativa. | Instalador |

**O que o usuário ainda consegue burlar (honesto):**
- **Com conhecimento técnico de administrador:** tomar posse do serviço/arquivos e mudar permissões, editar o registro em modo offline, usar ferramentas de terceiros que rodam como SYSTEM. Leva dezenas de minutos e pesquisa — "medida extrema".
- **Iniciar por pendrive com outro sistema** (Linux) e editar o hosts / apagar o serviço. Extremo.
- **Restaurar ou reinstalar o Windows.** Extremo.
- **Outro aparelho** (celular sem o app, outro computador). Fora do alcance do app.
- **VPN comercial ou navegador com VPN/proxy embutido** (ex.: Opera): contornam hosts e DNS. Mitigação: incluir esses apps na lista de apps bloqueados e os domínios de VPNs conhecidas na lista; não é perfeito.
- **Sites espelho/novos** não listados. Mitigação: categoria via Cloudflare for Families para pornografia; lista editável para o resto.

**Endurecimento opcional (decisão do usuário):** usar no dia a dia uma conta **padrão** do Windows (não administradora), deixando a senha de administrador com outra pessoa ou anotada num lugar inconveniente. Isso fecha quase todos os burlas técnicos acima, mas muda o uso do notebook.

### 3.2 Android — camadas de trava

| Camada | Como |
|---|---|
| Sem botão de parar | Idem Windows. |
| Desinstalação bloqueada | Device Admin ativo impede desinstalar. |
| Configurações bloqueadas durante a sessão | A Acessibilidade detecta e fecha (volta à tela inicial): informações do app Foco, Acessibilidade, Administradores do dispositivo, VPN, DNS particular, Opções do desenvolvedor, Data e hora, Redefinição de fábrica, "Forçar parada". |
| Sobrevive a reinício | `BOOT_COMPLETED` religa VPN e serviço; estado salvo em armazenamento privado do app. |
| Não ser morto pelo sistema | Serviço em primeiro plano + pedido de "ignorar otimização de bateria" (sem isso, alguns fabricantes, como Samsung e Xiaomi, matam o app). |
| VPN sempre ativa (manual, recomendado) | Guiar o usuário a ligar "VPN sempre ativa" + "Bloquear conexões sem VPN" para o Foco (o app não pode fazer isso sozinho sem Device Owner). |
| Relógio | Mesmo princípio do Windows (`SystemClock.elapsedRealtime` + hora da rede). |

**O que o usuário ainda consegue burlar (honesto):**
- **Modo de segurança** (segurar desligar → "reiniciar no modo de segurança"): desativa todos os apps de terceiros, incluindo o Foco. **É o maior furo sem Device Owner.** Dentro dele dá para desativar o Device Admin e desinstalar. Mitigação parcial: ao voltar do modo seguro, o app reaplica o bloqueio se a sessão ainda estiver valendo (não dá para impedir que entre).
- **ADB a partir de um computador** (`adb shell`): pode desativar a Acessibilidade e a VPN. Mitigação: bloquear "Opções do desenvolvedor" durante a sessão e recomendar desligar a depuração USB após instalar.
- **Redefinição de fábrica** (pelo menu de recuperação com botões físicos). Extremo.
- **Dados móveis de outro chip, outro aparelho.** Fora do alcance.
- **Navegador não reconhecido + DNS embutido próprio**: a VPN DNS cobre a maioria; navegadores com VPN embutida entram na lista de apps bloqueados.
- **Fabricantes com Configurações muito diferentes** (Samsung One UI, Xiaomi HyperOS): os nomes das telas mudam; a detecção da Acessibilidade precisa ser testada no celular real (A07). O celular do usuário é **Samsung com One UI 9** (resposta Q6): a A05 já deve prever as telas da Samsung, como "Manutenção do aparelho" e "Pasta Segura".

**Modo forte opcional (Device Owner):** bloqueia modo de segurança (`DISALLOW_SAFE_BOOT`), redefinição de fábrica, desinstalação e Configurações de forma nativa. Exige ativar via `adb shell dpm set-device-owner` com o celular **sem contas** — decisão do usuário.

### 3.3 Modo de desenvolvimento (dev) — sempre destravável

Todo código de trava tem uma versão "dev", escolhida na compilação (`#if DEV` no C#; *build flavor* `dev` no Android):

| Item | Produção | Dev |
|---|---|---|
| Nome do serviço / pacote | `FocoServico` / `br.foco.bloqueador` | `FocoServicoDev` / `br.foco.bloqueador.dev` |
| Pasta de dados | `C:\ProgramData\FocoBloqueador` | `C:\ProgramData\FocoBloqueadorDev` |
| Duração mínima / máxima | 5 min / 12 h | 1 min / 5 min |
| Comando `destravar-dev` | não existe | existe (exige arquivo-chave local `dev.chave`) |
| Lista padrão | real | domínios de teste (`bloqueio-teste.foco.local`, `exemplo-bloqueado.foco.local`) |
| Marcadores no hosts / firewall | `# FOCO-INICIO` / grupo `FocoBloqueador` | `# FOCO-DEV-INICIO` / grupo `FocoBloqueadorDev` |

Os dois podem coexistir sem um afetar o outro.

### 3.4 Relógio — detalhe da regra P3
- Ao iniciar: guarda `fim_utc` e o contador monotônico atual.
- Enquanto ligado: a sessão termina quando o contador monotônico atinge a duração, não quando o relógio do sistema mostra `fim_utc`.
- Após reinício: tenta hora da internet; se conseguir, usa ela; se não, usa `max(relógio do sistema, último horário salvo)`. Nunca termina antes do previsto por causa de relógio adiantado.

---

## 4. Ambientes de teste (decidido em 16/12/2026: GitHub Actions)

O notebook é **Windows 11 Home**, que não tem Windows Sandbox nem Hyper-V. Decisão do usuário: **testes que mexem no sistema rodam no GitHub Actions** (máquina Windows descartável na nuvem, com administrador, que é apagada no fim de cada execução).

| Tipo de teste | Onde roda | Precisa admin? | Pode deixar bloqueio no notebook? |
|---|---|---|---|
| Unitários do núcleo (`Foco.Nucleo.Testes`) | Notebook **e** Actions | Não | Não — só arquivos temporários. |
| Interface (ViewModel) | Notebook e Actions | Não | Não. |
| Sistema (`Foco.Sistema.Testes`: hosts, serviço, firewall, políticas, processos) | **Só Actions** (`windows-latest`) | Sim (o runner já é admin) | Impossível — a máquina é descartável. Podem usar domínios reais (instagram.com). |
| Android unitários (JVM) | Notebook | Não | Não. |
| Android build + unitários + instrumentados | **GitHub Actions `ubuntu-latest`** (SDK Android já instalado; emulador Android 17 com aceleração KVM via `reactivecircus/android-emulator-runner`) | Não | Não — nada roda no notebook. |

Regras de segurança dos testes:
1. Os testes de sistema têm a marca `[Trait("Categoria","Sistema")]` e **se recusam a rodar** se a variável `GITHUB_ACTIONS` não for `true` (proteção contra rodar no notebook por engano).
2. O serviço de **produção** nunca é instalado no notebook antes do recurso W11, e só pelo próprio usuário.
3. Se algum teste local de dev precisar tocar no sistema (exceção, decidida na revisão), usa o build dev + domínios `.foco.local` + limpeza garantida por `ferramentas/limpar-dev.ps1` (remove serviço Dev, bloco `FOCO-DEV` do hosts, grupo de firewall Dev, valores de política gravados — registrados num manifesto `alteracoes-dev.json`).
4. Prints de recurso de sistema funcionando são tirados **dentro do runner** e baixados como artefato.

Fluxo com o GitHub:
- Repositório **privado** `foco-bloqueador` no GitHub do usuário; cada `git push` dispara `.github/workflows/windows.yml`.
- Resultados e prints: `gh run download <id> -n evidencias -D evidencias/<id-do-recurso>/`.
- Custo: Windows conta em dobro nos minutos grátis de repositório privado (2.000 min/mês ⇒ ~1.000 min de Windows). Uma execução deve levar < 10 min; o workflow roda só os testes de sistema quando mudam arquivos de `Foco.Servico`/`Foco.Sistema*` ou por disparo manual.

---

## 5. Lista inicial de bloqueios

Formato: `listas/padrao.json` (editável pela interface fora da sessão). Domínio bloqueia também seus subdomínios (`instagram.com` ⇒ `www.instagram.com`, `i.instagram.com`).

| Grupo | Domínios (web) | Apps Android (pacote) | Apps Windows (processo) |
|---|---|---|---|
| Instagram | `instagram.com`, `cdninstagram.com`, `threads.net`, `threads.com` | `com.instagram.android`, `com.instagram.lite`, `com.instagram.barcelona` (Threads) | a confirmar em W07 (nome do processo do app da Store) |
| YouTube | `youtube.com`, `youtu.be`, `youtube-nocookie.com`, `googlevideo.com`, `ytimg.com`, `youtubekids.com` | `com.google.android.youtube`, `com.google.android.apps.youtube.music`, `com.google.android.apps.youtube.kids`, `app.revanced.android.youtube` | — |
| Redes sociais | `facebook.com`, `fb.com`, `fbcdn.net`, `messenger.com`, `tiktok.com`, `tiktokcdn.com`, `tiktokv.com`, `x.com`, `twitter.com`, `twimg.com`, `reddit.com`, `redd.it`, `redditmedia.com`, `pinterest.com`, `kwai.com`, `snapchat.com`, `twitch.tv`, `tumblr.com`, `9gag.com`, `telegram.org`, `t.me`, `telegram.me` (Telegram Web: `web.telegram.org`) | `com.facebook.katana`, `com.facebook.lite`, `com.facebook.orca`, `com.zhiliaoapp.musically`, `com.ss.android.ugc.trill`, `com.twitter.android`, `com.reddit.frontpage`, `com.pinterest`, `com.kwai.video`, `com.snapchat.android`, `tv.twitch.android.app`, `org.telegram.messenger`, `org.telegram.messenger.web`, `org.thunderdog.challegram` (Telegram X) | `Telegram.exe` (Telegram Desktop); TikTok e outros apps da Store, a confirmar em W07 |
| Pornografia | **Categoria** via DNS Cloudflare for Families (`1.1.1.3` / `1.0.0.3`), mantida pela Cloudflare. **Complemento local:** extensão "porn" do projeto **StevenBlack/hosts** (licença MIT, ~dezenas de milhares de domínios), baixada fora da sessão pelo comando "Atualizar listas", com hash conferido. Busca segura forçada: `www.google.com` ⇒ `forcesafesearch.google.com`, `www.bing.com` ⇒ `strict.bing.com`. | (coberto pela VPN DNS) | — |
| VPN/proxy (anti-burla) | domínios de VPNs comerciais populares (lista curta na fase W08) | Opera, Opera GX, VPNs populares (lista em A06) | idem |

**Fora da lista padrão (decisão do usuário, Q3):** LinkedIn e WhatsApp; também e-mail e Google Drive (as aulas são no Google Drive — nunca bloquear `drive.google.com`, `docs.google.com`, `googleusercontent.com`). O usuário adiciona depois se perceber que atrapalham.

Pegadinhas da lista:
- Bloquear `fbcdn.net` também derruba imagens do Instagram (é o mesmo CDN) — desejado.
- Bloquear `googlevideo.com` derruba vídeos do YouTube embutidos em outros sites. O usuário confirmou (Q2) que as aulas estão no Google Drive, então o bloqueio total do YouTube vale. Cuidado: os vídeos do Drive **não** usam `googlevideo.com` como domínio principal, mas isso precisa ser **conferido no teste** `Lista_NaoBloqueiaDominiosEssenciais` (abrir um vídeo do Drive com a lista ativa).
- O hosts não aceita curinga (`*.instagram.com`); para subdomínios, o hosts recebe uma lista expandida dos mais comuns e o filtro DNS (W09) cobre o resto.
- A lista pornô completa **não** vai no hosts (dezenas de milhares de linhas deixam o DNS do Windows lento); só no filtro DNS local.

---

## 6. Recursos (features), em ordem de entrega

Convenções que valem para todos:
- **Teste primeiro:** o teste é escrito antes do código e precisa **falhar** (print `01`). Depois o recurso é construído e o teste passa (print `02`).
- **Evidências:** `evidencias/<id>/01-teste-falhando.png`, `02-teste-passando.png`, `03-recurso-funcionando.png` (+ o `.log` bruto do teste ao lado de cada print de terminal: o log é a prova; o PNG é a visualização).
- **Como tirar os prints:**
  - Saída de teste local: `ferramentas/print-teste.ps1 -Comando "dotnet test ..." -Saida evidencias/<id>/01-teste-falhando.png` (roda o comando, salva o log e renderiza a saída real num PNG). Criado em F00.
  - Execução no GitHub Actions: print da página da execução (vermelha/verde) no navegador do app Claude (`github.com/<usuario>/foco-bloqueador/actions/runs/<id>`), além dos prints gerados dentro do runner.
  - Tela no runner Windows: `ferramentas/capturar-tela.ps1` (System.Drawing) chamado pelo teste; enviado como artefato.
  - Janela local do app (só interface, sem bloqueio): controle da tela (computer-use) no notebook.
  - Android: `adb exec-out screencap -p > evidencias/<id>/03-recurso-funcionando.png`.
- **Commit** ao final de cada recurso: `"<id>: <resumo>"` em português.
- "Pronto" de cada tarefa = critério escrito + todos os testes do projeto passando.
- Os ids são fixos; a **ordem de entrega** é: F00 → W01 → W02 → W03 → W05 → W06 (MVP) → **W12** → W07 → W04 → W08 → W09 → W10 → W11 → A00 → A01 → A02 → A03 → A04 → A05 → A06 → **A08** → A07.

### Fase 1 — Windows, versão mínima (MVP)

Ao fim da Fase 1: o usuário consegue iniciar uma sessão no notebook e Instagram/YouTube/redes não abrem em nenhum navegador até o fim, mesmo reiniciando.

---

#### F00 — Fundação do repositório e da esteira de testes
- **Objetivo:** existe uma solução .NET com projetos vazios e testes; `dotnet test` roda no notebook e no GitHub Actions; prints são gerados pelos scripts.
- **Tarefas:**
  1. Criar solução `Foco.sln` com `Foco.Nucleo`, `Foco.Nucleo.Testes` (xUnit), `Foco.Servico`, `Foco.App`, `Foco.Sistema.Testes`. *Pronto:* `dotnet build` sem erros.
  2. `ferramentas/print-teste.ps1` e `ferramentas/capturar-tela.ps1`. *Pronto:* geram PNG legível com a saída real.
  3. Repositório privado no GitHub + `.github/workflows/windows.yml` (build + testes unitários; testes de sistema em job separado). *Pronto:* execução verde no Actions.
  4. Proteção dos testes de sistema (recusam rodar fora do Actions). *Pronto:* rodar `Foco.Sistema.Testes` no notebook resulta em "ignorado", não em execução.
  5. Confirmar que o runner Windows permite capturar a tela (sessão interativa). *Pronto:* um PNG da área de trabalho do runner baixado em `evidencias/F00/`. Se não for possível, registrar no CONTEXTO e usar captura da janela via `PrintWindow`.
- **Teste que prova:** `Fundacao_TesteSentinela` que verifica que `Foco.Nucleo` expõe `Versao.Atual == "0.1.0"` (falha antes de criar a classe) + teste de sistema `Guarda_RecusaForaDoActions`.
- **Evidência:** 01/02 via `print-teste.ps1`; 03 = página da execução verde no Actions + PNG da tela do runner.

#### W01 — Motor de sessão (núcleo puro)
- **Objetivo:** dado "iniciar por N minutos", o núcleo calcula o fim, informa o tempo restante, recusa durações fora de 5 min–12 h, não tem operação de parar e termina sozinho; relógio adiantado não encerra antes (regras R1, R2, P1–P3).
- **Tarefas:**
  1. `especificacao/casos-sessao.json` com ≥ 12 casos (início válido, inválido, restante, fim, reinício antes/depois do fim, relógio adiantado/atrasado, sem rede). *Pronto:* arquivo revisado pelo Opus.
  2. `Sessao`, `RelogioMonotonico` (interface, com versão falsa para teste), `RelogioRede` (interface). *Pronto:* casos passam.
  3. Persistência `sessao.json` com gravação atômica (escreve temporário e renomeia). *Pronto:* teste de "queda no meio da gravação" mantém o arquivo anterior válido.
  4. Constantes dev vs produção (seção 3.3). *Pronto:* teste confirma máximo de 5 min no build DEV.
- **Teste que prova:** `SessaoCasosCompartilhadosTestes` (teoria xUnit lendo o JSON) + `Sessao_NaoTemMetodoParar` (reflexão: nenhum método público `Parar/Cancelar/Encerrar`).
- **Evidência:** 01/02 `print-teste.ps1`; 03 = PNG da saída de um pequeno programa de console de demonstração (`dotnet run --project ferramentas/DemoSessao -- 7`) mostrando início, restante e recusa de "parar".

#### W02 — Lista de bloqueios
- **Objetivo:** a lista padrão (seção 5) carrega de `listas/padrao.json`; o usuário pode adicionar/remover domínios e apps fora da sessão; com sessão ativa, **adicionar é aceito e passa a valer na hora**, e remover/desligar é recusado com a mensagem "Remoção travada até HH:MM" (R3).
- **Tarefas:**
  1. Modelo `ListaBloqueio` (domínios, processos Windows, pacotes Android, grupos com liga/desliga). *Pronto:* carrega o JSON padrão.
  2. Validação de domínio (normaliza `https://www.Instagram.com/` ⇒ `instagram.com`; rejeita lixo). *Pronto:* ≥ 10 casos de teste.
  3. `ServicoLista.Adicionar(item, sessao)` aceita sempre; `ServicoLista.Salvar(lista, sessao)` com sessão ativa só aceita se a nova lista contiver todos os itens ativos da anterior (nada removido nem desligado). *Pronto:* testes dos dois casos.
  4. Casos compartilhados em `especificacao/casos-lista.json` (usados depois pelo Android).
- **Teste que prova:** `Lista_RecusaRemocaoComSessaoAtiva`, `Lista_AceitaAdicaoComSessaoAtiva`, `Lista_NormalizaDominios`, `Lista_PadraoContemInstagramYoutube`.
- **Evidência:** 01/02 `print-teste.ps1`; 03 = PNG da saída da demo de console tentando editar com sessão ativa.

#### W03 — Bloqueio de sites pelo arquivo hosts
- **Objetivo:** com sessão ativa, os domínios da lista resolvem para `0.0.0.0`; ao terminar, o hosts volta exatamente ao conteúdo original (nada do usuário é perdido).
- **Tarefas:**
  1. `MontadorHosts` (puro): insere/remove bloco entre `# FOCO-INICIO` e `# FOCO-FIM`, idempotente, preserva linhas do usuário, expande subdomínios comuns. *Pronto:* testes com arquivos temporários, incluindo hosts com CRLF/LF misturados e bloco órfão.
  2. `AplicadorHosts` (sistema): grava com backup, `ipconfig /flushdns`. *Pronto:* teste de sistema no Actions.
- **Teste que prova:** unitário `MontadorHosts_AplicarERemover_RestauraOriginalByteAByte`; sistema (Actions) `Hosts_InstagramResolveParaZero_EnquantoAtivo` (`Resolve-DnsName instagram.com` ⇒ `0.0.0.0`) e `Hosts_DepoisDoFim_ResolveNormal`.
- **Evidência:** 01/02 = execução do Actions vermelha/verde (print da página) + log; 03 = PNG do runner com `Resolve-DnsName instagram.com` e o Chrome headless mostrando erro de conexão em `https://www.instagram.com` (`chrome --headless --screenshot`).

#### W05 — Serviço do Windows (SYSTEM) que aplica e mantém a sessão
- **Objetivo:** um serviço SYSTEM de início automático aplica o bloqueio quando a sessão começa, remove quando acaba, reinicia sozinho se for morto e reaplica ao religar o serviço (simulando reinício).
- **Tarefas:**
  1. Worker Service com `Microsoft.Extensions.Hosting.WindowsServices` (pacote oficial da Microsoft; necessário para rodar como serviço). *Pronto:* instala com `sc create` no runner.
  2. Script `instalar-servico.ps1` com recuperação (`sc failure FocoServico reset= 0 actions= restart/1000/restart/1000/restart/1000`). *Pronto:* `sc qfailure` mostra a configuração.
  3. Laço principal: lê `sessao.json`, aplica/remove hosts, confere a cada 5 s. *Pronto:* teste de sistema.
  5. Item adicionado durante a sessão passa a ser bloqueado em ≤ 10 s. *Pronto:* teste `Servico_AdicaoDuranteSessao_BloqueiaNaHora`.
  4. Named pipe com os 4 comandos da seção 2.1 e ACL (usuários locais podem conectar; só o serviço escreve estado). *Pronto:* teste de que um comando `parar` desconhecido é recusado.
- **Teste que prova (Actions):** `Servico_IniciaSessaoPeloPipe_BloqueiaInstagram`; `Servico_MortoComTaskkill_VoltaEm5s`; `Servico_ReiniciadoComSessaoAtiva_ReaplicaBloqueio`; `Servico_SessaoTermina_RemoveBloqueio` (build DEV, sessão de 1 min — no runner o DEV permite duração curta).
- **Evidência:** 01/02 Actions; 03 = PNG do runner com `Get-Service FocoServico` rodando como LocalSystem + `Resolve-DnsName` bloqueado.

#### W06 — Interface: iniciar sessão e ver o tempo
- **Objetivo:** o usuário abre o app, escolhe a duração (atalhos 25/50/90 min/2 h e campo livre), confirma o aviso "não será possível parar até HH:MM" (P4) e vê a contagem regressiva na janela e no ícone da bandeja; edita a lista (durante a sessão, só o botão "Adicionar" fica habilitado).
- **Tarefas:**
  1. ViewModels puros (`InicioViewModel`, `ListaViewModel`) com cliente de pipe falso. *Pronto:* testes unitários.
  2. Telas WPF em português, legíveis, sem botão de parar. *Pronto:* print revisado pelo Opus.
  3. Ícone na bandeja com tempo restante. *Pronto:* print.
  4. Mensagem clara se o serviço não estiver instalado/rodando. *Pronto:* teste do ViewModel.
- **Teste que prova:** `Inicio_ExigeConfirmacaoAntesDeEnviar`, `Inicio_RecusaDuracaoForaDosLimites`, `Tela_NaoExisteBotaoParar` (busca por automação de interface — UIAutomation — por botões com "Parar/Cancelar sessão"), `Lista_SoAdicionarDuranteSessao`.
- **Evidência:** 01/02 `print-teste.ps1`; 03 = prints da janela no notebook (build DEV, cliente de pipe falso — **sem serviço**, sem bloqueio real) via controle da tela, e no runner com o serviço real.

**Marco MVP Windows:** commit + tag `mvp-windows`. O usuário só instala no notebook depois de W10/W11.

### Fase 2 — Windows, completar e endurecer

#### W12 — Horários agendados (Windows)
- **Objetivo:** o usuário cadastra horários recorrentes (R6, H1–H6); o serviço bloqueia sozinho no início de cada janela e libera no fim, mesmo sem a janela do app aberta e após reinício; mudanças que afrouxam são recusadas na janela ativa e, fora dela, só valem 24 h depois.
- **Tarefas:**
  1. `especificacao/casos-agenda.json` (≥ 15 casos: janela que cruza meia-noite, dias da semana, H2, H3 dentro/fora da janela, mudança pendente cancelada, soma com sessão manual H4, relógio divergente H6, troca de dia/semana). *Pronto:* revisado pelo Opus.
  2. `Agenda` no núcleo (puro): "está bloqueado agora?", "próxima mudança de estado", aplicação das mudanças pendentes. *Pronto:* casos passam.
  3. Serviço passa a perguntar ao núcleo "bloqueado agora?" (sessão OU agenda) a cada 5 s e no boot. Pipe ganha `ler-agenda`, `salvar-agenda` (com as regras H2/H3). *Pronto:* teste de sistema.
  4. Tela "Horários" no app: lista, criar/editar com dias e horas, aviso "Vale a partir de …" para mudanças que afrouxam, próxima janela visível na tela inicial e na bandeja. *Pronto:* testes de ViewModel + print.
- **Teste que prova:** unitários `AgendaCasosCompartilhadosTestes`, `Agenda_ApagarDuranteJanela_Recusado`, `Agenda_AfrouxarForaDaJanela_SoValeEm24h`; sistema (Actions, build DEV com relógio falso injetável) `Servico_JanelaAgendadaComeca_BloqueiaInstagram` e `Servico_JanelaAgendadaTermina_Libera`.
- **Evidência:** 01/02 `print-teste.ps1` e página do Actions; 03 = print da tela "Horários" com um horário 22h–06h e PNG do runner com `Resolve-DnsName instagram.com` bloqueado durante a janela simulada.

#### W07 — Bloqueio de apps no Windows
- **Objetivo:** durante a sessão, processos da lista são encerrados em até 3 s após abrirem, com aviso "Bloqueado até HH:MM"; fora da sessão, nada é encerrado.
- **Tarefas:**
  1. `MonitorProcessos` (consulta a cada 1–2 s, compara por nome de executável e por pacote da Store). *Pronto:* teste unitário com lista falsa de processos.
  2. Descobrir nomes reais dos apps Instagram/TikTok da Microsoft Store no runner (instalar via `winget`, se disponível). *Pronto:* nomes anotados em `listas/padrao.json` ou registrado como "não confirmado".
  3. Notificação ao usuário (toast) a partir do App. *Pronto:* print.
- **Teste que prova (Actions):** `Processos_NotepadNaListaDev_EncerradoEm3s`; `Processos_ForaDaSessao_NaoEncerra`.
- **Evidência:** 01/02 Actions; 03 = PNG do runner com log "notepad.exe encerrado" e aviso visível.

#### W04 — Políticas de navegador (DoH desligado + URLBlocklist)
- **Objetivo:** durante a sessão, Chrome, Edge, Brave e Firefox ficam com DNS seguro desligado e a lista em `URLBlocklist`; abas já abertas passam a mostrar a página de bloqueio do navegador; ao fim, as políticas gravadas pelo Foco são removidas e as preexistentes ficam intactas.
- **Tarefas:**
  1. `MontadorPoliticas` (puro): gera os valores de registro e o `policies.json` do Firefox. *Pronto:* unitários.
  2. `AplicadorPoliticas` com manifesto do que foi alterado (para desfazer exatamente). *Pronto:* teste de sistema.
- **Teste que prova (Actions):** `Politicas_ChromeHeadless_InstagramBloqueadoPorPolitica` (screenshot mostra `ERR_BLOCKED_BY_ADMINISTRATOR`); `Politicas_Fim_RestauraRegistroOriginal`.
- **Evidência:** 03 = PNG do Chrome headless no runner com a página "bloqueado pelo administrador".

#### W08 — Endurecimento da trava no Windows
- **Objetivo:** durante a sessão, um administrador comum não consegue parar/apagar o serviço com `sc stop`, `sc delete`, `taskkill` ou pelo app Serviços; editar o hosts é negado ou revertido em ≤ 10 s; o serviço roda no Modo de Segurança com rede; se o serviço sumir, a tarefa vigia o recoloca.
- **Tarefas:** (cada uma com teste de sistema próprio)
  1. Descritor de segurança do serviço (nega `SERVICE_STOP`, `DELETE`, `WRITE_DAC` a Administradores/Usuários durante a sessão; restaura ao fim). *Pronto:* `sc stop` retorna "Acesso negado" no runner.
  2. ACL do hosts durante a sessão. *Pronto:* `Add-Content` ao hosts falha.
  3. Laço de reaplicação a cada 5 s. *Pronto:* alteração forçada (como SYSTEM via `psexec`-equivalente do teste) é revertida.
  4. Registro em `HKLM\SYSTEM\CurrentControlSet\Control\SafeBoot\Network\FocoServico`. *Pronto:* chave existe só durante a sessão.
  5. Tarefa agendada vigia. *Pronto:* apagar o serviço (como SYSTEM) ⇒ volta em ≤ 90 s.
  6. Fora da sessão, tudo isso é desfeito (R4). *Pronto:* teste `Fim_RemoveTodasAsProtecoes`.
- **Teste que prova:** `Trava_AdminNaoParaServico`, `Trava_HostsEditadoEhRevertido`, `Trava_VigiaRecolocaServico`, `Fim_RemoveTodasAsProtecoes`.
- **Evidência:** 03 = PNG do runner com `sc stop FocoServico` → "Acesso negado".

#### W09 — Filtro DNS local + categoria pornografia + busca segura
- **Objetivo:** durante a sessão, todas as consultas DNS da máquina passam pelo filtro do serviço; domínios da lista e da lista pornô retornam `0.0.0.0`; o restante vai ao Cloudflare for Families; Google e Bing ficam em busca segura; DNS para outros servidores (53/853) é bloqueado pelo firewall; ao fim, o DNS original de cada placa de rede é restaurado.
- **Tarefas:**
  1. Servidor DNS mínimo em C# (UDP/TCP 53 em 127.0.0.1), com cache e repasse. *Pronto:* unitários com pacotes DNS de exemplo.
  2. Troca/restauração do DNS das placas (`Set-DnsClientServerAddress` equivalente), com manifesto. *Pronto:* teste de sistema.
  3. Regras de firewall (grupo `FocoBloqueador`). *Pronto:* `Resolve-DnsName instagram.com -Server 8.8.8.8` falha.
  4. Comando "Atualizar listas" (fora da sessão) baixando StevenBlack porn com conferência de hash. *Pronto:* teste com arquivo local de exemplo.
  5. Falha segura: se o filtro cair, o serviço restaura o DNS original **fora** da sessão e reinicia o filtro **durante** a sessão (nunca deixa o notebook sem internet fora da sessão). *Pronto:* teste.
- **Teste que prova (Actions):** `Dns_DominioDaListaPorno_Bloqueado` (domínio de exemplo da lista), `Dns_GoogleForcaSafeSearch`, `Dns_ServidorExternoBloqueadoPeloFirewall`, `Dns_FimRestauraConfiguracaoOriginal`.
- **Evidência:** 03 = PNG do runner com `nslookup` bloqueado e o Chrome headless na busca segura.

#### W10 — Instalador, desinstalador e recuperação
- **Objetivo:** o usuário instala tudo com um único `FocoInstalar.exe` (pede administrador uma vez); desinstala por "Aplicativos instalados" **só fora da sessão**; existe um roteiro de recuperação documentado para o caso de algo dar errado fora da sessão.
- **Tarefas:**
  1. Publicação autocontida (`dotnet publish -r win-x64 --self-contained`) + instalador (Inno Setup, gratuito; alternativa: o próprio `Foco.App` com comando `--instalar`). *Pronto:* instala e desinstala limpo no runner.
  2. Desinstalador recusa com sessão ativa. *Pronto:* teste.
  3. `RECUPERACAO.md` + `ferramentas/recuperar.ps1` (fora da sessão: remove serviço, hosts, firewall, políticas, DNS). *Pronto:* teste no runner partindo de um estado "sujo".
- **Teste que prova:** `Instalador_InstalaEDesinstalaSemResiduos` (compara um "retrato" do sistema antes/depois), `Desinstalador_RecusaDuranteSessao`.
- **Evidência:** 03 = PNG do runner com o app instalado em "Aplicativos instalados" e, depois, sem resíduos.

#### W11 — Instalação no notebook real (roteiro guiado com o usuário)
- **Objetivo:** o usuário instala no próprio notebook, faz uma sessão de 10 min e confirma: Instagram/YouTube não abrem em Chrome e Edge, reiniciar não libera, ao fim tudo volta ao normal.
- **Tarefas:** roteiro passo a passo em `ROTEIRO-TESTE-NOTEBOOK.md`; checklist preenchido pelo usuário.
- **Teste que prova:** checklist manual (não automatizável no notebook real por decisão de segurança) + execução de `recuperar.ps1 -SoConferir` ao fim mostrando "nenhum resíduo".
- **Evidência:** prints tirados pelo usuário ou pelo controle da tela com a autorização dele.

### Fase 3 — Android

#### A00 — Fundação Android
- **Objetivo:** projeto Kotlin/Compose com flavors `dev` e `prod` compila; testes JVM e instrumentados rodam no emulador; script de print funciona.
- **Tarefas:**
  1. Projeto em `android/` (minSdk 29 / Android 10; targetSdk = Android 17, a versão do celular do usuário). *Pronto:* `gradlew assembleDevDebug`.
  2. Workflow `.github/workflows/android.yml` em `ubuntu-latest`: build, testes JVM e emulador Pixel com imagem **Android 17** "Google APIs" (tem Chrome). *Pronto:* execução verde; se a imagem 17 ainda não existir no sdkmanager, usar a mais recente disponível e registrar em `DECISOES-AUTONOMAS.md`.
  3. Prints com `adb exec-out screencap -p` dentro do runner, enviados como artefato e baixados com `gh run download`. *Pronto:* PNG em `evidencias/A00/`.
- **Teste que prova:** `FundacaoTeste` (JVM) + `AppAbreTeste` (instrumentado: a tela inicial mostra "Foco").
- **Evidência:** 01/02 `print-teste.ps1` com Gradle; 03 = screencap do emulador.

#### A01 — Motor de sessão e lista (Android)
- **Objetivo:** as mesmas regras do Windows, provadas pelos mesmos arquivos `especificacao/casos-*.json`.
- **Tarefas:** portar `Sessao`, `ListaBloqueio`, persistência (DataStore) e relógio (`elapsedRealtime`). *Pronto:* todos os casos compartilhados passam.
- **Teste que prova:** `SessaoCasosCompartilhadosTeste`, `ListaCasosCompartilhadosTeste` (JVM).
- **Evidência:** 01/02 Gradle; 03 = screencap de tela de demonstração no emulador.

#### A02 — VPN local de DNS
- **Objetivo:** com sessão ativa, domínios bloqueados não resolvem em nenhum app do emulador; o resto da internet funciona; ao fim, a VPN desliga.
- **Tarefas:**
  1. Parser/montador de pacotes DNS (puro, testado na JVM).
  2. `FocoVpnService` roteando só o IP do DNS virtual; repasse ao 1.1.1.3. *Pronto:* teste instrumentado.
  3. Pedido de permissão de VPN (no teste: `adb shell appops set br.foco.bloqueador.dev ACTIVATE_VPN allow`).
- **Teste que prova:** `Vpn_InstagramNaoResolve_GoogleResolve` (instrumentado, `InetAddress.getByName`).
- **Evidência:** 03 = screencap do Chrome do emulador com erro em instagram.com e notificação "Sessão até HH:MM".

#### A03 — Bloqueio de apps (Acessibilidade)
- **Objetivo:** com sessão ativa, abrir um app da lista leva em ≤ 1 s à tela "Bloqueado até HH:MM"; fora da sessão, o app abre normal.
- **Tarefas:**
  1. `FocoAcessibilidade` ouvindo mudança de janela. *Pronto:* teste.
  2. App-alvo de teste (`android/app-alvo-teste`, pacote `br.foco.alvo`) incluído na lista dev.
  3. Ativação no teste via `adb shell settings put secure enabled_accessibility_services ...`.
- **Teste que prova:** `Acessibilidade_AbrirAppAlvo_MostraTelaDeBloqueio` (UI Automator).
- **Evidência:** 03 = screencap da tela de bloqueio sobre o app-alvo.

#### A04 — Bloqueio de URL no navegador (Acessibilidade)
- **Objetivo:** com sessão ativa, digitar um domínio bloqueado na barra do Chrome leva à tela de bloqueio (cobre o caso de DNS embutido do navegador).
- **Tarefas:** leitura da barra de endereço por `viewId` conhecido (Chrome, Samsung Internet, Firefox, Edge, Brave), com tabela atualizável. *Pronto:* teste no Chrome do emulador.
- **Teste que prova:** `Acessibilidade_ChromeInstagram_MostraTelaDeBloqueio`.
- **Evidência:** 03 = screencap.

#### A05 — Trava no Android
- **Objetivo:** durante a sessão: não dá para desinstalar o app, nem abrir as telas de Configurações listadas em 3.2, nem forçar parada; reiniciar o emulador religa VPN e bloqueio; fora da sessão, tudo liberado.
- **Tarefas:**
  1. Device Admin (`DeviceAdminReceiver`). *Pronto:* `adb uninstall` falha com admin ativo (teste).
  2. Bloqueio de telas de Configurações por Acessibilidade (lista de `Activity`/textos por fabricante, começando pelo Android puro do emulador). *Pronto:* teste por tela.
  3. `BOOT_COMPLETED` + serviço em primeiro plano + pedido de ignorar otimização de bateria. *Pronto:* teste com `adb reboot`.
  4. Tela de orientação para ativar "VPN sempre ativa". *Pronto:* print.
- **Teste que prova:** `Trava_AbrirInfoDoApp_Fechada`, `Trava_AbrirAcessibilidade_Fechada`, `Trava_DesinstalarFalha`, `Trava_RebootReaplica`, `Fim_TudoLiberado`.
- **Evidência:** 03 = screencaps antes/depois de tentar abrir "Informações do app".

#### A06 — Interface Android e configuração guiada de permissões
- **Objetivo:** o usuário instala o APK e um passo a passo ativa VPN, Acessibilidade, Device Admin, bateria e "configurações restritas" (Android 13+); depois inicia a sessão com confirmação e vê a contagem; edita a lista (durante a sessão, só adicionar).
- **Tarefas:** telas Compose em português; checklist de permissões com status verde/vermelho; mesmas regras de P4. *Pronto:* testes de tela (Compose UI Test).
- **Teste que prova:** `Onboarding_MostraPendencias`, `Inicio_ExigeConfirmacao`, `Tela_SemBotaoParar`, `Lista_SoAdicionarDuranteSessao`.
- **Evidência:** screencaps de cada tela.

#### A08 — Horários agendados (Android)
- **Objetivo:** as mesmas regras R6/H1–H6 no celular, provadas pelo mesmo `especificacao/casos-agenda.json`; VPN e Acessibilidade ligam sozinhas no início da janela e desligam no fim, inclusive após reiniciar o celular.
- **Tarefas:**
  1. Portar `Agenda` (JVM). *Pronto:* casos compartilhados passam.
  2. Agendamento por `AlarmManager` (alarme exato no início/fim de cada janela) + verificação no boot e a cada 15 min por `WorkManager` como rede de segurança. *Pronto:* teste instrumentado com relógio falso.
  3. Tela "Horários" em Compose, igual ao Windows. *Pronto:* Compose UI Test + print.
  4. Permissão de "alarmes exatos" no passo a passo da A06. *Pronto:* aparece no checklist.
- **Teste que prova:** `AgendaCasosCompartilhadosTeste` (JVM), `Agenda_JanelaComeca_VpnLiga` e `Agenda_ApagarDuranteJanela_Recusado` (instrumentados).
- **Evidência:** 01/02 Gradle (Actions); 03 = screencap da tela "Horários" e da tela de bloqueio durante a janela simulada.

#### A07 — Instalação no celular real (roteiro guiado)
- **Objetivo:** o usuário instala no próprio celular, faz uma sessão de 10 min e confirma os bloqueios e travas; diferenças do fabricante são registradas e viram ajustes.
- **Tarefas:** `ROTEIRO-TESTE-CELULAR.md`; ajustes de textos/telas do fabricante dele.
- **Teste que prova:** checklist manual + `adb shell dumpsys` mostrando serviços ativos.
- **Evidência:** prints do celular (`adb exec-out screencap` com depuração USB ligada temporariamente).

---

## 7. Pré-requisitos (o que o usuário instala ou aprova)

Fase Windows:
1. **.NET 10 SDK** — no PowerShell: `winget install Microsoft.DotNet.SDK.10` (aprovar o aviso de administrador).
2. **GitHub CLI** — `winget install GitHub.cli`; depois `gh auth login` (entrar com a conta GitHub no navegador).
3. **Criar o repositório privado** `foco-bloqueador` no GitHub (o Sonnet faz com `gh repo create --private` após o login; o usuário só confirma).
4. Git já está instalado (versão 2.56).
5. **Na W11:** aprovar o aviso de administrador uma vez para instalar no notebook.

Fase Android:
1. **Nada a instalar no notebook** (decisão técnica de 16/12/2026): build, testes e emulador rodam no GitHub Actions (Linux), que já tem o SDK Android. Android Studio no notebook fica opcional, só se o usuário quiser mexer no código.
2. **No celular (só na A07):** ativar "Opções do desenvolvedor" e "Depuração USB" temporariamente; permitir "Instalar apps desconhecidos" para o instalador de arquivos; no Android 13+, em Informações do app > ⋮ > "Permitir configurações restritas" para liberar a Acessibilidade.

---

## 8. Riscos e como evitar

| Risco | Prevenção |
|---|---|
| **App trava o notebook ou a internet fora da sessão** (R4) | Regras de "falha segura": fora da sessão o serviço remove tudo; o filtro DNS, se cair fora da sessão, devolve o DNS original; teste `Fim_RemoveTodasAsProtecoes`; `recuperar.ps1` documentado; produção só instalada após W10. |
| **Sessão longa por engano** | Máximo de 12 h (P1) e confirmação com horário de fim (P4). |
| **Testes deixam bloqueio no notebook** | Testes de sistema só no Actions (máquina descartável) e se recusam a rodar fora dele; build dev com domínios `.foco.local`, máximo 5 min e `destravar-dev`; `limpar-dev.ps1` com manifesto. |
| **Bug bloqueia um site necessário** (ex.: Google inteiro por um domínio amplo demais) | Lista revisada pelo Opus; teste `Lista_NaoBloqueiaDominiosEssenciais` (google.com, gmail.com, drive.google.com, pubmed.ncbi.nlm.nih.gov, whatsapp.com resolvem normalmente). |
| **Antivírus (Microsoft Defender) estranha o serviço** que mexe em hosts/firewall | Mensagem clara no instalador; se o Defender bloquear, registrar e avaliar assinatura de código (pergunta futura, tem custo). |
| **Atualização do Windows muda algo** | Laço de reaplicação + testes rodando no `windows-latest` atualizado. |
| **Fabricante do celular mata o app** | Serviço em primeiro plano, isenção de bateria, roteiro específico do fabricante na A07. |
| **Minutos grátis do Actions acabam** | Testes de sistema só quando mudam arquivos relevantes ou por disparo manual; meta < 10 min por execução. |
| **Dados pessoais** | O app não coleta nada nem envia nada; lista e sessão ficam só no aparelho. Nenhuma senha ou chave no código. |

---

## 9. Fluxo de trabalho por recurso (decidido pelo usuário)

```
Orquestrador (outra conversa) dispara sessão do Sonnet 5.5 com o id do recurso
   │
   ├─ 1. Sonnet lê PLANO.md (seção do recurso) e CONTEXTO-DO-PROJETO.md
   ├─ 2. Escreve o TESTE → roda → falha → print 01-teste-falhando.png (+ .log)
   ├─ 3. Constrói o recurso
   ├─ 4. Roda o teste do recurso e TODOS os testes → print 02-teste-passando.png
   ├─ 5. Print 03-recurso-funcionando.png
   ├─ 6. Atualiza CONTEXTO-DO-PROJETO.md (estado, pegadinhas) e faz commit "<id>: ..."
   │
   ├─ 7. Sessão separada do Opus 5.5 revisa: código, testes, prints, aderência ao plano
   │      → APROVADO (tag <id>-aprovado)  ou  lista de correções numerada
   │
   ├─ 8. Se houver correções: Sonnet roda de novo só com a lista (rodada 2, depois 3)
   │
   └─ 9. Após 3 rodadas sem aprovação → o Opus revisor DECIDE sozinho (ver 9.1) e o trabalho segue
```

Regras do fluxo:
- Cada rodada do Sonnet termina com commit; a revisão do Opus olha `git diff <tag-anterior>..HEAD`.
- O Opus revisor confere, no mínimo: (a) o teste existia e falhava antes (print 01 + log); (b) o teste prova o **objetivo**, não só que o código roda; (c) todos os testes passam; (d) nenhum teste de sistema roda fora do Actions; (e) fora da sessão nada fica bloqueado; (f) português e termos explicados.
- Mudança de regra de negócio descoberta durante a construção: **o Opus decide** (ver 9.1) e registra; o usuário revisa depois.

### 9.1 Modo autônomo (decisão do usuário em 16/12/2026)

O usuário vai deixar o trabalho rodando enquanto dorme e **não quer ser consultado**. Regras:
1. **Ninguém pergunta nada ao usuário** durante a execução. Toda decisão (técnica, de regra de negócio, de lista, de escopo) é tomada pelo modelo: o Sonnet decide detalhes de construção; o Opus revisor decide o resto.
2. **Toda decisão que não está escrita neste plano** vai para `DECISOES-AUTONOMAS.md` (data/hora, recurso, decisão, motivo, alternativa descartada, como desfazer). O usuário revisa esse arquivo ao acordar.
3. **Depois da 3ª rodada sem aprovação**, o Opus não pergunta se faz outra rodada. Ele escolhe uma destas, nesta ordem de preferência, e registra:
   a. **Aceitar com pendência** se o que falta não quebra o objetivo nem a segurança (R4, testes que não deixam bloqueio): pendência vai para `PENDENCIAS.md` e o próximo recurso começa.
   b. **Simplificar o escopo** do recurso (ex.: tirar uma camada de endurecimento) mantendo o objetivo principal, e aceitar.
   c. **Marcar como bloqueado** e pular para o próximo recurso que não dependa dele, se o problema impede o objetivo (ex.: limitação do runner). Recursos dependentes são pulados em cascata e listados em `PENDENCIAS.md`.
4. **Seguir até o fim do plano sem parar.** Os únicos passos que não rodam à noite são os que exigem o aparelho real do usuário: **W11** (instalar no notebook) e **A07** (instalar no celular). Nesses, o modelo deixa tudo pronto (instalador, APK, roteiro e checklist) e para ali — instalar uma trava de verdade no notebook enquanto o usuário dorme violaria R4 e a regra de testes da seção 4.
5. **Limites que o modo autônomo não muda:** nada de testes de sistema no notebook; nada de instalar o serviço de produção no notebook; nada de aceitar termos/licenças ou pedir senha/administrador em nome do usuário (por isso o Android vai para o Actions); nenhum push para repositório público.
6. **Minutos do GitHub Actions:** se o saldo do mês ficar abaixo de 20%, o modelo prioriza terminar a Fase 1 (MVP Windows) e registra o que ficou sem rodar.
7. Ao terminar (ou ao parar em W11/A07), o modelo escreve um **resumo matinal** no topo de `CONTEXTO-DO-PROJETO.md`: recursos aprovados, aceitos com pendência, bloqueados, decisões autônomas mais importantes e o que o usuário precisa fazer.
- Revisão por outras IAs (Codex/Antigravity) continua opcional, conforme `AGENTS.md`.

---

## 10. Estrutura de pastas prevista

```
foco-bloqueador/
├── PLANO.md
├── CONTEXTO-DO-PROJETO.md
├── especificacao/            casos-sessao.json, casos-lista.json, casos-agenda.json (compartilhados)
├── listas/                   padrao.json
├── windows/
│   ├── Foco.sln
│   ├── Foco.Nucleo/  Foco.Nucleo.Testes/
│   ├── Foco.Servico/ Foco.App/
│   └── Foco.Sistema.Testes/
├── android/                  app/, app-alvo-teste/
├── ferramentas/              print-teste.ps1, capturar-tela.ps1, print-android.ps1, limpar-dev.ps1, recuperar.ps1
├── evidencias/<id>/          01-teste-falhando.png, 02-teste-passando.png, 03-recurso-funcionando.png, *.log
└── .github/workflows/        windows.yml
```

---

## 11. Perguntas em aberto (para o usuário, uma de cada vez quando chegar a hora)

| # | Pergunta | Até quando decidir | Padrão se não responder |
|---|---|---|---|
| Q1 | Duração mínima/máxima da sessão. | — | **Respondida 16/12/2026:** 5 min – 12 h. |
| Q2 | Aulas usam vídeos do YouTube? | — | **Respondida:** não, as aulas estão no Google Drive ⇒ bloqueio total do YouTube; Drive nunca bloqueado. |
| Q3 | LinkedIn, WhatsApp Web e Telegram na lista padrão? | — | **Respondida (revista em 16/12/2026):** Telegram **entra**; LinkedIn e WhatsApp ficam fora (o usuário adiciona depois se precisar). |
| Q4 | Permitir adicionar itens durante a sessão? | — | **Respondida:** sim; remover continua travado (R3 ajustada). |
| Q5 | Conta **padrão** do Windows no dia a dia? | — | **Respondida 16/12/2026:** não por enquanto; o usuário pode decidir depois do uso. Fica como recomendação em 3.1. |
| Q6 | Modelo e versão do Android. | — | **Respondida 16/12/2026:** Samsung, One UI 9, **Android 17** (atualizado da One UI 8.5/Android 16). Emulador da A00 com imagem Android 17 (Google APIs); targetSdk do Android 17. |
| Q7 | "Modo forte" Device Owner no Android? | — | **Respondida 16/12/2026:** não; **modo normal** (Device Admin + Acessibilidade + VPN DNS). Reavaliar só se o usuário perceber que usa o modo de segurança para escapar. |
