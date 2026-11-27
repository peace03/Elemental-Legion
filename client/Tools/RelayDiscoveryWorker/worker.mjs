import { timingSafeEqual } from 'node:crypto';

const tokenPattern = /^[a-f0-9]{64}$/;
const addressPattern = /^https:\/\/[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.trycloudflare\.com$/;
const maxAddressBytes = 128;
const encoder = new TextEncoder();
const decoder = new TextDecoder('utf-8', { fatal: true, ignoreBOM: true });

function reply(status, address = null) {
    const headers = { 'Cache-Control': 'no-store' };
    if (address !== null) {
        headers['Content-Type'] = 'text/plain; charset=utf-8';
    }

    return new Response(address, { status, headers });
}

function canPublish(request, secret) {
    const authorization = request.headers.get('Authorization') ?? '';
    const prefix = 'Bearer ';
    if (!authorization.startsWith(prefix) || typeof secret !== 'string' ||
        secret.length !== 64 || !tokenPattern.test(secret)) {
        return false;
    }

    const token = authorization.slice(prefix.length);
    return token.length === 64 && tokenPattern.test(token) &&
        timingSafeEqual(encoder.encode(token), encoder.encode(secret));
}

async function readAddress(request) {
    const bytes = new Uint8Array(maxAddressBytes);
    const reader = request.body?.getReader();
    if (!reader) {
        return { error: 400 };
    }

    let length = 0;
    try {
        for (;;) {
            const { done, value } = await reader.read();
            if (done) {
                break;
            }
            if (value.length > bytes.length - length) {
                void reader.cancel().catch(() => {});
                return { error: 413 };
            }
            bytes.set(value, length);
            length += value.length;
        }

        const address = decoder.decode(bytes.subarray(0, length));
        if (address.trim() === address && addressPattern.test(address)) {
            return { address };
        }
    } catch {
        return { error: 400 };
    } finally {
        reader.releaseLock();
    }

    return { error: 400 };
}

export default {
    async fetch(request, env) {
        const url = new URL(request.url);
        if (url.pathname !== '/relay' || url.href.includes('?')) {
            return reply(404);
        }

        if (request.method === 'GET') {
            return env.RELAY_ADDRESS.getByName('current').fetch('https://relay.internal/');
        }

        if (request.method !== 'PUT') {
            return reply(405);
        }

        if (!canPublish(request, env.RELAY_PUBLISH_TOKEN)) {
            return reply(401);
        }

        const contentType = request.headers.get('Content-Type') ?? '';
        if (contentType.split(';', 1)[0].trim().toLowerCase() !== 'text/plain') {
            return reply(415);
        }

        const { address, error } = await readAddress(request);
        if (error) {
            return reply(error);
        }

        return env.RELAY_ADDRESS.getByName('current').fetch('https://relay.internal/', {
            method: 'PUT',
            body: address,
        });
    },
};

export class RelayAddress {
    constructor(ctx) {
        this.storage = ctx.storage;
    }

    async fetch(request) {
        if (request.method === 'GET') {
            const address = await this.storage.get('address');
            return address === undefined ? reply(404) : reply(200, address);
        }

        if (request.method === 'PUT') {
            await this.storage.put('address', await request.text());
            return reply(204);
        }

        return reply(405);
    }
}
