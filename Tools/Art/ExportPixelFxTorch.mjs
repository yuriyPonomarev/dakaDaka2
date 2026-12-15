import { execFileSync } from 'node:child_process';
import { readFile, copyFile } from 'node:fs/promises';
import { dirname, join, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';

const [, , checkout, output] = process.argv;
if (!checkout || !output) throw new Error('Provide the pinned pixelfx checkout and an export directory.');
const root = resolve(checkout);
const pinned = '5294518ce7c72e48b6100a744596e0acf57f2826';
if (execFileSync('git', ['-C', root, 'rev-parse', 'HEAD'], { encoding: 'utf8' }).trim() !== pinned)
  throw new Error(`Expected pixelfx ${pinned}`);
const original = join(root, 'src', 'fx', 'fire', 'torch.js');
let code = (await readFile(original, 'utf8')).replace(/\r\n/g, '\n');
const changes = [
  ['  const fl0 = 0.74 + 0.16 * NL(t, 7.3, S + 1) + 0.1 * NL(t, 19, S + 2);\n  plate(p, I, H, fl0);\n  handle(p, W);\n  ring(p, I, H, fl0);\n', ''],
  ['    mid: () => wrap(p, W, I, H, t),\n', ''],
  ['glowR: 48, glow: 1.25', 'glowR: 14, glow: 0.65'],
];
for (const [before, after] of changes) {
  if (!code.includes(before)) throw new Error('Unexpected pixelfx torch source');
  code = code.replace(before, after);
}
code = code.replace(/from "(\.[^"]+)"/g, (_, relative) => `from "${pathToFileURL(resolve(dirname(original), relative)).href}"`);
const mod = await import(`data:text/javascript;base64,${Buffer.from(code).toString('base64')}`);
const { renderFrames, spriteSheet, save } = await import(pathToFileURL(join(root, 'tools', 'lib', 'fxlib.mjs')));
const effect = { id: 'fire/torch', mod, meta: mod.meta };
const frames = renderFrames(effect, { bg: 'none' });
const sheet = spriteSheet(effect, frames, 'torch-flame');
sheet.json.meta.pixelfx.pivot = [mod.meta.origin[0], mod.meta.origin[1] - 16];
sheet.json.meta.pixelfx.upstreamCommit = pinned;
save(join(output, 'torch-flame.png'), sheet.png);
save(join(output, 'torch-flame.json'), JSON.stringify(sheet.json, null, 2));
await copyFile(join(root, 'LICENSE'), join(output, 'LICENSE.txt'));
console.log(`Exported ${frames.n} flame-only frames to ${output}`);
