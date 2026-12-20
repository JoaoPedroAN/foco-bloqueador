const situacao = document.getElementById('conexao');
let ultimaResposta = 0;
function mostrarConexao() {
  const idade = Date.now() - ultimaResposta;
  situacao.textContent = ultimaResposta && idade >= 0 && idade < 10000
    ? 'Ponte conectada ao serviço do Foco.'
    : 'Sem resposta recente do Foco. A proteção pode estar incompleta.';
}
canal.onMessage.addListener(({respostaEm}) => {
  ultimaResposta = respostaEm ?? 0;
  mostrarConexao();
});
canal.onDisconnect.addListener(() => { ultimaResposta = 0; mostrarConexao(); });
setInterval(mostrarConexao, 1000);
