# Foco pessoal para Chrome e Edge no Windows x64

**W11 bloqueada. Não instale no notebook de estudo.** Esta pasta contém a extensão e sua ponte de leitura. O serviço de produção do Foco é necessário para o bloqueio e não acompanha este pacote.

A opção local dispensa a loja. O modo de desenvolvedor fica no navegador. Não é necessário mudar políticas, habilitar o Modo Desenvolvedor do Windows ou usar privilégios de administrador. Cada perfil exige seleção manual. É possível desativar a extensão ou retirar permissões. O pacote experimental não tem assinatura comercial nem atualização automática.

## Depois da liberação, em ambiente autorizado

1. Confira a origem e a integridade do ZIP. Extraia tudo em uma pasta permanente sob seu controle. Não mova a pasta após registrar a ponte.
2. Na pasta da ponte, dê dois cliques em **registrar-chrome.cmd** ou **registrar-edge.cmd**, sem executar como administrador. Leia o resultado. A ponte fica registrada só na conta atual e recusa um cadastro conflitante. Isso não instala a extensão.
3. No [Chrome](https://developer.chrome.com/docs/extensions/get-started/tutorial/hello-world), abra `chrome://extensions`. No [Edge](https://learn.microsoft.com/en-us/microsoft-edge/extensions/getting-started/extension-sideloading), abra `edge://extensions`. Ative o modo de desenvolvedor do navegador e escolha **Carregar sem compactação**. Selecione a subpasta **extensao** que contém manifest.json.
4. Confira o nome **Foco pessoal** e o ID `akdooheklcliioabjgaccpmgnifhmigk`. Se houver divergência, remova a extensão. Clique no ícone e confira se a ponte responde. Feche e reabra o navegador pelo atalho normal e confira de novo.
5. Para conferir apenas o cadastro, abra **conferir-chrome.cmd** ou **conferir-edge.cmd**. O código 0 confirma o cadastro, 1 indica ausência e 2 indica conflito ou erro. Só uma resposta recente no ícone confirma a comunicação.

No ícone, **?** indica falta de resposta recente, **!** indica permissão pendente ou regras não confirmadas, **ON** indica regras ativas e **OK** indica comunicação sem regras de sites ativas. Confira também o painel. Se a ponte cair, as regras conhecidas têm prazo próprio; a extensão não conhece prorrogações enquanto estiver desconectada. Só após a liberação, atualize manualmente páginas de erro, sem descartar trabalho aberto.

## Dados e permissões

A ponte só recebe um pedido de estado. Ela verifica o processo do serviço e devolve o tempo restante e os domínios ativos. Não recebe histórico nem endereços visitados. A extensão pode pausar mídia e interceptar navegações nos sites da lista. Sites adicionais exigem autorização individual pelo ícone durante uma sessão. A comunicação com a ponte não garante cobertura de todas as abas. O filtro DNS do serviço usa a Cloudflare.

## Remoção

Depois da sessão e da recuperação, remova a extensão em cada perfil. Abra **retirar-chrome.cmd** ou **retirar-edge.cmd** e confira a ausência com o arquivo de conferência correspondente antes de remover o pacote. Preserve a pasta em caso de conflito. Isso não desinstala o serviço nem restaura a rede.

## Limites dos ensaios

A identidade fixa não é assinatura do pacote nem prova de autenticidade do navegador. Os dois manifestos nativos e pedidos de estado são distintos, não há política de instalação forçada. A autorização opcional é para um domínio e seus subdomínios. O navegador pode limitar o acesso efetivo por perfil ou por site. A memória de sessão sobrevive à suspensão do worker, não ao fechamento completo do navegador.

Firefox: o ensaio usa outro manifesto, outra ponte e uma instalação temporária; este pacote MV3 não é uma extensão Firefox assinada. Brave: a compatibilidade com APIs Chromium não é prova de autorização independente; não há host específico nem validação de persistência. Não use o cadastro do Chrome como confirmação para Brave. Os testes Node simulam abas e mensagens, não comprovam reprodução do YouTube, interação com aplicativos da Store nem reinstalação persistente em perfis reais.
