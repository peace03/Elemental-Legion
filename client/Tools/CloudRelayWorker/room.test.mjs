import { strict as assert } from 'node:assert';
import { test } from 'node:test';
import { RoomRelay } from './room-state.mjs';
import { decodeFrame, encodeFrame, newProof, sha256Hex } from './room-protocol.mjs';

const roomId = 'a'.repeat(32);
const creator = { id: 'b'.repeat(32), nickname: '방장' };
const guest = { id: 'c'.repeat(32), nickname: '친구' };

class Socket {
    events = new Map();
    sent = [];
    readyState = 1;

    addEventListener(type, callback) { this.events.set(type, callback); }

    receive(data) { return this.events.get('message')({ data }); }

    send(message) { this.sent.push(message); }

    close(code, reason) {
        if (this.readyState !== 1) return;
        this.readyState = 3;
        this.closed = { code, reason };
        this.events.get('close')({ code, reason });
    }
}

class Migration {
    events = [];
    notice() {}
    prepare() {}
    bridgePaired() {}
    playerGone() {}
    dispose() {}
    sweep() {}
    hostMessage() { return false; }
    begin(graceful, account) { this.events.push({ graceful, account }); }
}

const keyBytes = (key) => Uint8Array.from(Buffer.from(key, 'hex'));

function listState(count = 0, running = false, tick = 0) {
    return JSON.stringify({ kind: 'state', generation: 1, count, running, tick });
}

async function startRoom(t, password = null) {
    let time = 1_000_000;
    const listing = [];
    const ended = [];
    const awards = [];
    const directory = {
        async publish(info, owner) { listing.push({ info, owner }); return true; },
        async endRoom(id) { ended.push(id); },
        async award(account, room, played) { awards.push({ account, room, played }); return 0; },
    };
    const relay = new RoomRelay({ DIRECTORY: { getByName: () => directory } }, Migration, () => time);
    t.after(() => relay.closeRoom('roomClosed'));
    const passwordSalt = password === null ? null : 'd'.repeat(64);
    const passwordDigest = password === null ? null : await sha256Hex(`${passwordSalt}:${password}`);
    const hostProof = newProof();
    const spec = {
        room: { id: roomId, title: '인터넷 테스트', minimumPlayers: 2, capacity: 4, count: 0,
            running: false, persistent: false, playerHosted: true, passwordRequired: password !== null },
        creator, hostProof: hostProof.proof, passwordDigest, passwordSalt, expiresAt: time + 30_000,
        version: 35, dataHash: 'e'.repeat(64),
    };
    assert.deepEqual(relay.reserve(spec), { ok: true });

    function socket(role) {
        const value = new Socket();
        relay.attachSocket(value, role);
        return value;
    }

    const host = socket('host');
    await host.receive(keyBytes(hostProof.key));
    assert.equal(JSON.parse(host.sent[0]).kind, 'ready');
    assert.equal(listing.length, 0);
    await host.receive(listState());
    assert.equal(JSON.parse(host.sent[1]).kind, 'listed');
    assert.equal(listing[0].info.id, roomId);

    const ticket = (account, value = null, ip = '127.0.0.1', allowedElements = undefined) =>
        relay.issueTicket({ account, password: value, startElement: 1, allowedElements, ip });

    async function join(account, value = null, allowedElements = undefined) {
        const issued = await ticket(account, value, '127.0.0.1', allowedElements);
        assert.match(issued.ticket, /^[a-f0-9]{64}$/);
        const player = socket('play');
        await player.receive(keyBytes(issued.ticket));
        const peer = JSON.parse(host.sent.at(-1));
        assert.equal(peer.kind, 'peer');
        assert.equal(peer.accountId, account.id);
        const bridge = socket('bridge');
        await bridge.receive(keyBytes(peer.bridgeKey));
        return { player, bridge, ticket: issued.ticket, bridgeKey: peer.bridgeKey, peer };
    }

    return { relay, host, socket, ticket, join, listing, ended, awards, advance: (delta) => { time += delta; return time; } };
}

test('host pairing permits guest admission and routes only current generation game frames', async (t) => {
    const { host, socket, ticket, join } = await startRoom(t);
    assert.deepEqual(await ticket(guest), { error: 'hostPending' });
    await join(creator);
    await host.receive(listState(1));
    const peer = await join(guest);

    const replay = socket('play');
    await replay.receive(keyBytes(peer.ticket));
    assert.deepEqual(replay.closed, { code: 1008, reason: 'invalidTicket' });
    const duplicateBridge = socket('bridge');
    await duplicateBridge.receive(keyBytes(peer.bridgeKey));
    assert.deepEqual(duplicateBridge.closed, { code: 1008, reason: 'invalidTicket' });

    const input = Uint8Array.of(3, 7, 8);
    await peer.player.receive(encodeFrame(0, input));
    assert.deepEqual(peer.bridge.sent, []);
    await peer.player.receive(encodeFrame(1, input));
    assert.deepEqual(peer.bridge.sent[0], input);

    const update = Uint8Array.of(4, 13, 21);
    await peer.bridge.receive(update);
    assert.deepEqual(decodeFrame(peer.player.sent.at(-1)), { generation: 1, payload: update });

    await peer.player.receive(encodeFrame(1, Uint8Array.of(32)));
    assert.deepEqual(peer.player.closed, { code: 1008, reason: 'invalidPacket' });
});

test('a locked room bounds failed password attempts while a creator skips the password', async (t) => {
    const { host, ticket, join, advance } = await startRoom(t, '0042');
    await join(creator);
    await host.receive(listState(1));
    assert.deepEqual(await ticket(guest), { error: 'passwordRequired' });
    for (let attempt = 0; attempt < 4; attempt++) {
        assert.deepEqual(await ticket(guest, '9999'), { error: 'incorrectPassword' });
    }
    assert.deepEqual(await ticket(guest, '0042'), { error: 'rateLimited' });
    advance(60_001);
    await host.receive(listState(1));
    assert.match((await ticket(guest, '0042')).ticket, /^[a-f0-9]{64}$/);
});

test('the host can send complete game frames immediately after the bridge key', async (t) => {
    const { host, socket, ticket } = await startRoom(t);
    const issued = await ticket(creator);
    const player = socket('play');
    await player.receive(keyBytes(issued.ticket));
    const bridge = socket('bridge');
    const { bridgeKey } = JSON.parse(host.sent.at(-1));
    const first = Uint8Array.of(2, 1);
    const full = new Uint8Array(1024).fill(4);
    await Promise.all([bridge.receive(keyBytes(bridgeKey)), bridge.receive(first), bridge.receive(full)]);
    assert.deepEqual(player.sent.map(data => decodeFrame(data).payload), [first, full]);
});

test('closing the last player ends its directory reservation and sockets', async (t) => {
    const { host, join, ticket, ended } = await startRoom(t);
    const { player, bridge } = await join(creator);
    player.close(1000, '');
    assert.deepEqual(ended, [roomId]);
    assert.equal(host.readyState, 3);
    assert.equal(bridge.readyState, 3);
    assert.deepEqual(await ticket(guest), { error: 'roomNotFound' });
});

test('startup cinematics hold tick zero until the deadline without renewing the same phase', async (t) => {
    const { relay, host, join, advance } = await startRoom(t);
    await join(creator);
    const opening = JSON.stringify({ kind: 'state', generation: 1, count: 1, running: true,
        tick: 0, openingPhase: 1, openingRemaining: 30_000 });
    await host.receive(opening);
    let now = advance(20_000);
    await host.receive(opening);
    relay.sweep(now);
    assert.equal(host.readyState, 1);

    now = advance(13_001);
    await host.receive(opening);
    relay.sweep(now);
    assert.equal(host.readyState, 3);
    assert.deepEqual(relay.migration.events, [{ graceful: false, account: null }]);
});

test('the same network can open player and bridge connections in separate groups', async (t) => {
    const { relay } = await startRoom(t);
    for (let index = 0; index < 20; index++) relay.attachSocket(new Socket(), 'play', '203.0.113.5');
    assert.equal(relay.hasSocketCapacity('203.0.113.5', 'standby'), false);
    assert.equal(relay.hasSocketCapacity('203.0.113.5', 'bridge'), true);
    assert.equal(relay.hasSocketCapacity('203.0.113.6', 'play'), true);
});

test('only time in a started room reaches the account progression and the host learns each unlock range', async (t) => {
    const { host, join, awards, advance } = await startRoom(t);
    const owner = await join(creator, null, 0b10010);
    assert.equal(owner.peer.allowedElements, 0b10010);
    await host.receive(listState(1));
    advance(10 * 60_000);
    await host.receive(listState(1));
    const friend = await join(guest);
    assert.equal(Object.hasOwn(friend.peer, 'allowedElements'), false);
    // 대기실에서 보낸 시간은 경험치가 아니다. 방이 시작된 뒤부터 센다.
    await host.receive(listState(2, true, 1));
    advance(4 * 60_000);
    friend.player.close(1000, '');
    advance(60_000);
    await host.receive(listState(1, true, 2));
    owner.player.close(1000, '');
    await new Promise(resolve => setTimeout(resolve, 0));
    assert.deepEqual(awards, [
        { account: guest.id, room: roomId, played: 4 * 60_000 },
        { account: creator.id, room: roomId, played: 5 * 60_000 },
    ]);
});
