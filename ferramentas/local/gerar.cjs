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
m.host_permissions = m.host_permissions.filter(p => !['*://*.example.org/*','*://*.mdn.github.io/*'].includes(p));
m.content_scripts[0].matches = m.host_permissions;
const gravar = (arquivo, dados) => fs.writeFileSync(arquivo, JSON.stringify(dados,null,2), {flag:'wx'});
gravar(path.join(ext,'manifest.json'),m);
gravar(path.join(pasta,'foco.local.json'), {name:'foco.local',description:'Foco pessoal',type:'stdio',
  path:'Foco.PonteLocal.exe',allowed_origins:['chrome-extension://'+id+'/']});
for (const nome of ['regras.js','midia.js','rede.js','chromium.js','acesso.html','acesso.js']) {
  const texto = fs.readFileSync(path.join(__dirname,'../../windows/ExtensaoFirefox',nome),'utf8');
  let saida = texto.replace("'foco.piloto'","'foco.local'");
  if (nome === 'rede.js') saida = saida.replace('estado = { fim: restanteMs', 'estado = { respostaEm: Date.now(), fim: restanteMs');
  if (nome === 'acesso.html') saida = saida.replace('<h2>', '<p id="conexao" role="status">Aguardando o serviço…</p><h2>');
  if (nome === 'acesso.js') saida += '\n' + fs.readFileSync(path.join(__dirname,'conexao.js'),'utf8');
  fs.writeFileSync(path.join(ext,nome),saida);
}
fs.copyFileSync(path.join(__dirname,'LEIA-ME.md'),path.join(pasta,'LEIA-ME.md'));
