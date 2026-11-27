import { Buffer } from 'node:buffer';
import { createHash, timingSafeEqual } from 'node:crypto';

// OnlineFrame과 PacketKind의 기존 v35 전송 형식이다.
export const maxPayloadBytes = 1024;
export const maxFrameBytes = maxPayloadBytes + 8;
export const keyBytes = 32;
export const pairTimeout = 5_000;
export const packet = Object.freeze({ sessionEnded: 25, capability: 29, standbyOffer: 30, leave: 31, migration: 32 });

const encoder = new TextEncoder();
const hex64 = /^[0-9a-f]{64}$/;
const controlFields = new Set(['kind', 'count', 'running', 'tick', 'generation', 'final', 'backupNumber',
    'openingPhase', 'openingRemaining']);
const controlKinds = new Set(['state', 'standbyReady', 'readyForActivation', 'checkpoint']);
const terminalCodes = new Set(['reentryUnavailable', 'roomNotFound', 'roomFull', 'alreadyInRoom', 'hostPending',
    'unavailable', 'invalidElement', 'invalidPacket', 'packetTooLarge', 'rateLimited']);

export function bytes(message) {
    if (message instanceof ArrayBuffer) return new Uint8Array(message);
    if (message instanceof Uint8Array) return message;
    return null;
}

export async function sha256Hex(value) {
    const input = typeof value === 'string' ? encoder.encode(value) : value;
    return Buffer.from(await crypto.subtle.digest('SHA-256', input)).toString('hex');
}

export function newProof() {
    const input = crypto.getRandomValues(new Uint8Array(keyBytes));
    return { key: Buffer.from(input).toString('hex'), proof: createHash('sha256').update(input).digest('hex') };
}

export function timingSafeHexEqual(left, right) {
    return typeof left === 'string' && typeof right === 'string' && hex64.test(left) && hex64.test(right) &&
        timingSafeEqual(Buffer.from(left, 'hex'), Buffer.from(right, 'hex'));
}

export function encodeFrame(generation, payload) {
    const frame = new Uint8Array(payload.length + 8);
    new DataView(frame.buffer).setBigUint64(0, BigInt(generation), true);
    frame.set(payload, 8);
    return frame;
}

export function decodeFrame(data) {
    const payload = bytes(data);
    if (!payload || payload.length <= 8 || payload.length > maxFrameBytes) return null;
    const generation = Number(new DataView(payload.buffer, payload.byteOffset, 8).getBigUint64(0, true));
    return Number.isSafeInteger(generation) ? { generation, payload: payload.subarray(8) } : null;
}

export function safeTerminalCode(reason) { return terminalCodes.has(reason) ? reason : ''; }

export function validSessionEnded(payload) {
    if (payload.length !== 122 || (payload[1] !== 1 && payload[1] !== 2)) return false;
    const view = new DataView(payload.buffer, payload.byteOffset, payload.length);
    const owner = view.getBigInt64(2, true);
    if (owner < 1n || owner > 2_147_483_647n) return false;
    for (let offset = 10; offset < 66; offset += 8) {
        const total = view.getBigInt64(offset, true);
        const since = view.getBigInt64(offset + 56, true);
        if (since < 0n || since > total) return false;
    }
    return true;
}

export function parseHostControl(data) {
    if (typeof data !== 'string' || data.length > 512 || encoder.encode(data).length > 512) return null;
    let value;
    try { value = JSON.parse(data); }
    catch (error) { if (error instanceof SyntaxError) return null; throw error; }
    if (!value || !controlKinds.has(value.kind) || Object.keys(value).some((field) => !controlFields.has(field))) return null;
    for (const field of ['count', 'tick', 'generation', 'backupNumber', 'openingPhase', 'openingRemaining']) {
        const number = value[field];
        if (number != null && (!Number.isSafeInteger(number) || number < 0)) return null;
    }
    if (value.running != null && typeof value.running !== 'boolean' ||
        value.final != null && typeof value.final !== 'boolean') return null;
    return value;
}
