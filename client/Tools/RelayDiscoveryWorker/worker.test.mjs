import assert from 'node:assert/strict';
import { test } from 'node:test';
import worker, { RelayAddress } from './worker.mjs';

const secret = '1'.repeat(64);
const first = 'https://first-relay.trycloudflare.com';
const second = 'https://second-relay.trycloudflare.com';

function createWorker() {
    const records = new Map();
    const state = new RelayAddress({
        storage: {
            get: key => records.get(key),
            put: (key, value) => records.set(key, value),
        },
    });
    const env = {
        RELAY_PUBLISH_TOKEN: secret,
        RELAY_ADDRESS: {
            getByName: () => ({ fetch: (url, options) => state.fetch(new Request(url, options)) })
        }
    };
    return (path, options) => worker.fetch(new Request(`https://test.workers.dev${path}`, options), env);
}

function publish(body, token = secret) {
    return { method: 'PUT', headers: { 'authorization': `Bearer ${token}`, 'content-type': 'text/plain' }, body };
}

test('returns an uncached address and immediately replaces it after an authorized write', async () => {
    const request = createWorker();
    assert.equal((await request('/relay')).status, 404);
    for (const value of [first, second]) {
        const update = await request('/relay', publish(value));
        assert.equal(update.status, 204);
        assert.equal(await update.text(), '');
        const response = await request('/relay');
        assert.equal(response.status, 200);
        assert.equal(response.headers.get('cache-control'), 'no-store');
        assert.match(response.headers.get('content-type'), /^text\/plain/);
        assert.equal(await response.text(), value);
    }
});

test('denies updates with missing or incorrect credentials and preserves the stored address', async () => {
    const request = createWorker();
    await request('/relay', publish(first));
    assert.equal((await request('/relay', { method: 'PUT', body: second })).status, 401);
    assert.equal((await request('/relay', publish(second, '2'.repeat(64)))).status, 401);
    assert.equal(await (await request('/relay')).text(), first);
});

test('rejects other paths, methods, media types, malformed addresses, and oversized writes', async () => {
    const request = createWorker();
    await request('/relay', publish(first));
    assert.equal((await request('/')).status, 404);
    assert.equal((await request('/relay?redirect=1')).status, 404);
    assert.equal((await request('/relay', { method: 'POST' })).status, 405);
    assert.equal((await request('/relay', { ...publish(second), headers: { authorization: `Bearer ${secret}`, 'content-type': 'application/json' } })).status, 415);
    for (const invalid of ['http://first.trycloudflare.com', `${first}/next`, `${first}:443`, 'https://first.trycloudflare.com.other.test', 'https://first.second.trycloudflare.com', 'https://-first.trycloudflare.com', 'https://FIRST.trycloudflare.com', `${first}\n${second}`]) {
        assert.equal((await request('/relay', publish(invalid))).status, 400, invalid);
    }
    assert.equal((await request('/relay', publish('x'.repeat(129)))).status, 413);
    assert.equal(await (await request('/relay')).text(), first);
});
