# Pendências

## Android — etapa 06

[Pendências do candidato](revisoes/android/etapa-06-5c2734f.md): A05 suspensa, reboot offline intermitente, compatibilidade parcial com quatro navegadores, comparação literal das regressões locais indisponível. Revisão independente e CI integral verde obrigatórias. Sem liberação PROD ou A07.

> Itens aceitos com pendência ou bloqueados no modo autônomo (PLANO.md, seção 9.1).

| Recurso | Pendência | Gravidade | Decisão tomada | Rodada |
|---|---|---|---|---|
| W02 | Conferir se vídeos do Google Drive tocam com `googlevideo.com` bloqueado (o plano manda bloquear; Q2 diz que as aulas ficam no Drive). **Verificar no W04 ou no W09, no runner do Actions:** abrir um vídeo **público** do Google Drive no Chrome headless com a lista ativa, registrar os hosts acessados e dizer se toca; W11 (notebook real) fica como última checagem. Atenção: o hosts não bloqueia os subdomínios aleatórios de vídeo (`rN---sn-*.googlevideo.com`), então o efeito real só aparece com o filtro DNS (W09), que é onde a verificação decide. | média | Mantida a lista do plano; teste `Lista_NaoBloqueiaDominiosEssenciais` cobre só domínios do Drive/Google/PubMed/WhatsApp (livres), não o tocar do vídeo. Se quebrar, tirar `googlevideo.com` e tratar o YouTube por outros domínios. | 1 |
| W09 (vinda da W02) | Com sessão ativa, `Adicionar` aceita um segundo redirecionamento para o mesmo domínio de origem (ex.: `www.google.com=>google.com` ao lado de `www.google.com=>forcesafesearch.google.com`). Na lista isso não remove nada, mas o filtro DNS do W09 precisa de uma regra para o conflito. | média | Decisão do revisor: no W09, havendo mais de um redirecionamento para o mesmo `de`, vale o da lista padrão ou o mais antigo, e nunca um destino que não seja de busca segura. Opção mais simples: `Validar` recusar `de` repetido. Ter teste nos dois casos. | W02 r2 |
| A05 | A tela Informações do Foco ficou acessível nos runs 50330246104 e 50369508750. A confirmação genérica de parada forçada pode escapar à proteção por falta de identificação do app. Recuperação do leitor implementada em c6867b1, pendente de revisão independente. | alta | Bloqueado conforme §9.1(c). O [parecer final](revisoes/android/A05-rodada3.md) mantém o impedimento e a prova externa também falhou. | 3 |
| A06 | Início de sessão em produção pendente da proteção A05. O painel, os atalhos oficiais e as regras de edição de lista podem ser avaliados no emulador. | alta | Prosseguir com o escopo independente, com início real apenas em DEV. Testes do painel verdes em 50369508750, sem parecer de rodada 3. | 3 |
| A08 | Integração de produção depende de A05 e A06. | alta | Segundo ciclo ocioso real após 900,167 s em 50473587268. Pendentes bateria, repetição limitada e expiração durante tentativa. [Detalhes](revisoes/android/execucao-6b2b5c2.md). | 1 |
| A07 | Instalação e validação no Samsung real dependem da resolução dos achados altos do A05 e da integração de produção. | alta | Instalação bloqueada. | A05 r3 |
| A01/A02/A06 | Reboot offline intermitente: passou em 50473351219, voltou a falhar em 50473587268. | alta | Prazo na reconexão corrigido; revisar relógio local inicial incorreto, revogação e R4 durante recuperação. Ausência dos sinais de boot continua sem causa determinada. [Evidências](revisoes/android/execucao-6b2b5c2.md). | pós-parecer |
