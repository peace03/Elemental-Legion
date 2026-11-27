import { strict as assert } from 'node:assert';
import { test } from 'node:test';
import { brotliCompressSync } from 'node:zlib';
import { HostMigration } from './migration.mjs';
import { MigrationPhase as Phase, migrationPacket, standbyPacket } from './migration-wire.mjs';
import { decodeFrame, encodeFrame, newProof, packet, sha256Hex } from './room-protocol.mjs';
import { RoomRelay } from './room-state.mjs';

const id = 'a'.repeat(32);
const dataHash = 'e'.repeat(64);
const title = '승계 "연결" 확인';
const creator = { id: 'b'.repeat(32), nickname: '방장' };
const guest = { id: 'c'.repeat(32), nickname: '참가자' };
const anotherGuest = { id: 'd'.repeat(32), nickname: '두 번째 참가자' };

class TestSocket {
    events = new Map();
    sent = [];
    readyState = 1;

    addEventListener(event, listener) { this.events.set(event, listener); }
    receive(data) { return this.events.get('message')({ data }); }
    send(data) { assert.equal(this.readyState, 1); this.sent.push(data); }
    close(code, reason) {
        if (this.readyState !== 1) return;
        this.readyState = 3;
        this.closed = { code, reason };
        this.events.get('close')({ code, reason });
    }

    control(kind) { return this.sent.filter(value => typeof value === 'string' && value.startsWith('{')).map(value => JSON.parse(value)).findLast(value => value.kind === kind); }
}

const rawKey = key => new Uint8Array(Buffer.from(key, 'hex'));
const state = (generation, count, running = false, tick = 0) => JSON.stringify({ kind: 'state', generation, count, running, tick });
const control = (kind, generation, fields) => JSON.stringify({ kind, generation, ...fields });

function lastStandbyKey(socket) {
    const offer = socket.sent.map(decodeFrame).findLast(value => value?.payload[0] === packet.standbyOffer);
    const keyOffset = 1 + 2 + id.length + 2;
    return new TextDecoder().decode(offer.payload.subarray(keyOffset, keyOffset + 64));
}

function notices(socket) {
    return socket.sent.map(decodeFrame).filter(value => value?.payload[0] === packet.migration).map(({ generation, payload }) => {
        const view = new DataView(payload.buffer, payload.byteOffset, payload.byteLength);
        return { generation, phase: payload[1], next: Number(view.getBigUint64(2, true)),
            tick: Number(view.getBigInt64(10, true)), host: payload[18] === 1, reason: new TextDecoder().decode(payload.subarray(25)) };
    });
}

async function startRoom(t, guests = [guest]) {
    const listings = [];
    const closedRooms = [];
    let time = 100_000;
    const relay = new RoomRelay({ DIRECTORY: { getByName: () => ({
        publish: async (room, owner) => { listings.push({ room, owner }); return true; },
        endRoom: async roomId => { closedRooms.push(roomId); },
    }) } }, HostMigration, () => time);
    const proof = newProof();
    assert.deepEqual(relay.reserve({
        room: { id, title, minimumPlayers: 2, capacity: 4, count: 0, running: false, persistent: false, playerHosted: true, passwordRequired: false },
        creator, hostProof: proof.proof, dataHash, version: 35, expiresAt: time + 30_000,
        passwordDigest: null, passwordSalt: null,
    }), { ok: true });
    const hostKey = proof.key;
    t.after(() => relay.closeRoom('roomClosed'));

    function socket(role) {
        const value = new TestSocket();
        relay.attachSocket(value, role);
        return value;
    }

    async function join(account, host) {
        const ticket = await relay.issueTicket({ account, startElement: 1, ip: 'test', password: null });
        assert.ok(ticket.ticket);
        const player = socket('play');
        await player.receive(rawKey(ticket.ticket));
        const { bridgeKey } = host.control('peer');
        const bridge = socket('bridge');
        await bridge.receive(rawKey(bridgeKey));
        return { player, bridge };
    }

    const host = socket('host');
    await host.receive(rawKey(hostKey));
    await host.receive(state(1, 0));
    const owner = await join(creator, host);
    await host.receive(state(1, 1));
    const players = [];
    for (const identity of guests) {
        const joined = await join(identity, host);
        await joined.player.receive(encodeFrame(1, new Uint8Array([packet.capability, 1])));
        players.push(joined);
    }
    await host.receive(state(1, 1 + guests.length));

    async function standby(player, generation = 2) {
        const key = lastStandbyKey(player);
        const candidate = socket('standby');
        await candidate.receive(rawKey(key));
        assert.equal(candidate.control('ready')?.generation, generation);
        await candidate.receive(control('standbyReady', generation));
        return { candidate, key };
    }

    async function upload(key) {
        const endpoint = socket('migration/upload');
        await endpoint.receive(rawKey(key));
        return endpoint;
    }

    async function advance(milliseconds) { time += milliseconds; relay.sweep(time); }
    return { relay, host, socket, standby, upload, join, advance, owner, players, hostKey, listings, closedRooms };
}

async function sendBackup(socket, { generation = 1, number = 1, tick = 0, badDigest = false } = {}) {
    const snapshot = JSON.stringify({ Format: 1, Version: 35, DataHash: dataHash, RoomId: id,
        Generation: generation, BackupNumber: number, Tick: tick, Title: title, MinimumPlayers: 2, Capacity: 4,
        AiCount: 0, Members: [], World: null, Chat: {} });
    const payload = brotliCompressSync(snapshot);
    const sha256 = badDigest ? '0'.repeat(64) : await sha256Hex(payload);
    await socket.receive(JSON.stringify({ length: payload.length, sha256 }));
    await socket.receive(new Uint8Array(payload));
    await socket.receive(new Uint8Array(0));
    return payload;
}

function downloaded(socket, payload) {
    const { length } = JSON.parse(socket.sent.at(-3));
    assert.equal(length, payload.length);
    assert.deepEqual(Buffer.from(socket.sent.at(-2)), payload);
    assert.equal(socket.sent.at(-1).length, 0);
}

test('encodes the .NET LiteNetLib v35 migration messages', () => {
    const offer = Buffer.from(standbyPacket(id, 'b'.repeat(64), 2));
    assert.equal(offer.toString('hex'), '1e2100' + '61'.repeat(32) + '4100' + '62'.repeat(64) + '0200000000000000');
    assert.equal(Buffer.from(migrationPacket(Phase.None, 2, 6, false, 250, 'left')).toString('hex'),
        '20000200000000000000060000000000000000fa00000005006c656674');
    assert.equal(Buffer.from(migrationPacket(Phase.Failed, 1, 0, false, -1, '')).toString('hex'),
        '20040100000000000000000000000000000000ffffffff0000');
});

test('graceful host leave warms and restores the final backup before switching both bridges and ownership', async t => {
    const { relay, host, socket, standby, upload, owner, players: [peer], hostKey, listings } = await startRoom(t);
    const { candidate, key } = await standby(peer.player);
    const backupSocket = await upload(hostKey);
    const first = await sendBackup(backupSocket, { tick: 42 });
    assert.equal(backupSocket.sent.at(-1), 'OK');

    await owner.player.receive(encodeFrame(1, new Uint8Array([packet.leave])));
    assert.deepEqual(candidate.control('restore')?.accounts, [guest.id]);
    const download = socket('migration/download');
    await download.receive(rawKey(key));
    await download.receive('NEXT');
    downloaded(download, first);
    await candidate.receive(control('readyForActivation', 2, { tick: 42, backupNumber: 1 }));
    assert.equal(host.control('freeze')?.leavingAccountId, creator.id);

    const final = await sendBackup(backupSocket, { number: 2, tick: 43 });
    assert.equal(backupSocket.sent.at(-1), 'OK');
    await host.receive(control('checkpoint', 1, { final: true, backupNumber: 2, tick: 43 }));
    await download.receive('NEXT');
    downloaded(download, final);
    await candidate.receive(control('readyForActivation', 2, { tick: 43, backupNumber: 2 }));
    assert.deepEqual(candidate.control('activate')?.accounts, [guest.id]);
    assert.equal(relay.room.generation, 2);
    assert.equal(backupSocket.closed?.code, 1000);
    assert.equal((await upload(hostKey)).closed?.reason, 'invalidTicket');

    await candidate.receive(control('standbyReady', 2));
    assert.equal(candidate.readyState, 1);
    await candidate.receive(state(2, 1));
    assert.equal(listings.at(-1).owner, guest.id);
    assert.equal(relay.room.awaitingBridges, true);
    const bridge = socket('bridge');
    await bridge.receive(rawKey(candidate.control('peer').bridgeKey));
    assert.equal(relay.room.awaitingBridges, false);
    assert.equal(host.control('retire').kind, 'retire');
    assert.equal(owner.player.closed?.reason, 'left');
    assert.equal(peer.bridge.closed?.code, 1000);
    assert.deepEqual(notices(owner.player).at(-1), { generation: 2, phase: Phase.None, next: 2, tick: 43, host: false, reason: 'left' });
    assert.deepEqual(notices(peer.player).at(-1), { generation: 2, phase: Phase.Resyncing, next: 2, tick: 43, host: true, reason: '' });
});

test('retires the failed server and advances to a new generation if the selected successor is lost', async t => {
    const { relay, host, socket, standby, upload, players: [peer, next], hostKey } = await startRoom(t, [guest, anotherGuest]);
    const first = await standby(peer.player);
    const backupSocket = await upload(hostKey);
    await sendBackup(backupSocket, { tick: 53 });
    host.close(1011, 'unavailable');
    assert.equal(first.candidate.control('restore').snapshotGeneration, 1);
    assert.equal(notices(peer.player).at(-1).phase, Phase.Recovering);

    const download = socket('migration/download');
    await download.receive(rawKey(first.key));
    await download.receive('NEXT');
    await first.candidate.receive(control('readyForActivation', 2, { tick: 53, backupNumber: 1 }));
    assert.equal(relay.room.generation, 2);
    first.candidate.close(1011, 'unavailable');
    const second = await standby(next.player, 3);
    assert.equal(second.candidate.control('restore').snapshotGeneration, 1);
    assert.deepEqual(notices(next.player).at(-1), { generation: 2, phase: Phase.Recovering, next: 3, tick: 53, host: false, reason: '' });
});

test('rejects unsolicited downloads, malformed backup hashes and older uploads', async t => {
    const { socket, standby, upload, players: [peer], hostKey } = await startRoom(t);
    const { key } = await standby(peer.player);
    const download = socket('migration/download');
    await download.receive(rawKey(key));
    assert.equal(download.closed?.reason, 'invalidTicket');
    const endpoint = await upload(hostKey);
    await sendBackup(endpoint, { badDigest: true });
    assert.equal(endpoint.closed?.reason, 'invalidPacket');
    const valid = await upload(hostKey);
    await sendBackup(valid, { number: 2, tick: 37 });
    assert.equal(valid.sent.at(-1), 'OK');
    await sendBackup(valid, { number: 1, tick: 38 });
    assert.equal(valid.closed?.reason, 'invalidPacket');
});
