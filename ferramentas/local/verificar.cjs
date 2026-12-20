// Somente leitura. Não registra a ponte, não executa o serviço nem abre o perfil.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const {spawnSync} = require('node:child_process');
const pasta = path.resolve(process.argv[2]);
const ext = path.join(pasta,'extensao');
const m = JSON.parse(fs.readFileSync(path.join(ext,'manifest.json')));
const origemCorreta = 'chrome-extension://akdooheklcliioabjgaccpmgnifhmigk/';
const exe = path.join(pasta, 'Foco.PonteLocal.exe');
assert.equal(m.manifest_version, 3);
assert.equal(m.background.service_worker,'chromium.js');
assert.equal(m.permissions.includes('storage'), true);
assert.equal(m.permissions.includes('tabs'), true);
assert.deepEqual(m.host_permissions, require('../../listas/padrao.json').grupos
  .flatMap(g => g.dominios.map(d => `*://*.${d}/*`)));
assert.deepEqual(m.content_scripts[0].matches, m.host_permissions);
assert.deepEqual(m.content_scripts[0].js, ['aba.js']);
for (const nome of ['acesso.html','acesso.js','chromium.js','aba.js','regras.js','protegido.html']) {
  const texto = fs.readFileSync(path.join(ext,nome),'utf8');
  assert.equal(texto.includes('foco.piloto'), false);
  if (nome.endsWith('.js')) new vm.Script(texto);
}
for (const navegador of ['chrome','edge']) {
  const name = 'foco.local.' + navegador;
  const ponte = JSON.parse(fs.readFileSync(path.join(pasta, name + '.json')));
  assert.deepEqual(ponte, {name, description:'Foco pessoal', type:'stdio',
    path:'Foco.PonteLocal.exe', allowed_origins:[origemCorreta]});
  const resultado = spawnSync(exe, ['--validar', navegador], {windowsHide:true,timeout:10000});
  assert.equal(resultado.status, 0, resultado.error?.message || resultado.stderr?.toString());
}
for (const [origem,msg] of [['chrome-extension://outra/','estado:chrome'],
    [origemCorreta,'editar'], [origemCorreta,'estado:xxxx'], [origemCorreta,'estado:xxxxxx']]) {
  const dados = Buffer.from(JSON.stringify(msg));
  const tamanho = Buffer.alloc(4);
  tamanho.writeUInt32LE(dados.length);
  const r = spawnSync(exe,[origem],{
    input:Buffer.concat([tamanho,dados]),windowsHide:true,timeout:10000
  });
  assert.equal(r.status,2);
  assert.equal(r.stdout.length,0);
}
console.log('Manifestos Chrome e Edge, identidade, origem e comandos inválidos conferidos.');
