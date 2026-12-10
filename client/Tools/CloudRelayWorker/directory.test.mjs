import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { test } from 'node:test';
import { DirectoryState } from './directory.mjs';
import { HostMigration } from './migration.mjs';
import { RoomRelay } from './room-state.mjs';
import { routeRequest } from './routes.mjs';

const profile = {
    PROTOCOL_VERSION: '35',
    GAME_DATA_HASH: 'a'.repeat(64),
    START_ELEMENTS: '4,2,5,3,1,0,6',
    MAX_ROOM_PLAYERS: '15',
    ELEMENT_IDS: 'earth,ice,fire,smoke,water,wind,lightning,dark_matter,magnetism,crystal,gravity,light,decay,life',
    PROGRESSION_DEFAULT: '4',
    PROGRESSION_UNLOCK_COST: '100',
    PROGRESSION_XP_PER_MINUTE: '10',
    PROGRESSION_XP_PER_MATCH_CAP: '150',
    PROGRESSION_MATCH_BONUS: '20',
    PROGRESSION_MINIMUM_MINUTES: '3',
};
const version = Number(profile.PROTOCOL_VERSION);
const dataHash = profile.GAME_DATA_HASH;
const url = 'https://elemental-legion-online.test.workers.dev';
const digest = value => createHash('sha256').update(value).digest('hex');

function createRelay(options = {}) {
    const db = new Map();
    const storage = {
        kv: {
            get: key => structuredClone(db.get(key)),
            put: (key, value) => db.set(key, structuredClone(value)),
            delete: key => db.delete(key),
        },
        transactionSync: action => action(),
    };
    const reservations = new Map();
    const sockets = [];
    let now = Date.parse('2026-11-27T00:00:00Z');
    const env = {
        ...profile,
        ROOMS: {
            getByName: id => ({
                reserve: async setup => {
                    if (options.reserve) return options.reserve(setup);
                    reservations.set(id, setup);
                    return { ok: true };
                },
                issueTicket: async ticket => {
                    if (options.issueTicket) return options.issueTicket(id, ticket);
                    return { ticket: '7'.repeat(64) };
                },
                fetch: async request => {
                    sockets.push({ id, request });
                    return new Response(null, { status: 204 });
                },
            }),
        },
        DIRECTORY: { getByName: () => directory },
    };
    let directory = new DirectoryState(storage, env, () => now);
    const request = (path, init) => routeRequest(new Request(url + path, init), env);
    const post = (path, data, token) => request(path, {
        method: 'POST',
        headers: {
            'Content-Type': 'application/json; charset=utf-8',
            'CF-Connecting-IP': '192.0.2.22',
            ...(token ? { Authorization: 'Bearer ' + token } : {}),
        },
        body: JSON.stringify(data),
    });
    return {
        db, reservations, sockets, request, post,
        reload() { directory = new DirectoryState(storage, env, () => now); },
        advance(ms) { now += ms; },
        publish: (...args) => directory.publish(...args),
        award: (...args) => directory.award(...args),
        endRoom: (...args) => directory.endRoom(...args),
        create: (token, fields = {}) => post('/hosted-rooms', {
            title: '우리 방', minimumPlayers: 2, capacity: 15, version, dataHash, ...fields,
        }, token),
        async account(nickname = '방장-1') {
            const response = await post('/accounts', { nickname });
            assert.equal(response.status, 200, await response.clone().text());
            return (await response.json()).token;
        },
        async list() {
            const response = await request('/rooms');
            assert.equal(response.status, 200, await response.clone().text());
            assert.equal(response.headers.get('Cache-Control'), 'no-store');
            return (await response.json()).rooms;
        },
    };
}

async function rejects(response, status, reason) {
    assert.equal(response.status, status, await response.clone().text());
    assert.deepEqual(await response.json(), { error: reason });
}

test('retains account digest across restart and publishes only safe active room fields', async () => {
    const relay = createRelay();
    const token = await relay.account();
    assert.match(token, /^[0-9a-f]{64}$/u);
    assert.equal(relay.db.has('account:' + digest(Buffer.from(token, 'hex'))), true);
    assert.equal(JSON.stringify([...relay.db]).includes(token), false);
    relay.reload();

    const response = await relay.create(token, { title: ' 은하 방 🪐  ', password: '0123' });
    assert.equal(response.status, 200, await response.clone().text());
    const { room, hostKey } = await response.json();
    assert.deepEqual(room, {
        id: room.id, title: '은하 방 🪐', count: 0, capacity: 15, minimumPlayers: 2,
        running: false, persistent: false, playerHosted: true, passwordRequired: true,
    });
    const setup = relay.reservations.get(room.id);
    assert.deepEqual(setup.room, room);
    assert.equal(setup.hostProof, digest(Buffer.from(hostKey, 'hex')));
    assert.equal(setup.passwordDigest, digest(`${setup.passwordSalt}:0123`));
    assert.notEqual(setup.passwordSalt, room.id);
    assert.deepEqual(await relay.list(), []);

    assert.equal(relay.publish({ ...room, count: 1, dataHash, hostKey }, setup.creator.id), true);
    assert.deepEqual(await relay.list(), [{ ...room, count: 1 }]);
    assert.equal(relay.endRoom(room.id), true);
    assert.equal(relay.publish(room, setup.creator.id), false);
    assert.deepEqual(await relay.list(), []);
});

test('validates authentication, the authored payload, and service profile before mutating rooms', async () => {
    const relay = createRelay();
    await rejects(await relay.post('/accounts', { nickname: '\u115f' }), 400, 'invalidNickname');
    await rejects(await relay.post('/accounts', { nickname: '𝟏' }), 400, 'invalidNickname');
    await rejects(await relay.post('/accounts', { nickname: '이름 ' }), 400, 'invalidNickname');
    const token = await relay.account('친구_15');
    await rejects(await relay.create('a'.repeat(64)), 401, 'invalidAccount');
    await rejects(await relay.create(token, { minimumPlayers: 1 }), 400, 'invalidRoom');
    await rejects(await relay.create(token, { capacity: 16 }), 400, 'invalidRoom');
    await rejects(await relay.create(token, { title: '\t제목' }), 400, 'invalidRoom');
    await rejects(await relay.create(token, { title: 'abc\u202Ed' }), 400, 'invalidRoom');
    await rejects(await relay.create(token, { password: '１２３４' }), 400, 'invalidPassword');
    await rejects(await relay.create(token, { version: 34 }), 400, 'versionMismatch');
    await rejects(await relay.create(token, { dataHash: 'b'.repeat(64) }), 400, 'dataMismatch');
    await rejects(await relay.post('/accounts', { nickname: 'z'.repeat(1024) }), 413, 'invalidRequest');
    assert.equal(relay.reservations.size, 0);
});

test('returns tickets only for a published room and forwards the authenticated identity and room password', async () => {
    const tickets = [];
    const relay = createRelay({ issueTicket: (roomId, data) => {
        tickets.push({ roomId, data });
        return data.password === '0211' ? { ticket: 'd'.repeat(64) } : { error: 'incorrectPassword' };
    } });
    const hostToken = await relay.account('방장');
    const guestToken = await relay.account('참가자');
    const { room } = await (await relay.create(hostToken, { password: '0211' })).json();
    const path = `/rooms/${room.id}/tickets`;
    const ticket = { version, dataHash, startElement: 4, password: '0211' };
    await rejects(await relay.post(path, ticket, guestToken), 404, 'roomNotFound');
    relay.publish({ ...room, count: 1 }, relay.reservations.get(room.id).creator.id);
    await rejects(await relay.post(path, { ...ticket, startElement: 9 }, guestToken), 400, 'invalidElement');
    await rejects(await relay.post(path, { ...ticket, password: '0000' }, guestToken), 403, 'incorrectPassword');
    const response = await relay.post(path, ticket, guestToken);
    assert.deepEqual(await response.json(), { ticket: 'd'.repeat(64) });
    assert.deepEqual(tickets.at(-1), { roomId: room.id, data: {
        account: { id: tickets.at(-1).data.account.id, nickname: '참가자' },
        ip: '192.0.2.22', startElement: 4, allowedElements: 1 << 4, password: '0211',
    } });
});

test('stores account progression on the relay and only spends server-observed xp', async () => {
    const relay = createRelay();
    const token = await relay.account('진행');
    const accountId = relay.db.get('account:' + digest(Buffer.from(token, 'hex'))).id;
    const get = () => relay.request('/progression', { headers: { Authorization: 'Bearer ' + token } });
    await rejects(await relay.request('/progression'), 401, 'invalidAccount');
    const fresh = await get();
    assert.equal(fresh.status, 200);
    const choices = ['water', 'fire', 'wind', 'smoke', 'ice', 'earth', 'lightning'];
    assert.deepEqual(await fresh.json(), { xp: 0, unlocked: ['water'], choices, unlockCost: 100 });

    // 클라이언트는 경험치나 해금 비트를 보낼 수 없다. 해금 요청은 원소 ID 하나뿐이다.
    await rejects(await relay.post('/progression/unlock', { element: 'fire', xp: 999 }, token), 400, 'invalidRequest');
    await rejects(await relay.post('/progression/unlock', { element: 'fire' }, token), 409, 'insufficientXp');
    await rejects(await relay.post('/progression/unlock', { element: 'life' }, token), 400, 'invalidElement');

    // 경험치는 방 객체의 내부 호출로만 들어온다. 최소 시간 미만은 0, 같은 방은 판 상한까지다.
    const roomA = 'a'.repeat(32), roomB = 'b'.repeat(32);
    assert.equal(relay.award(accountId, roomA, 2 * 60_000 + 59_999), 0);
    assert.equal(relay.award(accountId, roomA, 10 * 60_000), 120);
    assert.equal(relay.award(accountId, roomA, 600 * 60_000), 30);
    assert.equal(relay.award(accountId, roomA, 600 * 60_000), 0);
    assert.equal(relay.award(accountId, 'not-a-room', 600 * 60_000), 0);
    assert.equal(relay.award(accountId, roomB, 4 * 60_000), 60);

    const unlocked = await relay.post('/progression/unlock', { element: 'fire' }, token);
    assert.equal(unlocked.status, 200, await unlocked.clone().text());
    assert.deepEqual(await unlocked.json(), { xp: 110, unlocked: ['water', 'fire'], choices, unlockCost: 100 });
    await rejects(await relay.post('/progression/unlock', { element: 'fire' }, token), 409, 'alreadyUnlocked');
    relay.reload();
    assert.deepEqual((await (await get()).json()).unlocked, ['water', 'fire']);

    // 저장소를 고친 손상 기록은 믿지 않고 공개 응답에서 세부 내용을 숨긴다.
    relay.db.set('progress:' + accountId, { version: 1, xp: -5, unlocked: '16', lastRoom: null, roomXp: 0 });
    await rejects(await get(), 503, 'unavailable');
});

test('issues tickets only for unlocked starting elements and defaults to the first unlock', async () => {
    const tickets = [];
    const relay = createRelay({ issueTicket: (roomId, data) => {
        tickets.push(data);
        return { ticket: 'e'.repeat(64) };
    } });
    const hostToken = await relay.account('방장');
    const guestToken = await relay.account('참가자');
    const guestId = relay.db.get('account:' + digest(Buffer.from(guestToken, 'hex'))).id;
    const { room } = await (await relay.create(hostToken)).json();
    relay.publish({ ...room, count: 1 }, relay.reservations.get(room.id).creator.id);
    const path = `/rooms/${room.id}/tickets`;
    await rejects(await relay.post(path, { version, dataHash, startElement: 2 }, guestToken), 409, 'lockedElement');
    assert.equal((await relay.post(path, { version, dataHash }, guestToken)).status, 200);
    assert.equal(tickets.at(-1).startElement, 4);
    assert.equal(tickets.at(-1).allowedElements, 1 << 4);

    relay.db.set('progress:' + guestId, { version: 1, xp: 0, unlocked: String((1 << 4) | (1 << 2)), lastRoom: null, roomXp: 0 });
    assert.equal((await relay.post(path, { version, dataHash, startElement: 2 }, guestToken)).status, 200);
    assert.equal(tickets.at(-1).startElement, 2);
    assert.equal(tickets.at(-1).allowedElements, (1 << 4) | (1 << 2));
});

test('refuses to start without valid progression settings', () => {
    const storage = { kv: { get: () => undefined, put() {}, delete() {} }, transactionSync: action => action() };
    for (const broken of [{ PROGRESSION_DEFAULT: '2,9' }, { PROGRESSION_DEFAULT: '13' }, { PROGRESSION_UNLOCK_COST: '0' },
        { ELEMENT_IDS: 'water' }, { PROGRESSION_MINIMUM_MINUTES: '1441' }]) {
        assert.throws(() => new DirectoryState(storage, { ...profile, ...broken }));
    }
});

test('keeps competing registrations within one owner reservation and the four-room ceiling', async () => {
    const relay = createRelay();
    const token = await relay.account();
    const concurrent = await Promise.all([relay.create(token), relay.create(token)]);
    assert.deepEqual(concurrent.map(response => response.status).sort(), [200, 409]);
    const otherTokens = await Promise.all([1, 2, 3, 4, 5].map(index => relay.account(`친구-${index}`)));
    const statuses = (await Promise.all(otherTokens.map(key => relay.create(key)))).map(response => response.status);
    assert.deepEqual(statuses.sort(), [200, 200, 200, 409, 409]);
    relay.advance(30_001);
    assert.equal((await relay.create(token)).status, 200);
});

test('cleans a failed reservation and expires idle rooms without resurrecting them', async () => {
    let calls = 0;
    const relay = createRelay({ reserve: async () => {
        if (++calls === 1) throw new Error('interrupted');
        return { ok: true };
    } });
    const token = await relay.account();
    const accountId = relay.db.get('account:' + digest(Buffer.from(token, 'hex'))).id;
    await rejects(await relay.create(token), 503, 'unavailable');
    const { room } = await (await relay.create(token)).json();
    assert.equal(relay.publish(room, accountId), true);
    relay.advance(45_001);
    assert.deepEqual(await relay.list(), []);
    assert.equal(relay.publish(room, accountId), false);
    assert.equal((await relay.create(token)).status, 200);
});

test('retains the new host and listing when an old generation publishes after migration', async () => {
    const relay = createRelay();
    const originalToken = await relay.account('방장');
    const nextToken = await relay.account('다음 방장');
    const nextHost = relay.db.get('account:' + digest(Buffer.from(nextToken, 'hex'))).id;
    const { room } = await (await relay.create(originalToken)).json();
    const originalHost = relay.reservations.get(room.id).creator.id;
    assert.equal(relay.publish({ ...room, count: 2, running: true }, nextHost, 2), true);
    assert.equal(relay.publish({ ...room, count: 1 }, originalHost, 1), true);
    assert.deepEqual(await relay.list(), [{ ...room, count: 2, running: true }]);
    await rejects(await relay.create(nextToken), 409, 'alreadyInRoom');
    assert.equal((await relay.create(originalToken)).status, 200);
});

test('bounds account endpoint per-IP burst and releases its budget after the window', async () => {
    const relay = createRelay();
    for (let index = 0; index < 20; index++) await relay.account(`친구-${index}`);
    await rejects(await relay.post('/accounts', { nickname: '다음 사람' }), 429, 'rateLimited');
    relay.advance(60_001);
    await relay.account('다음 사람');
});

test('exposes only protocol routes and forwards an upgraded connection to its room', async () => {
    const relay = createRelay();
    const id = '1'.repeat(32);
    await rejects(await relay.request('/publish'), 404, 'roomNotFound');
    await rejects(await relay.request('/rooms?other=1'), 404, 'roomNotFound');
    await rejects(await relay.post('/rooms', {}), 405, 'invalidRequest');
    await rejects(await relay.request('/rooms/invalid/play'), 404, 'roomNotFound');
    await rejects(await relay.request(`/rooms/${id}/play`), 426, 'upgradeRequired');
    for (const suffix of ['play', 'host', 'bridge', 'standby', 'migration/upload', 'migration/download']) {
        const path = `/rooms/${id}/${suffix}`;
        const response = await relay.request(path, { headers: { Upgrade: 'websocket' } });
        assert.equal(response.status, 204);
        assert.equal(relay.sockets.at(-1).id, id);
        assert.equal(new URL(relay.sockets.at(-1).request.url).pathname, path);
    }
});

test('an unused host key releases the reservation when the host socket closes without players', async () => {
    let room = null;
    // 방 객체는 실제 중계·승계 구현을 쓰고 목록 종료는 같은 디렉터리에 전달한다.
    const helper = createRelay({ reserve: setup => {
        room = new RoomRelay({ DIRECTORY: { getByName: () => ({
            publish: async () => true,
            endRoom: async id => helper.endRoom(id),
        }) } }, HostMigration, () => Date.parse('2026-11-27T00:00:00Z'));
        return room.reserve(setup);
    } });
    const token = await helper.account();
    const created = await helper.create(token);
    assert.equal(created.status, 200);
    const { hostKey } = await created.json();
    await rejects(await helper.create(token), 409, 'alreadyInRoom');

    const events = new Map();
    const socket = {
        readyState: 1, sent: [],
        addEventListener: (type, listener) => events.set(type, listener),
        send(data) { this.sent.push(data); },
        close(code, reason) {
            if (this.readyState !== 1) return;
            this.readyState = 3;
            events.get('close')({ code, reason });
        },
    };
    room.attachSocket(socket, 'host');
    await events.get('message')({ data: Uint8Array.from(Buffer.from(hostKey, 'hex')) });
    assert.equal(JSON.parse(socket.sent[0]).kind, 'ready');
    // 클라이언트가 연결을 닫으면 중계가 방을 닫고 예약을 지운다.
    socket.readyState = 3;
    events.get('close')({ code: 1000, reason: '' });
    await new Promise(resolve => setImmediate(resolve));
    assert.equal((await helper.create(token)).status, 200);
    room.closeRoom('roomClosed');
});
