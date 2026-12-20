// Somente leitura. Não registra a ponte, não executa o serviço nem abre o perfil.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const {spawnSync} = require('node:child_process');
const pasta = path.resolve(process.argv[2]);
const ext = path.join(pasta,'extensao');
const m = JSON.parse(fs.readFileSync(path.join(ext,'manifest.json')));
const ponte = JSON.parse(fs.readFileSync(path.join(pasta,'foco.local.json')));
assert.equal(m.manifest_version, 3);
assert.equal(ponte.name,'foco.local');
assert.equal(ponte.path,'Foco.PonteLocal.exe');
assert.deepEqual(ponte.allowed_origins,['chrome-extension://akdooheklcliioabjgaccpmgnifhmigk/']);
assert.equal(m.host_permissions.some(p=>/example\.org|mdn\.github\.io|drive\.google\.com/.test(p)),false);
assert.deepEqual(m.content_scripts[0].matches, m.host_permissions);
for (const nome of [m.action.default_popup, m.background.service_worker, ...m.content_scripts[0].js,'acesso.js','rede.js']) {
  const texto = fs.readFileSync(path.join(ext,nome),'utf8');
  assert.equal(texto.includes('foco.piloto'),false);
  if (nome.endsWith('.js')) new vm.Script(texto);
  if (nome === 'rede.js') {
    assert.match(texto,/connectNative\('foco\.local'\)/);
    assert.match(texto,/respostaEm: Date\.now/);
  }
}
let receber, desconectar, verificar, agora = 50000;
const indicador = {};
vm.runInNewContext(fs.readFileSync(path.join(__dirname,'conexao.js'),'utf8'), {
  canal:{onMessage:{addListener:f=>receber=f},onDisconnect:{addListener:f=>desconectar=f}},
  document:{getElementById:()=>indicador}, Date:{now:()=>agora},setInterval:f=>verificar=f
});
receber({});
assert.match(indicador.textContent,/Sem resposta/);
receber({respostaEm:agora});
assert.match(indicador.textContent,/conectada/);
agora+=10001;
verificar();
assert.match(indicador.textContent,/Sem resposta/);
receber({respostaEm:agora});
desconectar();
assert.match(indicador.textContent,/Sem resposta/);
for (const [origem,msg] of [['chrome-extension://outra/','estado'],[ponte.allowed_origins[0],'editar']]) {
  const dados = Buffer.from(JSON.stringify(msg));
  const tamanho = Buffer.alloc(4);
  tamanho.writeUInt32LE(dados.length);
  const r = spawnSync(path.join(pasta,ponte.path),[origem],{
    input:Buffer.concat([tamanho,dados]),windowsHide:true,timeout:10000
  });
  assert.equal(r.status,2);
  assert.equal(r.stdout.length,0);
}
console.log('Manifestos, estado de conexão, origem não autorizada e comando inválido conferidos.');
