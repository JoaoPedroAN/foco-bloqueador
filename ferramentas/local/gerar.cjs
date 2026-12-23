const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const {manifesto} = require('../extensao.cjs');
const key = 'MIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEAtlymEDCsIzWoO56xwrOXWTZzY+SzNHKaFfpwJ4xzm4NHTYDXAHOfpiMjQpphWotb2grUifHO3HzwKWI8NjlKQhqxGqe6ZUw4Sia2vEDj7QSKWXHdw3D1y6GVWN0ll1LSN/r/SkLSwb+PmNzuTDXSJz7L72cpH1JWlWci8XcaPNsyMYsE15GzXXwogqXlM9NZ1USTaNXmY6FzRqbI5VDPxGtMqLzCrnJypU30CnhkA/Z1chBwQIaiBxnQLt1D40kbpsUHVa135iMq4avHGoU2S1qAGNIhOrkwfu3viMn70EztTxbKMAc0ZCw6F6LXUrbYRluD+Ja/aFggkTo5jNnkZQIDAQAB';
const id = crypto.createHash('sha256').update(Buffer.from(key,'base64')).digest('hex')
  .slice(0,32).replace(/./g,h=>String.fromCharCode(97+parseInt(h,16)));
if (id !== 'akdooheklcliioabjgaccpmgnifhmigk') throw Error('Identidade divergente');
const pasta = path.resolve(process.argv[2]);
const ext = path.join(pasta, 'extensao');
fs.mkdirSync(ext, {recursive:false});
const m = manifesto('chromium');
m.name = 'Foco pessoal';
m.key = key;
m.version = '0.6';
m.permissions.push('storage', 'tabs');
m.host_permissions = m.host_permissions.filter(p => !['*://*.example.org/*','*://*.mdn.github.io/*'].includes(p));
m.content_scripts[0].matches = m.host_permissions;
m.content_scripts[0].js = ['aba.js'];
const gravar = (arquivo, dados) => fs.writeFileSync(arquivo, JSON.stringify(dados,null,2), {flag:'wx'});
gravar(path.join(ext,'manifest.json'),m);
for (const navegador of ['chrome','edge']) {
  const name = 'foco.local.' + navegador;
  for (const acao of ['registrar','retirar','conferir']) {
    const linhas = ['@echo off','setlocal DisableDelayedExpansion',
      `"%~dp0Foco.PonteLocal.exe" --${acao} ${navegador} --silencioso`,
      'set "codigo=%errorlevel%"','pause','exit /b %codigo%',''];
    fs.writeFileSync(path.join(pasta, `${acao}-${navegador}.cmd`), linhas.join('\r\n'), {flag:'wx'});
  }
  gravar(path.join(pasta, name + '.json'), {name,description:'Foco pessoal',type:'stdio',
    path:'Foco.PonteLocal.exe',allowed_origins:['chrome-extension://'+id+'/']});
}
const compartilhado = nome => fs.readFileSync(path.join(__dirname,'../../windows/ExtensaoFirefox',nome),'utf8');
const escrever = (nome, texto) => fs.writeFileSync(path.join(ext, nome), texto, {flag:'wx'});
escrever('regras.js', compartilhado('regras.js'));
// Uma aba pode já ter o script estático, receber uma permissão opcional e
// ainda ser encontrada na busca de abas abertas. Somente um receptor por frame.
escrever('aba.js', `(() => {
if (globalThis.focoInstalado) return;
globalThis.focoInstalado = true;
${compartilhado('regras.js')}
${compartilhado('midia.js')}
})();`);
escrever('acesso.html', compartilhado('acesso.html')
  .replace('<h2>', '<p id="conexao" role="status">Aguardando o serviço…</p><p id="cobertura"></p><h2>')
  .replace('<script src="acesso.js">', '<script src="regras.js"></script><script src="acesso.js">'));
escrever('acesso.js', compartilhado('acesso.js'));
escrever('protegido.html', `<!doctype html>
<html lang="pt-BR">
<head>
<meta charset="utf-8">
<title>Foco pessoal — Extensões protegidas</title>
<style>
  body { margin: 0; min-height: 100vh; display: grid; place-items: center; background: #15171A; color: #E9EAEE; font: 16px/1.5 system-ui, -apple-system, sans-serif; }
  main { max-width: 480px; margin: 24px; padding: 32px; background: #202327; border: 1px solid #383C40; border-radius: 16px; }
  h1 { margin: 0 0 12px; font-size: 22px; color: #D4EE5E; }
  p { margin: 0; color: #ACB3BF; }
</style>
</head>
<body>
<main>
  <h1>Foco pessoal — Extensões protegidas</h1>
  <p>O gerenciamento de extensões está bloqueado enquanto há uma sessão ou horário de foco ativo. O acesso volta automaticamente ao término.</p>
</main>
</body>
</html>
`);
fs.copyFileSync(path.join(__dirname,'chromium.js'),path.join(ext,'chromium.js'));
fs.copyFileSync(path.join(__dirname,'LEIA-ME.md'),path.join(pasta,'LEIA-ME.md'));
