# A06 — Resposta à revisão da rodada 1

O [parecer independente](A06-rodada1.md) reprovou a rodada 1. A regressão de confirmação e os testes de lista foram enviados primeiro em `0d4ae6c`. A compilação JVM do [run 50329505961](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50329505961) reprovou antes da implementação. A segunda rodada está em `176ac68`, com [run 50330246104](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50330246104).

| Achado | Verificação e resposta |
|---|---|
| Horário pode divergir | Confirmado. Ao confirmar, o painel compara novamente o minuto de término. Se mudar, atualiza o diálogo para nova confirmação. O motor valida o minuto contra o candidato real antes de gravar e recusa se perdeu a hora de rede. A confirmação não sobrevive à recriação da tela. |
| Preparação passiva da VPN | Confirmado no código. A abertura, a retomada e as edições do painel deixaram de chamar `VpnService.prepare()`. O atalho explícito explica a possível troca de VPN e o consentimento só atualiza o checklist. A confirmação solicita nova configuração se a autorização do Foco mudar. Não foi executado um teste com VPN concorrente. |
| Permissões pendentes | Confirmado no build DEV. O início exige Acessibilidade, verificação da VPN, modo DNS compatível e hora de rede. Administrador e bateria são opcionais no emulador e sua ausência fica explícita na confirmação. A produção continua com início indisponível em razão de A05. |
| Recriação durante consentimento | Confirmado. O consentimento de onboarding tem callback separado do caminho de prova por extras DEV e jamais inicia uma sessão. A verificação da VPN é restaurada após recriação, e o painel exige nova confirmação de sessão. |
| Integração da lista | Confirmado para a cobertura anterior. Os testes JVM exercitam escrita e recarga, remoção e mudança de grupos, recusa durante sessão e volta da edição após expiração. A prova integrada usa a própria UI para gravar durante a sessão DEV e remover após o fim. |
| Corridas de sincronização | Confirmado como possibilidade. O teste aguarda Acessibilidade, estado do serviço, mudança da contagem Compose e liberação da UI explicitamente. A prova compara o horário confirmado com o fim registrado pelo controlador. |

O build de produção mantém o início desabilitado. O A07 continua bloqueado pelo parecer do A05.
