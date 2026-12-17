# Pendências

> Itens aceitos com pendência ou bloqueados no modo autônomo (PLANO.md, seção 9.1).

| Recurso | Pendência | Gravidade | Decisão tomada | Rodada |
|---|---|---|---|---|
| W02 | Conferir se vídeos do Google Drive tocam com `googlevideo.com` bloqueado (o plano manda bloquear; Q2 diz que as aulas ficam no Drive). **Verificar no W04 ou no W09, no runner do Actions:** abrir um vídeo **público** do Google Drive no Chrome headless com a lista ativa, registrar os hosts acessados e dizer se toca; W11 (notebook real) fica como última checagem. Atenção: o hosts não bloqueia os subdomínios aleatórios de vídeo (`rN---sn-*.googlevideo.com`), então o efeito real só aparece com o filtro DNS (W09), que é onde a verificação decide. | média | Mantida a lista do plano; teste `Lista_NaoBloqueiaDominiosEssenciais` cobre só domínios do Drive/Google/PubMed/WhatsApp (livres), não o tocar do vídeo. Se quebrar, tirar `googlevideo.com` e tratar o YouTube por outros domínios. | 1 |
| W09 (vinda da W02) | Com sessão ativa, `Adicionar` aceita um segundo redirecionamento para o mesmo domínio de origem (ex.: `www.google.com=>google.com` ao lado de `www.google.com=>forcesafesearch.google.com`). Na lista isso não remove nada, mas o filtro DNS do W09 precisa de uma regra para o conflito. | média | Decisão do revisor: no W09, havendo mais de um redirecionamento para o mesmo `de`, vale o da lista padrão ou o mais antigo, e nunca um destino que não seja de busca segura. Opção mais simples: `Validar` recusar `de` repetido. Ter teste nos dois casos. | W02 r2 |
