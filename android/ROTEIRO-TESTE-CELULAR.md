# A07 · Samsung One UI 9

**Bloqueado.** Este roteiro é preparatório. Não instalar o APK DEV nem usar o celular enquanto persistirem as pendências de A05, A06 e A08. A prova em emulador não valida o Samsung.

## Pré-condições

Após liberação, com o proprietário presente, registrar versão do Android, One UI, SHA, origem e assinatura do APK de produção. Reservar tempo para o teste e recuperação, sem compromissos que dependam do aparelho. Garantir que telefone, mensagens e apps essenciais estejam livres. Anotar configurações iniciais, VPN e DNS. Interromper antes da sessão se houver VPN corporativa, DNS incompatível ou proteção faltando. Não substituir outra VPN sem consentimento.

## Instalação e configuração acompanhadas

1. Liberar temporariamente a origem do instalador conforme o plano, conferir o pacote e revogar essa liberação depois. Se o sistema impedir a instalação, registrar a mensagem e parar.
2. Verificar o checklist e registrar cada retorno. Se necessário, conferir Informações do app, menu e Permitir configurações restritas. Ativar Acessibilidade, administrador, notificações, isenção de bateria e acesso a alarmes. Conferir Manutenção do aparelho e apps suspensos. Autorizar a VPN explicitamente por último. Confirmar que isso sozinho não inicia sessão.
3. Com depuração temporária em computador autorizado, registrar apenas trechos pertinentes de adb shell dumpsys accessibility, dumpsys activity services br.foco.bloqueador, dumpsys connectivity e dumpsys alarm. Remover identificadores, redes, notificações e dados pessoais das evidências. Não publicar dumps brutos.

## Sessão de dez minutos

Sem agenda sobreposta, testar antes um app e site da lista e controles livres. Revisar término, voltar sem confirmar e verificar ausência de túnel. Confirmar novamente e comparar horário, contagem e notificação. Medir abertura de app, site e controles, retorno da tela apagada, tentativas de acesso às proteções e restrições de edição. Registrar diferenças de nomes e telas da Samsung, inclusive Pasta Segura se disponível. Não executar desinstalação nem parada forçada como forma de sair da sessão.

## Fim, falhas e recuperação

No horário combinado confirmar ausência de túnel e bloqueio, acesso aos mesmos apps e sites, edição da lista, configurações e desativação do administrador. Se qualquer proteção falhar ou o bloqueio persistir, não iniciar outra sessão. Registrar estado e horário, usar o procedimento de recuperação previamente validado no emulador e só retomar após corrigir e testar ali. Restaurar escolhas anteriores, revogar depuração USB e autorizações temporárias. Arquivar checklist por cenário com resultado observado e capturas revisadas. Nenhum resultado físico foi coletado.
