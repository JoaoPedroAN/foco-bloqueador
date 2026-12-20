const lista = document.getElementById('lista');
const fixos = new Set(chrome.runtime.getManifest().host_permissions);
const canal = chrome.runtime.connect({name:'acesso'});
const conexao = document.getElementById('conexao');
if (conexao) {
  const cobertura = document.getElementById('cobertura');
  let ultimo;
  function exibir() {
    const recente = ultimo?.respostaEm > 0 && agora() - ultimo.respostaEm < 10000;
    conexao.textContent = recente ? 'Ponte conectada ao serviço.' : 'Sem resposta recente do serviço.';
    cobertura.textContent = !ultimo?.regrasConfirmadas ? 'Regras não confirmadas.' :
      ultimo.fim <= agora() ? 'Sem bloqueio de sites confirmado.' :
      ultimo.faltam ? `Sites ativos sem permissão: ${ultimo.faltam}.` : 'Regras de navegação aplicadas.';
  }
  canal.onMessage.addListener(msg => { ultimo = msg; exibir(); });
  canal.onDisconnect.addListener(() => { ultimo = null; exibir(); });
  setInterval(exibir, 1000);
}
let anterior;
canal.onMessage.addListener(({dominios, fim}) => {
  const ativos = fim > performance.timeOrigin + performance.now() ? dominios : [];
  const chave = JSON.stringify(ativos);
  if (anterior === chave) return;
  anterior = chave;
  lista.textContent = '';
  for (const d of ativos) {
    if (!/^[a-z0-9-]+(?:\.[a-z0-9-]+)+$/.test(d)) continue;
    const origem = '*://*.' + d + '/*';
    if (fixos.has(origem)) continue;
    const pedido = {origins:[origem]};
    const botao = document.createElement('button');
    lista.append(botao);
    let permitido = false;
    async function mostrar() {
      botao.disabled = true;
      permitido = await chrome.permissions.contains(pedido);
      botao.textContent = (permitido ? 'Retirar acesso a ' : 'Permitir acesso a ') + d;
      botao.disabled = false;
    }
    botao.onclick = async () => {
      try {
        if (permitido) await chrome.permissions.remove(pedido);
        else await chrome.permissions.request(pedido);
        await mostrar();
      } catch { botao.textContent = 'Acesso não confirmado. Confira as permissões.'; }
    };
    mostrar();
  }
  if (!lista.childElementCount) lista.textContent = 'Nenhum site personalizado ativo.';
});
