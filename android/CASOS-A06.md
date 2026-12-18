# A06 · Critérios reproduzíveis

Consolidação da rodada 3. O escopo segue limitado ao DEV, sem instalação real.

- Com a tela inicial livre, conferir permissões e orientação das configurações restritas. Somente o toque em Continuar para VPN após o aviso pode preparar a configuração. Negar deve deixar a pendência visível e permitir nova tentativa. Conceder não inicia a sessão. Ao sair ou recriar, voltar ao estado desconhecido e permitir conferir novamente.
- Com DNS compatível, VPN conferida e Acessibilidade ligada, escolher de 1 a 5 minutos. Administrador e bateria ausentes geram avisos no DEV. Na produção o início permanece impedido. Cancelar deixa a sessão inativa. Confirmar deve persistir o mesmo minuto exibido. Se virar o minuto antes da gravação, recusar e renovar a confirmação. Sem rede, avisar sobre a estimativa local e preservar a duração monotônica após a reconexão.
- Durante o bloqueio, ver contagem decrescente, sem parada manual. Adicionar domínio ou pacote aplica a mudança. Remoção e desativação ficam impedidas. Ao expirar, a VPN sai, a edição volta e é possível remover o item. Em caso de erro de gravação informar e permitir tentar novamente.
