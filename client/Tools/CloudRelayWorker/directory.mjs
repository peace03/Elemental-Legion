import { Buffer } from 'node:buffer';
import { ProgressionLedger, progressionRules } from './progression.mjs';
import { newProof, sha256Hex } from './room-protocol.mjs';
import { directoryRoute, reject, reply } from './routes.mjs';

const maxAccounts = 100_000;
const maxRooms = 4;
const roomLeaseMs = 45_000;
const reservationMs = 30_000;
const maxBodyBytes = 1024;
const minuteMs = 60_000;
const maxWindows = 4096;
const directoryKey = 'rooms';
const accountCountKey = 'account-count';
const playerId = /^[a-f0-9]{32}$/u;
const hexDigest = /^[a-f0-9]{64}$/iu;
const passwordDigits = /^[0-9]{4,8}$/u;

function randomId() {
    return crypto.randomUUID().replaceAll('-', '');
}

function serviceProfile(env) {
    const version = Number(env.PROTOCOL_VERSION);
    const dataHash = env.GAME_DATA_HASH;
    const maxPlayers = Number(env.MAX_ROOM_PLAYERS);
    const elementList = typeof env.START_ELEMENTS === 'string' ? env.START_ELEMENTS.split(',') : [];
    if (!Number.isInteger(version) || version < 1 || version > 65535 ||
        typeof dataHash !== 'string' || !hexDigest.test(dataHash) ||
        !Number.isInteger(maxPlayers) || maxPlayers < 2 || maxPlayers > 15 ||
        elementList.length === 0 || elementList.length > 255 || !elementList.every(id => /^\d{1,3}$/u.test(id))) {
        throw new Error('온라인 중계 프로토콜 설정이 올바르지 않습니다.');
    }
    return { version, dataHash: dataHash.toLowerCase(), maxPlayers, elements: new Set(elementList.map(Number)) };
}

function validNickname(value) {
    return typeof value === 'string' && value.length > 0 && value.length <= 16 &&
        !value.startsWith(' ') && !value.endsWith(' ') &&
        !/[\ud800-\udfff\u115f\u1160\u3164\uffa0]/.test(value) &&
        /^[\p{L}\p{Nd} _-]+$/u.test(value) && /[\p{L}\p{Nd}]/u.test(value);
}

function roomTitle(value) {
    if (typeof value !== 'string' || /\p{Cc}/u.test(value)) return null;
    const title = value.replace(/^\p{White_Space}+|\p{White_Space}+$/gu, '');
    if (!title || title.length > 32 || /[\p{Cs}\p{Cf}\p{Zl}\p{Zp}]/u.test(title)) return null;
    return title;
}

function clientIp(request) {
    const ip = request.headers.get('CF-Connecting-IP');
    return ip && ip.length <= 45 && /^[a-f0-9.:]+$/iu.test(ip) ? ip.toLowerCase() : 'unknown';
}

// 제한 키의 수를 고정해 공개 요청으로 객체 메모리가 계속 늘지 않게 한다.
class RateWindows {
    #windows = new Map();

    allow(key, limit, now) {
        let current = this.#windows.get(key);
        if (current && current.until <= now) {
            this.#windows.delete(key);
            current = undefined;
        }
        if (!current) {
            for (const [older, window] of this.#windows) {
                if (window.until > now) break;
                this.#windows.delete(older);
            }
            if (this.#windows.size >= maxWindows) return false;
            current = { until: now + minuteMs, used: 0 };
            this.#windows.set(key, current);
        }
        if (current.used >= limit) return false;
        current.used++;
        return true;
    }
}

async function readObject(request) {
    const type = request.headers.get('Content-Type')?.split(';', 1)[0].trim().toLowerCase();
    if (type !== 'application/json') return { failure: reject('invalidRequest', 415) };
    const length = Number(request.headers.get('Content-Length'));
    if (length > maxBodyBytes) return { failure: reject('invalidRequest', 413) };
    const reader = request.body?.getReader();
    if (!reader) return { failure: reject('invalidRequest') };

    const bytes = new Uint8Array(maxBodyBytes);
    let size = 0;
    try {
        for (;;) {
            const chunk = await reader.read();
            if (chunk.done) break;
            if (chunk.value.length > maxBodyBytes - size) {
                void reader.cancel().catch(() => {});
                return { failure: reject('invalidRequest', 413) };
            }
            bytes.set(chunk.value, size);
            size += chunk.value.length;
        }
        const object = JSON.parse(new TextDecoder('utf-8', { fatal: true }).decode(bytes.subarray(0, size)));
        return object && typeof object === 'object' && !Array.isArray(object)
            ? { object } : { failure: reject('invalidRequest') };
    } catch {
        return { failure: reject('invalidRequest') };
    } finally {
        reader.releaseLock();
    }
}

/** 계정과 방 목록을 저장하고 방 생성·입장 요청을 인증한다. */
export class DirectoryState {
    #storage;
    #roomBinding;
    #profile;
    #clock;
    #rate = new RateWindows();
    #progression;

    constructor(storage, env, clock = Date.now) {
        this.#storage = storage;
        this.#roomBinding = env.ROOMS;
        this.#profile = serviceProfile(env);
        this.#progression = new ProgressionLedger(storage, progressionRules(env));
        this.#clock = clock;
    }

    async fetch(request) {
        const url = new URL(request.url);
        const route = !url.search && directoryRoute(url.pathname);
        if (!route) return reject('roomNotFound');
        if (request.method !== route.method) return reject('invalidRequest', 405, { Allow: route.method });

        const ip = clientIp(request);
        const now = this.#clock();
        if (!this.#rate.allow(`ip:${ip}`, 120, now)) return reject('rateLimited');
        if (route.action === 'list') {
            return reply({ rooms: this.#liveEntries(now).filter(entry => entry.listed).map(entry => entry.room) });
        }
        if (route.action === 'register') {
            if (!this.#rate.allow(`register:${ip}`, 20, now)) return reject('rateLimited');
            const { object, failure } = await readObject(request);
            return failure ?? this.#register(object);
        }

        const account = await this.#authenticate(request);
        if (!account) return reject('invalidAccount');
        if (!this.#rate.allow(`account:${account.id}`, 30, this.#clock())) return reject('rateLimited');
        if (route.action === 'progress') return this.#progress(() => reply(this.#progression.get(account.id)));
        const { object, failure } = await readObject(request);
        if (failure) return failure;
        if (route.action === 'unlock') {
            if (Object.keys(object).some(field => field !== 'element')) return reject('invalidRequest');
            return this.#progress(() => {
                const result = this.#progression.unlock(account.id, object.element);
                return result.error ? reject(result.error) : reply(result.view);
            });
        }
        const compatibility = this.#compatibilityError(object);
        if (compatibility) return reject(compatibility);
        if (route.action === 'create') return this.#create(account, object);
        return this.#ticket(route.roomId, account, object, ip);
    }

    /** 방 객체가 직접 본 참여 시간으로 경험치를 준다. 공개 경로가 없고 방 객체의 내부 호출만 받는다. */
    award(accountId, roomId, playedMs) {
        try { return this.#progression.award(accountId, roomId, playedMs); }
        catch { return 0; }
    }

    // 손상된 기록·저장 오류의 세부 내용은 공개 응답에서 숨긴다.
    #progress(action) {
        try { return action(); }
        catch { return reject('unavailable'); }
    }

    // 방 객체만 처음 공개할 때와 상태가 바뀌거나 목록 기한을 갱신할 때 이 메서드를 호출한다.
    publish(roomInfo, creatorId, generation = 1) {
        if (typeof roomInfo?.id !== 'string' || !playerId.test(roomInfo.id) ||
            typeof creatorId !== 'string' || !playerId.test(creatorId) ||
            !Number.isSafeInteger(generation) || generation < 1) return false;
        const now = this.#clock();
        const entries = this.#liveEntries(now);
        const entry = entries.find(value => value.room.id === roomInfo.id);
        if (!entry) return false;
        // 승계 전에 전송한 요청이 늦게 도착해도 방장과 목록을 이전 상태로 되돌리지 않는다.
        if (generation < entry.generation) return true;
        if (!Number.isInteger(roomInfo.count) || roomInfo.count < 0 ||
            roomInfo.count > entry.room.capacity || typeof roomInfo.running !== 'boolean') return false;
        entry.room.count = roomInfo.count;
        entry.room.running = roomInfo.running;
        entry.creatorId = creatorId;
        entry.generation = generation;
        entry.listed = true;
        entry.expiresAt = now + roomLeaseMs;
        this.#storage.kv.put(directoryKey, entries);
        return true;
    }

    endRoom(roomId) {
        const entries = this.#storage.kv.get(directoryKey) ?? [];
        const left = entries.filter(value => value.room.id !== roomId);
        if (left.length === entries.length) return false;
        if (left.length) this.#storage.kv.put(directoryKey, left);
        else this.#storage.kv.delete(directoryKey);
        return true;
    }

    #liveEntries(now) {
        return (this.#storage.kv.get(directoryKey) ?? []).filter(entry => entry.expiresAt > now);
    }

    #register(body) {
        if (!validNickname(body.nickname)) return reject('invalidNickname');
        const { key: token, proof } = newProof();
        const key = `account:${proof}`;
        const account = { id: randomId(), nickname: body.nickname };
        const saved = this.#storage.transactionSync(() => {
            const count = this.#storage.kv.get(accountCountKey) ?? 0;
            if (count >= maxAccounts || this.#storage.kv.get(key)) return false;
            this.#storage.kv.put(key, account);
            this.#storage.kv.put(accountCountKey, count + 1);
            return true;
        });
        return saved ? reply({ token }) : reject('unavailable');
    }

    async #authenticate(request) {
        const bearer = request.headers.get('Authorization')?.match(/^Bearer ([a-f0-9]{64})$/iu);
        if (!bearer) return null;
        return this.#storage.kv.get(`account:${await sha256Hex(Buffer.from(bearer[1], 'hex'))}`);
    }

    #compatibilityError(body) {
        if (body.version !== this.#profile.version) return 'versionMismatch';
        if (typeof body.dataHash !== 'string' || body.dataHash.toLowerCase() !== this.#profile.dataHash) {
            return 'dataMismatch';
        }
        return null;
    }

    async #create(creator, body) {
        const title = roomTitle(body.title);
        const minimumPlayers = body.minimumPlayers ?? 2;
        const capacity = body.capacity;
        if (!title || !Number.isInteger(minimumPlayers) || !Number.isInteger(capacity) ||
            minimumPlayers < 2 || minimumPlayers > capacity || capacity > this.#profile.maxPlayers) {
            return reject('invalidRoom');
        }
        const password = body.password ?? '';
        if (typeof password !== 'string' || password !== '' && !passwordDigits.test(password)) {
            return reject('invalidPassword');
        }

        const id = randomId();
        const { key: hostKey, proof: hostProof } = newProof();
        const passwordSalt = password ? Buffer.from(crypto.getRandomValues(new Uint8Array(32))).toString('hex') : null;
        const passwordDigest = password ? await sha256Hex(`${passwordSalt}:${password}`) : null;
        const room = { id, title, count: 0, capacity, minimumPlayers, running: false, persistent: false,
            playerHosted: true, passwordRequired: Boolean(password) };

        const now = this.#clock();
        const expiresAt = now + reservationMs;
        const entries = this.#liveEntries(now);
        if (entries.some(entry => entry.creatorId === creator.id)) return reject('alreadyInRoom');
        if (entries.length >= maxRooms) return reject('roomLimit');
        // 다른 계정의 요청이 끼어들 수 있는 방 객체 호출 전에 목록에서 자리를 확보한다.
        entries.push({ room, creatorId: creator.id, expiresAt, listed: false, generation: 1 });
        this.#storage.kv.put(directoryKey, entries);

        try {
            const allocated = await this.#roomBinding.getByName(id).reserve({ room, creator, hostProof,
                passwordSalt, passwordDigest, expiresAt, version: this.#profile.version, dataHash: this.#profile.dataHash });
            if (allocated.ok && expiresAt > this.#clock()) return reply({ room, hostKey });
            this.endRoom(id);
            return reject(allocated.error ?? 'unavailable');
        } catch {
            this.endRoom(id);
            return reject('unavailable');
        }
    }

    async #ticket(roomId, account, body, ip) {
        // 주력 원소는 계정이 해금한 것만 고를 수 있다. 고르지 않으면 기본 해금 원소다.
        const startElement = body.startElement ?? this.#progression.defaultElement;
        if (!this.#profile.elements.has(startElement)) return reject('invalidElement');
        let allowedElements;
        try {
            if (!this.#progression.isUnlocked(account.id, startElement)) return reject('lockedElement');
            // 방장 PC의 방 서버가 대기실 원소 변경도 해금 범위 안으로 제한하도록 함께 넘긴다.
            allowedElements = Number(this.#progression.unlockedMask(account.id) | (1n << BigInt(startElement)));
        } catch {
            return reject('unavailable');
        }
        const password = body.password ?? null;
        if (password !== null && typeof password !== 'string') return reject('invalidPassword');
        const entry = this.#liveEntries(this.#clock()).find(value => value.room.id === roomId && value.listed);
        if (!entry) return reject('roomNotFound');
        const result = await this.#roomBinding.getByName(roomId).issueTicket({ account, startElement, allowedElements, password, ip });
        return result.error ? reject(result.error) : reply({ ticket: result.ticket });
    }
}
