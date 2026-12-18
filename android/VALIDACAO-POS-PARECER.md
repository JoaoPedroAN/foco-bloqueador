# Android • critérios prévios à correção

Base pública 05ab12a. Somente Actions, Android 17 descartável. Nenhuma autorização para instalação real. §9.1(c) para A05, produção e A07 suspensas.

* A05-01/02. Conferir nos dois XML a ordem e o controle pai. Distinguir página aberta, ação habilitada e operação concluída. Sem identidade inequívoca preservar a administração de outros apps e o controle do usuário. Registrar o resultado externo sem dispensar a falha.
* A05-03. Com VPN consentida e sessão vigente, terminar a leitura por EOF ou exceção. O controlador deve descartar apenas o leitor atual, fechar uma vez e tentar novamente com intervalo de 5 s. Testar fechamento deliberado, revogação, falhas sucessivas e expiração. Verificar resolução permitida, filtragem e mesmo término.
* A05-04. Observar configuração legítima, reboot, saída, DNS normal e remoção no roteiro externo. Manter a opção de bloquear conexões sem VPN desligada por R4. Não inferir sucesso de passos não alcançados.
* A06-01. Antes, durante e no fim de uma janela, confirmar o fim da união inclusive intervalos contíguos e virada do dia. Alteração que mude o fim exige nova confirmação sem gravar sessão.
* A06-02/03/04. Iniciar sem rede, restaurar, reconectar e conferir duração e acesso permitido. Conferir avisos antes de confirmar, recusa de VPN e edição com teclado aberto. Em erro manter dados e permitir nova tentativa.
* A08-01/02. Criar janela real curta pela UI, sair e aguardar alarme, túnel e liberação sem chamada direta. Distinguir entrega de alarme, execução do Worker e sucesso do serviço. Falhas transitórias devem deixar diagnóstico e repetição limitada. Sem janela não abrir VPN.
* A08-03/04. Conferir os 31 casos, fonte de hora, fuso, transições sazonais, redução pendente e restauração. PROD continua inerte. APK debug serve somente para inspeção.
