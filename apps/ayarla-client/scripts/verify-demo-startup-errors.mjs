// Narrow, explicitly approved regression check. No app server, SQL or network.
import assert from 'node:assert/strict';
import fs from 'node:fs';
import vm from 'node:vm';

import ts from 'typescript';

const source = fs.readFileSync(new URL('../src/services/demo/demo-errors.ts', import.meta.url), 'utf8');
const { outputText } = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 } });
const context = { exports: {} };
vm.runInNewContext(outputText, context, { timeout: 1000 });
const message = context.exports.demoStartupFailureMessage;
assert.match(message(503, 'demo-capacity'), /8 ziyaret/);
assert.match(message(503, 'demo-pool-preparing'), /hazırlanıyor/);
assert.doesNotMatch(message(503, 'demo-pool-preparing'), /şu an dolu/);
assert.match(message(503, null), /geçici olarak kullanılamıyor/);
assert.match(message(502, null), /sunucusunda bir sorun/);
assert.match(message(429, null), /Çok fazla ziyaret isteği/);
assert.doesNotMatch(message(400, null), /şu an dolu/);
process.stdout.write('Seven scoped startup-error assertions passed. No general suite, server, SQL or network was used.\n');
