const fs = require('node:fs');
const path = require('node:path');
const lista = require('../listas/padrao.json');
const origem = path.resolve(__dirname, '../windows/ExtensaoFirefox');

function manifesto(tipo) {
  if (tipo !== 'firefox') throw Error('Navegador desconhecido');
  const m = structuredClone(require('../windows/ExtensaoFirefox/manifest.json'));
  const hosts = [...lista.grupos.flatMap(g => g.dominios), 'example.org', 'mdn.github.io'];
  if (hosts.some(h => !/^[a-z0-9-]+(\.[a-z0-9-]+)+$/.test(h))) throw Error('Domínio inválido');
  const permissoes = hosts.map(h => `*://*.${h}/*`);
  m.permissions.push(...permissoes);
  m.content_scripts[0].matches = permissoes;
  return m;
}

module.exports = { manifesto };
if (require.main === module) {
  const tipo = process.argv[2];
  const m = manifesto(tipo);
  const pasta = path.resolve(__dirname, `../extensao-${tipo}`);
  fs.mkdirSync(pasta);
  for (const arquivo of ['bloqueado.html', 'regras.js', 'midia.js', 'rede.js'])
    fs.copyFileSync(path.join(origem, arquivo), path.join(pasta, arquivo));
  fs.writeFileSync(path.join(pasta, 'manifest.json'), JSON.stringify(m, null, 2));
}
