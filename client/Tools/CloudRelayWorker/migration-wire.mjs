import { Readable } from 'node:stream';
import { createBrotliDecompress } from 'node:zlib';
import { packet } from './room-protocol.mjs';

export const ChunkBytes = 32 * 1024;
export const MaxCompressedBytes = 8 * 1024 * 1024;
const MaxExpandedBytes = 32 * 1024 * 1024;
const MaxSnapshotPrefix = 2048;
const MaxHeaderCharacters = 256;
const encoder = new TextEncoder();

export const MigrationPhase = Object.freeze({ None: 0, Recovering: 2, Resyncing: 3, Failed: 4 });

function binary(size) {
    const bytes = new Uint8Array(size);
    return { bytes, view: new DataView(bytes.buffer) };
}

function writeString(view, bytes, offset, value) {
    const data = encoder.encode(value);
    // LiteNetLib의 문자열 길이에는 비어 있지 않을 때만 1이 더해진다.
    view.setUint16(offset, data.length === 0 ? 0 : data.length + 1, true);
    bytes.set(data, offset + 2);
    return offset + 2 + data.length;
}

export function standbyPacket(roomId, key, generation) {
    const { bytes, view } = binary(1 + 2 + 32 + 2 + 64 + 8);
    bytes[0] = packet.standbyOffer;
    const keyOffset = writeString(view, bytes, 1, roomId);
    const generationOffset = writeString(view, bytes, keyOffset, key);
    view.setBigUint64(generationOffset, BigInt(generation), true);
    return bytes;
}

export function migrationPacket(phase, generation, tick, isHost, backupAgeMs, reason) {
    const { bytes, view } = binary(25 + reason.length);
    bytes[0] = packet.migration;
    bytes[1] = phase;
    view.setBigUint64(2, BigInt(generation), true);
    view.setBigInt64(10, BigInt(tick), true);
    bytes[18] = isHost ? 1 : 0;
    view.setInt32(19, backupAgeMs, true);
    writeString(view, bytes, 23, reason);
    return bytes;
}

export function readTransferHeader(text) {
    if (typeof text !== 'string' || text.length > MaxHeaderCharacters) return null;
    // 전송 헤더의 키는 두 개뿐이며, 양쪽 모두 중복 키를 허용하지 않는다.
    const match = /^\s*\{\s*(?:"length"\s*:\s*([1-9][0-9]*)\s*,\s*"sha256"\s*:\s*"([0-9a-f]{64})"|"sha256"\s*:\s*"([0-9a-f]{64})"\s*,\s*"length"\s*:\s*([1-9][0-9]*))\s*\}\s*$/iu.exec(text);
    if (match === null || encoder.encode(text).length > MaxHeaderCharacters) return null;
    const length = Number(match[1] ?? match[4]);
    return length <= MaxCompressedBytes ? { length, sha256: (match[2] ?? match[3]).toLowerCase() } : null;
}

// .NET 형식 1의 앞부분에서 중계에 필요한 방·세대·틱만 확인한다.
// 상세 월드 상태는 권한을 넘겨받는 .NET 방 서버가 적용 전에 검증한다.
export async function readSnapshotMetadata(payload, room) {
    const decoder = new TextDecoder('utf-8', { fatal: true });
    const stream = Readable.from([payload]).pipe(createBrotliDecompress({ chunkSize: ChunkBytes }));
    let expanded = 0;
    let prefix = '';
    let tail = '';
    for await (const chunk of stream) {
        expanded += chunk.byteLength;
        if (expanded > MaxExpandedBytes) throw new Error('invalidPacket');
        const text = decoder.decode(chunk, { stream: true });
        if (prefix.length < MaxSnapshotPrefix) prefix += text.slice(0, MaxSnapshotPrefix - prefix.length);
        tail = text.trimEnd().at(-1) ?? tail;
    }
    tail = decoder.decode().trimEnd().at(-1) ?? tail;
    if (tail !== '}') throw new Error('invalidPacket');

    const header = /^\{"Format":1,"Version":([0-9]+),"DataHash":"([0-9a-f]{64})","RoomId":"([0-9a-f]{32})","Generation":([0-9]+),"BackupNumber":([0-9]+),"Tick":([0-9]+),"Title":("(?:[^"\\\u0000-\u001f]|\\.)*"),"MinimumPlayers":([0-9]+),"Capacity":([0-9]+),/u.exec(prefix);
    if (header === null || Number(header[1]) !== room.version || header[2] !== room.dataHash || header[3] !== room.info.id ||
        Number(header[4]) !== room.generation || JSON.parse(header[7]) !== room.info.title ||
        Number(header[8]) !== room.info.minimumPlayers || Number(header[9]) !== room.info.capacity) throw new Error('invalidPacket');

    const generation = Number(header[4]);
    const number = Number(header[5]);
    const tick = Number(header[6]);
    if (!Number.isSafeInteger(generation) || generation < 1 || !Number.isSafeInteger(number) || number < 1 ||
        !Number.isSafeInteger(tick) || tick < 0) throw new Error('invalidPacket');
    return { generation, number, tick };
}
