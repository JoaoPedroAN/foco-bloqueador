# Foco pessoal para Chrome e Edge no Windows x64

**W11 bloqueada. Não instale no notebook de estudo.** Esta pasta contém a extensão e sua ponte de leitura. O serviço de produção do Foco é necessário para o bloqueio e não acompanha este pacote.

A opção local dispensa a loja. O modo de desenvolvedor fica no navegador. Não é necessário mudar políticas, habilitar o Modo Desenvolvedor do Windows ou usar privilégios de administrador. Cada perfil exige seleção manual. É possível desativar a extensão ou retirar permissões. O pacote experimental não tem assinatura comercial nem atualização automática.

## Depois da liberação, em ambiente autorizado

1. Confira a origem e a integridade do ZIP. Extraia tudo em uma pasta permanente sob seu controle. Não mova a pasta após registrar a ponte.
2. Abra o PowerShell nessa pasta. Para Chrome, use `.\Foco.PonteLocal.exe --registrar chrome`. Para Edge, use `.\Foco.PonteLocal.exe --registrar edge`. A ponte fica registrada só na conta atual e recusa um cadastro conflitante.
3. No [Chrome](https://developer.chrome.com/docs/extensions/get-started/tutorial/hello-world), abra `chrome://extensions`. No [Edge](https://learn.microsoft.com/en-us/microsoft-edge/extensions/getting-started/extension-sideloading), abra `edge://extensions`. Ative o modo de desenvolvedor do navegador e escolha **Carregar sem compactação**. Selecione a subpasta **extensao** que contém manifest.json.
4. Confira o nome **Foco pessoal** e o ID `akdooheklcliioabjgaccpmgnifhmigk`. Se houver divergência, remova a extensão. Clique no ícone e confira se a ponte responde. Feche e reabra o navegador pelo atalho normal e confira de novo.
5. Para conferir apenas o cadastro, use `.\Foco.PonteLocal.exe --conferir chrome` ou troque o último argumento por `edge`. O código 0 confirma o cadastro, 1 indica ausência e 2 indica conflito ou erro. Só uma resposta recente no ícone confirma a comunicação.

## Dados e permissões

A ponte só recebe um pedido de estado. Ela verifica o processo do serviço e devolve o tempo restante e os domínios ativos. Não recebe histórico nem endereços visitados. A extensão pode pausar mídia e interceptar navegações nos sites da lista. Sites adicionais exigem autorização individual pelo ícone durante uma sessão. A comunicação com a ponte não garante cobertura de todas as abas. O filtro DNS do serviço usa a Cloudflare.

## Remoção

Depois da sessão e da recuperação, remova a extensão em cada perfil. Use `.\Foco.PonteLocal.exe --retirar chrome` ou o equivalente para Edge. Confira a ausência dos registros com `--conferir` antes de apagar a pasta. Preserve a pasta em caso de conflito. Isso não desinstala o serviço nem restaura a rede.
