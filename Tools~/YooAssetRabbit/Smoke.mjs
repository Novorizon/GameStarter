import { spawn } from 'node:child_process';
import { createHash } from 'node:crypto';
import { createReadStream } from 'node:fs';
import { mkdir, readFile, stat } from 'node:fs/promises';
import { createServer } from 'node:http';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { Transform } from 'node:stream';
import assert from 'node:assert/strict';

const root = fileURLToPath(new URL('../../Artifacts/YooAssetRabbit/', import.meta.url));
const player = join(root, 'PC-0.0.1', 'GameStarter.exe');
const results = join(root, 'Smoke', String(Date.now()));
const playerHash = async () => createHash('sha256').update(await readFile(player)).digest('hex');
const initialHash = await playerHash();
let track = 'Baseline';
const requests = [];

const server = createServer(async (request, response) => {
    const name = new URL(request.url, 'http://localhost').pathname.slice(1);
    if (!/^[a-zA-Z0-9._-]+\.(bundle|bytes|hash|version)$/.test(name)) {
        response.writeHead(404).end();
        return;
    }
    const file = join(root, `CDN-${track}`, name);
    try {
        const item = await stat(file);
        requests.push({ track, name });
        response.writeHead(200, { 'Content-Length': item.size, 'Cache-Control': 'no-store' });
        const bytes = createReadStream(file, { highWaterMark: 256 * 1024 });
        response.on('close', () => bytes.destroy());
        if (name.endsWith('.bundle')) {
            const delay = new Transform({
                transform(chunk, encoding, callback) {
                    setTimeout(() => callback(null, chunk), 35);
                },
            });
            bytes.pipe(delay).pipe(response);
        } else {
            bytes.pipe(response);
        }
    } catch {
        response.writeHead(404).end();
    }
});

await new Promise((resolve, reject) => {
    server.once('error', reject);
    server.listen(0, '127.0.0.1', resolve);
});
const endpoint = `http://127.0.0.1:${server.address().port}/`;

async function run(label, version, variant, source, cdn = endpoint) {
    const directory = join(results, label);
    await mkdir(directory, { recursive: true });
    const logPath = join(directory, 'Player.log');
    const exitCode = await new Promise((resolve, reject) => {
        const child = spawn(player, ['-logFile', logPath, '-rabbit-cdn', cdn, '-rabbit-smoke', directory]);
        const timeout = setTimeout(() => {
            child.kill();
            reject(new Error(`Player timed out. See ${logPath}`));
        }, 90_000);
        child.once('error', error => {
            clearTimeout(timeout);
            reject(error);
        });
        child.once('exit', code => {
            clearTimeout(timeout);
            resolve(code);
        });
    });
    const log = await readFile(logPath, 'utf8');
    const ready = `RABBIT_READY source=${source} version=${version}`;
    const login = `RABBIT_LOGIN app=0.0.1 resources=${version}`;
    const model = `RABBIT_MODEL version=${version} scene=RabbitShowcase path=Assets/RabbitTest/Models/${variant}/Rabbit.prefab`;
    assert.equal(exitCode, 0, log);
    assert(log.includes(ready) && log.indexOf(ready) < log.indexOf(login) && log.indexOf(login) < log.indexOf(model), log);
    assert(!log.includes('RABBIT_ERROR'), log);
    const loginImage = await readFile(join(directory, 'login.png'));
    const modelImage = await readFile(join(directory, 'model.png'));
    assert(!loginImage.equals(modelImage), 'The player must render two distinct screens');
    console.log(log.split(/\r?\n/).filter(line => line.startsWith('RABBIT_')).join('\n'));
    return { log, directory };
}

try {
    await run('baseline', '0.0.1', 'Warrior', 'cdn');
    assert(!requests.some(request => request.name.endsWith('.bundle')), 'The baseline should use its built-in bundles');
    track = 'Patch';
    const firstPatchRequest = requests.length;
    const patch = await run('patch', '0.0.2', 'Mage', 'cdn');
    assert(requests.slice(firstPatchRequest).some(request => request.name.endsWith('.bundle')));
    assert((await stat(join(patch.directory, 'download.png'))).size > 0);
    const firstCacheRequest = requests.length;
    await run('cached', '0.0.2', 'Mage', 'cdn');
    assert(!requests.slice(firstCacheRequest).some(request => request.name.endsWith('.bundle')), 'A second launch must reuse the downloaded bundles');
    track = 'Unavailable';
    await run('cached-offline', '0.0.2', 'Mage', 'cache');
    await run('builtin-offline', '0.0.1', 'Warrior', 'builtin', `${endpoint}missing/`);
    assert.equal(await playerHash(), initialHash);
    console.log(`Executable SHA-256 ${initialHash}\nEvidence ${results}`);
} finally {
    server.close();
}
