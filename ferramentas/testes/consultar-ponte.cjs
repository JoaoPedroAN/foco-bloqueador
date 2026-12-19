const assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
assert.equal(process.env.RUNNER_ENVIRONMENT, 'github-hosted');
const dados = Buffer.from(JSON.stringify('estado'));
const tamanho = Buffer.alloc(4);
tamanho.writeUInt32LE(dados.length);
const r = spawnSync(process.argv[2], ['piloto@foco.invalid'], {
  input: Buffer.concat([tamanho, dados]), timeout: 12000, windowsHide: true
});
assert.equal(r.status, 0, `Ponte: saída ${r.status}, bytes=${r.stdout?.length}`);
assert.equal(r.stdout.readUInt32LE(), r.stdout.length - 4);
const estado = JSON.parse(r.stdout.subarray(4));
assert.deepEqual(Object.keys(estado).sort(), ['dominios','restanteMs']);
assert.ok(Array.isArray(estado.dominios) && Number.isFinite(estado.restanteMs));
process.stdout.write(JSON.stringify(estado));
