const fs = require('node:fs');
const path = require('node:path');
const lista = require('../listas/padrao.json');
const origem = path.resolve(__dirname, '../windows/ExtensaoFirefox');

function manifesto(tipo) {
  if (!['firefox', 'chromium'].includes(tipo)) throw Error('Navegador desconhecido');
  const m = structuredClone(require('../windows/ExtensaoFirefox/manifest.json'));
  const hosts = [...lista.grupos.flatMap(g => g.dominios), 'example.org', 'mdn.github.io'];
  if (hosts.some(h => !/^[a-z0-9-]+(\.[a-z0-9-]+)+$/.test(h))) throw Error('Domínio inválido');
  const permissoes = hosts.map(h => `*://*.${h}/*`);
  m.permissions.push(...permissoes);
  m.content_scripts[0].matches = permissoes;
  if (tipo === 'chromium') {
    // Chave pública descartável: fixa o ID do ensaio, sem chave privada no pacote.
    m.key = 'MIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEAvGeNUX+FTiTgzdyeBUluh+OTu6nva1wnDAiL7aX24QbI4fTP41964LDsUTXbKgzNb9m+Z2z7nuy0/rsIF1F8xLe366+F70olb/VZ0UquMwXSxHQ8xEytjrRiLWNlSVPywKBWPxKCR6yPc0Swl5oweNB5E2p8iIfeiyOs6FEIBQSWRHDCwXC4V6A0IrjKMI2DZMXIbm131vqIKBuueLzb+SxdFyc8185Eb+02stax8GuHGCDH4B3RmjIj5FoxiHxQ/vucnnWSc5lCcVK1IwLvkoOGHmlCDkayrgzeQFvQA/W4iRAPfxWqp+yrbaOrV6c1V5a0EFOgR2oTjuqAzyFN0QIDAQAB';
    m.manifest_version = 3;
    m.permissions = ['nativeMessaging', 'declarativeNetRequestWithHostAccess', 'alarms'];
    m.host_permissions = permissoes;
    m.permissions.push('scripting');
    // O navegador exige uma declaração para origens futuras. Cada pedido
    // real é individual, disparado pelo botão do próprio domínio.
    m.optional_host_permissions = ['*://*/*'];
    m.action = { default_popup: 'acesso.html' };
    m.background = { service_worker: 'chromium.js' };
    delete m.browser_specific_settings;
    delete m.web_accessible_resources;
  }
  return m;
}

module.exports = { manifesto };
if (require.main === module) {
  const tipo = process.argv[2];
  const m = manifesto(tipo);
  const pasta = path.resolve(__dirname, `../extensao-${tipo}`);
  fs.mkdirSync(pasta);
  if (tipo === 'chromium') for (const arquivo of ['chromium.js', 'acesso.html', 'acesso.js'])
    fs.copyFileSync(path.join(origem, arquivo), path.join(pasta, arquivo));
  for (const arquivo of ['bloqueado.html', 'regras.js', 'midia.js', 'rede.js'])
    fs.copyFileSync(path.join(origem, arquivo), path.join(pasta, arquivo));
  fs.writeFileSync(path.join(pasta, 'manifest.json'), JSON.stringify(m, null, 2));
}
