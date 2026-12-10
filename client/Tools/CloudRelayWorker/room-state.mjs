import { bytes, decodeFrame, encodeFrame, keyBytes, maxFrameBytes, maxPayloadBytes, newProof, packet,
    pairTimeout, parseHostControl, safeTerminalCode, sha256Hex, timingSafeHexEqual, validSessionEnded } from './room-protocol.mjs';

const ticketLifetime = 30_000;
const stateTimeout = 15_000;
const listingRenewal = 10_000;
const maxTickets = 512;
const maxHostMessagesPerSecond = 4096;
const socketPath = /^\/rooms\/([0-9a-f]{32})\/(play|host|bridge|standby|migration\/(?:upload|download))$/;
const passwordFormat = /^[0-9]{4,8}$/;
const forbiddenFromPlayer = new Set([packet.standbyOffer, packet.migration]);
const forbiddenFromBridge = new Set([...forbiddenFromPlayer, packet.capability, packet.leave]);
const maxBacklog = 256 * 1024;

class Disconnect extends Error {}

function milliseconds(value, fallback) {
    const seconds = Number(value);
    return Number.isFinite(seconds) && seconds > 0 ? seconds * 1_000 : fallback;
}

function socketGroup(role) {
    if (role === 'bridge') return 'bridge';
    return role.startsWith('migration/') ? 'migration' : 'player';
}

/** 한 방의 권한 발급과 게임 연결을 맡고, 영구 쓰기는 방 목록 갱신 시에만 요청한다. */
export class RoomRelay {
    constructor(env, Migration, now = Date.now) {
        this.env = env;
        this.now = now;
        this.settings = {
            heartbeatMs: milliseconds(env.MIGRATION_HEARTBEAT_SECONDS, 500),
            lossMs: milliseconds(env.MIGRATION_LOSS_SECONDS, 3_000),
            candidateMs: milliseconds(env.MIGRATION_CANDIDATE_SECONDS, 5_000),
            deadlineMs: milliseconds(env.MIGRATION_DEADLINE_SECONDS, 10_000),
            backupMs: milliseconds(env.MIGRATION_BACKUP_SECONDS, 1_000),
        };
        this.commandLimit = Math.max(12, (Number(env.COMMAND_RATE_LIMIT) || 20) * 2);
        this.migration = new Migration(this);
        this.connections = new Map();
        this.tickets = new Map();
        this.room = null;
    }

    reserve(spec) {
        if (this.room || spec.expiresAt <= this.now()) return { error: 'unavailable' };
        this.room = {
            info: { ...spec.room }, creator: spec.creator, deadline: spec.expiresAt,
            version: spec.version, dataHash: spec.dataHash, hostProof: spec.hostProof, dataProof: spec.hostProof,
            passwordDigest: spec.passwordDigest, passwordSalt: spec.passwordSalt, passwordReset: 0,
            roomFailures: 0, accountFailures: new Map(), ipFailures: new Map(),
            generation: 1, players: new Map(), active: null, standby: null, nextOrder: 0, creatorPaired: false,
            lastState: null, lastListing: null, migrating: false, awaitingBridges: false, ended: false,
            // 경험치는 이 방 객체가 직접 본 '시작된 방' 시간으로만 계산한다.
            runningSince: null,
        };
        // 표준 소켓 이벤트를 쓰므로 연결 중 객체를 깨우는 저장 I/O가 필요 없다.
        this.timer = setInterval(() => this.sweep(this.now()), this.settings.heartbeatMs);
        this.timer.unref?.();
        return { ok: true };
    }

    async issueTicket({ account, startElement, allowedElements, password, ip }) {
        const room = this.room;
        if (!this.isLive(room)) return { error: 'roomNotFound' };
        const denied = await this.checkPassword(room, account.id, ip, password);
        if (denied) return { error: denied };
        if (this.room !== room || !this.isLive(room)) return { error: 'roomNotFound' };
        const error = this.canPlay(room, account.id);
        if (error) return { error };
        const now = this.now();
        for (const [proof, ticket] of this.tickets) {
            if (ticket.expiresAt <= now || ticket.account.id === account.id) this.tickets.delete(proof);
        }
        if (this.tickets.size >= maxTickets) return { error: 'rateLimited' };
        const key = newProof();
        const allowed = Number.isSafeInteger(allowedElements) && allowedElements > 0 ? allowedElements : null;
        this.tickets.set(key.proof, { account, element: startElement ?? null, allowed, expiresAt: now + ticketLifetime });
        return { ticket: key.key };
    }

    isLive(room) {
        if (!room || room.ended || room.lastState === null) return false;
        const now = this.now();
        return (room.creatorPaired || now < room.deadline) &&
            (room.migrating || room.awaitingBridges || now - room.lastState < stateTimeout);
    }

    canPlay(room, accountId) {
        if (room.migrating || room.awaitingBridges) return 'unavailable';
        if (room.players.has(accountId)) return 'alreadyInRoom';
        const { count, capacity, running } = room.info;
        if (room.players.size >= capacity || (!running && count >= capacity)) return 'roomFull';
        if (room.creator.id !== accountId && (!room.creatorPaired || (!running && count === 0))) return 'hostPending';
        return null;
    }

    async checkPassword(room, accountId, ip, password) {
        if (room.passwordDigest === null || room.creator.id === accountId) return null;
        const digest = typeof password === 'string' && passwordFormat.test(password)
            ? await sha256Hex(`${room.passwordSalt}:${password}`) : null;
        const now = this.now();
        if (room.passwordReset <= now) {
            room.passwordReset = now + 60_000;
            room.roomFailures = 0;
            room.accountFailures.clear();
            room.ipFailures.clear();
        }
        const accountFailures = room.accountFailures.get(accountId) ?? 0;
        const ipFailures = room.ipFailures.get(ip) ?? 0;
        if (accountFailures >= 5 || ipFailures >= 10 || room.roomFailures >= 20) return 'rateLimited';
        if (timingSafeHexEqual(room.passwordDigest, digest)) return null;
        room.roomFailures++;
        room.accountFailures.set(accountId, accountFailures + 1);
        room.ipFailures.set(ip, ipFailures + 1);
        return password ? 'incorrectPassword' : 'passwordRequired';
    }

    upgrade(request) {
        const match = socketPath.exec(new URL(request.url).pathname);
        const room = this.room;
        if (!match || !room || room.ended || room.info.id !== match[1]) return new Response(null, { status: 404 });
        if (request.method !== 'GET' || request.headers.get('Upgrade')?.toLowerCase() !== 'websocket') {
            return new Response(null, { status: 426 });
        }
        const role = match[2];
        const ip = request.headers.get('CF-Connecting-IP')?.slice(0, 45) ?? 'unknown';
        if (this.connections.size >= room.info.capacity * 2 + 12 || !this.hasSocketCapacity(ip, role)) {
            return new Response(null, { status: 429 });
        }
        const { 0: client, 1: server } = new WebSocketPair();
        server.binaryType = 'arraybuffer';
        server.accept();
        this.attachSocket(server, role, ip);
        return new Response(null, { status: 101, webSocket: client });
    }

    hasSocketCapacity(ip, role) {
        const group = socketGroup(role);
        let open = 0;
        for (const connection of this.connections.values()) {
            if (connection.ip === ip && socketGroup(connection.role) === group && ++open >= 20) return false;
        }
        return true;
    }

    attachSocket(socket, role, ip = 'unknown') {
        const connection = {
            socket, role, ip, authenticated: false, deadline: this.now() + pairTimeout, closed: false,
            locallyClosing: false,
            slot: null, session: null, messages: 0, windowStart: this.now(), pending: 0, tail: Promise.resolve(),
        };
        this.connections.set(socket, connection);
        socket.addEventListener('message', ({ data }) => this.onMessage(connection, data));
        socket.addEventListener('close', ({ reason }) => this.detach(connection, reason));
        socket.addEventListener('error', () => this.closeSocket(socket, 'unavailable', 1011));
        return connection;
    }

    onMessage(connection, data) {
        if (connection.closed) return;
        const { role, authenticated } = connection;
        if (authenticated && connection.pending === 0 && (role === 'play' || role === 'bridge')) {
            this.forwardGame(connection, data);
            return;
        }
        const length = typeof data === 'string' ? data.length : bytes(data)?.length;
        const upload = role === 'migration/upload' && (authenticated || connection.pending > 0);
        const bound = !authenticated && connection.pending === 0 ? keyBytes : {
            play: maxFrameBytes, bridge: maxPayloadBytes, 'migration/upload': 32 * 1024,
        }[role] ?? 512;
        if (length == null || length > bound || connection.pending >= (upload ? 258 : 32)) {
            this.closeSocket(connection.socket, authenticated ? 'invalidPacket' : 'invalidTicket');
            return;
        }
        connection.pending++;
        connection.tail = connection.tail.then(async () => {
            if (connection.closed) return;
            try {
                if (!connection.authenticated) await this.authenticate(connection, data);
                else if (connection.role === 'play' || connection.role === 'bridge') this.forwardGame(connection, data);
                else await this.forwardControl(connection, data);
            } catch (error) {
                if (error instanceof Disconnect) this.closeSocket(connection.socket, error.message);
                else {
                    console.error('방 중계 제어 처리 실패', error.name);
                    this.closeSocket(connection.socket, 'unavailable', 1011);
                }
            }
        }).finally(() => { connection.pending--; });
        return connection.tail;
    }

    async authenticate(connection, data) {
        const key = bytes(data);
        if (key?.length !== keyBytes || connection.deadline <= this.now()) throw new Disconnect('invalidTicket');
        const proof = await sha256Hex(key);
        if (connection.closed) return;
        if (connection.deadline <= this.now()) throw new Disconnect('invalidTicket');
        const room = this.room;
        if (!room || room.ended) throw new Disconnect('invalidTicket');
        if (connection.role === 'host') this.authenticateHost(room, connection, proof);
        else if (connection.role === 'play') this.authenticatePlayer(room, connection, proof);
        else if (connection.role === 'bridge') this.authenticateBridge(room, connection, proof);
        else if (!(await this.migration.authenticate(connection, proof))) throw new Disconnect('invalidTicket');
        if (!connection.closed) connection.authenticated = true;
    }

    authenticateHost(room, connection, proof) {
        if (room.deadline <= this.now() || room.active || !timingSafeHexEqual(room.hostProof, proof)) {
            throw new Disconnect('invalidTicket');
        }
        room.hostProof = null;
        room.active = this.makeHostSession(connection, room.generation);
        this.sendReady(room.active, room.creator, false);
    }

    makeHostSession(connection, generation) {
        const now = this.now();
        const session = {
            socket: connection.socket, connection, generation, lastTick: 0, tickChangedAt: now, lastMessageAt: now,
            openingPhase: 0, openingDeadline: 0, listed: false, retiring: false, messages: 0, windowStart: now,
        };
        connection.session = session;
        return session;
    }

    sendReady(session, account, standby) {
        const room = this.room;
        const { title, minimumPlayers, capacity } = room.info;
        return this.sendControl(session, { kind: 'ready', title, minimumPlayers, capacity, creatorId: account.id,
            creatorNickname: account.nickname, version: room.version, dataHash: room.dataHash,
            generation: session.generation, standby });
    }

    authenticatePlayer(room, connection, proof) {
        const ticket = this.tickets.get(proof);
        this.tickets.delete(proof);
        if (!ticket || ticket.expiresAt <= this.now()) throw new Disconnect('invalidTicket');
        const key = newProof();
        if (connection.closed) return;
        if (!this.isLive(room) || this.room !== room) throw new Disconnect('roomNotFound');
        const error = this.canPlay(room, ticket.account.id);
        if (error) throw new Disconnect(error);
        const slot = {
            account: ticket.account, element: ticket.element, allowed: ticket.allowed, joinedAt: this.now(), awarded: false,
            player: connection.socket, bridge: null,
            order: ++room.nextOrder, capable: false, leaving: false, terminal: false, authoritySent: false,
            key: key.key, proof: key.proof, deadline: this.now() + pairTimeout,
        };
        connection.slot = slot;
        room.players.set(ticket.account.id, slot);
        this.invite(slot);
    }

    invite(slot) {
        const active = this.room?.active;
        if (!active || !slot.key || slot.player.readyState !== 1) return false;
        const bridgeKey = slot.key;
        slot.key = null;
        slot.deadline = this.now() + pairTimeout;
        const peer = { kind: 'peer', bridgeKey, accountId: slot.account.id, nickname: slot.account.nickname, startElement: slot.element };
        // 방장 PC의 방 서버는 대기실 원소 변경을 이 해금 범위 안으로 제한한다.
        if (slot.allowed !== null) peer.allowedElements = slot.allowed;
        return this.sendControl(active, peer);
    }

    authenticateBridge(room, connection, proof) {
        const active = room.active;
        if (!this.isLive(room) || !active || active.connection.closed || room.migrating) throw new Disconnect('invalidTicket');
        const now = this.now();
        const slot = [...room.players.values()].find((value) => !value.bridge && !value.leaving &&
            value.deadline > now && timingSafeHexEqual(value.proof, proof));
        if (!slot) throw new Disconnect('invalidTicket');
        const bridge = { socket: connection.socket, connection, generation: room.generation, source: active };
        connection.slot = slot;
        connection.bridge = bridge;
        slot.proof = null;
        slot.bridge = bridge;
        if (slot.account.id === room.creator.id) room.creatorPaired = true;
        if (!slot.authoritySent) {
            slot.authoritySent = true;
            this.migration.notice(slot, 0, room.generation, 0, slot.account.id === room.creator.id);
        }
        this.migration.bridgePaired();
    }

    async forwardControl(connection, data) {
        if (connection.role !== 'host') {
            if (connection.role === 'standby' && !this.allowMessage(connection, 20)) throw new Disconnect('rateLimited');
            await this.migration.message(connection, data);
            return;
        }
        if (!this.allowMessage(connection, 20)) throw new Disconnect('rateLimited');
        const state = parseHostControl(data);
        const room = this.room;
        const session = connection.session;
        if (!state || (state.generation != null && state.generation !== session.generation)) {
            throw new Disconnect('invalidPacket');
        }
        session.lastMessageAt = this.now();
        if (state.kind !== 'state') {
            if (!this.migration.hostMessage(session, state)) throw new Disconnect('invalidPacket');
            return;
        }
        if (room.active !== session || room.generation !== session.generation) return;
        const { count, running, tick } = state;
        if (!Number.isInteger(count) || count > room.info.capacity || typeof running !== 'boolean') {
            throw new Disconnect('invalidPacket');
        }
        const changed = count !== room.info.count || running !== room.info.running;
        const now = this.now();
        if (running && !room.info.running || (tick != null && tick !== session.lastTick)) session.tickChangedAt = now;
        if (running && tick === 0) this.observeOpening(session, state.openingPhase ?? 0, state.openingRemaining ?? 0);
        session.lastTick = tick ?? session.lastTick;
        room.lastState = now;
        if (running && room.runningSince === null) room.runningSince = now;
        room.info = { ...room.info, count, running };
        if (changed || room.lastListing === null || now - room.lastListing >= listingRenewal) await this.publishRoom();
        if (connection.closed || this.room !== room || room.active !== session) return;
        if (!session.listed) {
            session.listed = true;
            this.sendControl(session, { kind: 'listed' });
        }
        this.migration.hostMessage(session, state);
        this.migration.prepare();
    }

    observeOpening(session, phase, remaining) {
        // 정해진 연출 시간이 지났을 때 같은 단계의 하트비트로 틱 감시를 미루지 않는다.
        const maximum = phase === 1 ? 30_000 : phase === 2 ? 10_750 : 0;
        if (phase > 3 || remaining > maximum) throw new Disconnect('invalidPacket');
        if (phase <= session.openingPhase) return;
        session.openingPhase = phase;
        session.openingDeadline = this.now() + remaining;
    }

    async publishRoom() {
        const room = this.room;
        if (!room || room.ended) return;
        const directory = this.env.DIRECTORY.getByName('global');
        const generation = room.generation;
        const accepted = await directory.publish(room.info, room.creator.id, generation);
        if (this.room !== room || room.ended || room.generation !== generation) return;
        if (!accepted) {
            await this.closeRoom('unavailable');
            return;
        }
        room.lastListing = this.now();
    }

    allowMessage(counter, rate) {
        const now = this.now();
        if (now - counter.windowStart >= 1_000) {
            counter.windowStart = now;
            counter.messages = 0;
        }
        return ++counter.messages <= rate;
    }

    forwardGame(connection, data) {
        const room = this.room;
        if (!room || room.ended) return;
        const isPlayer = connection.role === 'play';
        const counter = isPlayer ? connection : connection.bridge.source;
        if (!this.allowMessage(counter, isPlayer ? this.commandLimit : maxHostMessagesPerSecond)) {
            this.closeSocket(connection.socket, 'rateLimited');
            return;
        }
        const length = bytes(data)?.length;
        if (length > (isPlayer ? maxFrameBytes : maxPayloadBytes)) {
            this.closeSocket(connection.socket, 'packetTooLarge');
            return;
        }
        if (isPlayer) this.forwardPlayer(room, connection, data);
        else this.forwardBridge(room, connection, data);
    }

    forwardPlayer(room, connection, data) {
        const frame = decodeFrame(data);
        const kind = frame?.payload[0];
        if (!frame || forbiddenFromPlayer.has(kind)) {
            this.closeSocket(connection.socket, 'invalidPacket');
            return;
        }
        if (frame.generation !== room.generation) return;
        const slot = connection.slot;
        if (kind === packet.capability) {
            if (frame.payload.length !== 2 || frame.payload[1] > 1) this.closeSocket(connection.socket, 'invalidPacket');
            else {
                slot.capable = frame.payload[1] === 1;
                this.migration.prepare();
            }
        } else if (kind === packet.leave) {
            if (frame.payload.length !== 1) this.closeSocket(connection.socket, 'invalidPacket');
            else if (room.creator.id === slot.account.id) {
                slot.leaving = true;
                this.migration.begin(true, slot.account.id);
            }
        } else if (!room.migrating && slot.bridge?.generation === frame.generation) {
            this.send(slot.bridge.socket, frame.payload);
        }
    }

    forwardBridge(room, connection, data) {
        const { bridge, slot } = connection;
        if (room.migrating || bridge.generation !== room.generation || slot.bridge !== bridge ||
            bridge.source !== room.active || room.active.connection.closed) return;
        const payload = bytes(data);
        const kind = payload?.[0];
        if (!payload?.length || forbiddenFromBridge.has(kind) || (kind === packet.sessionEnded && !validSessionEnded(payload))) {
            this.closeSocket(connection.socket, 'invalidPacket');
            return;
        }
        if (kind === packet.sessionEnded) slot.terminal = true;
        this.sendPlayer(slot, payload, bridge.generation);
    }

    sendControl(session, value) { return this.send(session.socket, JSON.stringify(value)); }
    sendPlayer(slot, value, generation = this.room.generation) { return this.send(slot.player, encodeFrame(generation, value)); }

    send(socket, data) {
        if (socket?.readyState !== 1) return false;
        if (socket.bufferedAmount > maxBacklog) {
            this.closeSocket(socket, 'unavailable', 1011);
            return false;
        }
        try { socket.send(data); return true; }
        catch (error) {
            console.warn('방 소켓 전송 실패', error.name);
            this.closeSocket(socket, 'unavailable', 1011);
            return false;
        }
    }

    closeSocket(socket, reason, code = 1008) {
        const connection = this.connections.get(socket);
        if (connection) connection.locallyClosing = true;
        if (socket && socket.readyState < 2) {
            try { socket.close(code, reason); }
            catch (error) { console.warn('방 소켓 종료 실패', error.name); }
        }
        if (connection) this.detach(connection, reason);
    }

    detach(connection, reason) {
        if (connection.closed) return;
        connection.closed = true;
        this.connections.delete(connection.socket);
        const room = this.room;
        if (!room || room.ended) return;
        const { role, slot, session } = connection;
        if (role === 'play' && slot && room.players.get(slot.account.id) === slot) {
            room.players.delete(slot.account.id);
            this.awardPlayed(room, slot);
            this.resetBridge(slot);
            this.migration.playerGone(slot);
            if (room.creatorPaired && room.players.size === 0) void this.closeRoom('roomClosed');
            else if (room.creator.id === slot.account.id && !room.migrating) this.migration.begin(true, slot.account.id);
            else this.migration.prepare();
        } else if (role === 'bridge' && slot && slot.bridge === connection.bridge) {
            slot.bridge = null;
            const terminal = connection.locallyClosing ? '' : safeTerminalCode(reason);
            if (terminal) {
                slot.terminal = true;
                this.dropPlayer(slot, terminal, 1008);
            } else if (!slot.leaving && !slot.terminal && !room.migrating && connection.bridge.source === room.active) {
                this.migration.begin(false, null);
            }
        } else if (role === 'host' && room.active === session && session && !session.retiring) {
            this.migration.begin(false, null);
        } else if (role === 'standby' || role.startsWith('migration/')) {
            this.migration.disconnected(connection);
        }
    }

    resetBridge(slot) {
        const previous = slot.bridge;
        slot.bridge = null;
        if (previous) this.closeSocket(previous.socket, '', 1000);
    }

    dropPlayer(slot, reason = 'roomClosed', code = 1000) { this.closeSocket(slot.player, reason, code); }

    sweep(now) {
        const room = this.room;
        if (!room || room.ended) return;
        if (!room.creatorPaired && room.deadline <= now) {
            void this.closeRoom('roomClosed');
            return;
        }
        for (const connection of this.connections.values()) {
            if (!connection.authenticated && connection.deadline <= now) this.closeSocket(connection.socket, 'invalidTicket');
        }
        const active = room.active;
        if (active && !active.connection.closed && !active.retiring) {
            const stalled = !room.migrating && !room.awaitingBridges && room.info.running &&
                now - active.tickChangedAt > this.settings.lossMs &&
                (active.lastTick !== 0 || now - active.openingDeadline > this.settings.lossMs);
            if (stalled || now - active.lastMessageAt > this.settings.lossMs) this.closeSocket(active.socket, 'unavailable', 1011);
        }
        for (const slot of room.players.values()) {
            if (!room.migrating && !slot.bridge && slot.proof && slot.key === null && slot.deadline <= now) {
                this.dropPlayer(slot, 'unavailable', 1008);
            }
        }
        if (!room.ended) this.migration.sweep(now);
    }

    /** 시작된 방에 머문 시간을 목록 객체의 계정 진행에 한 번만 기록한다. */
    awardPlayed(room, slot) {
        if (slot.awarded || room.runningSince === null) return;
        slot.awarded = true;
        const played = this.now() - Math.max(slot.joinedAt, room.runningSince);
        if (!(played > 0)) return;
        void Promise.resolve()
            .then(() => this.env.DIRECTORY.getByName('global').award(slot.account.id, room.info.id, played))
            .catch(error => console.warn('경험치 기록 실패', error?.name));
    }

    async closeRoom(reason) {
        const room = this.room;
        if (!room || room.ended) return;
        room.ended = true;
        clearInterval(this.timer);
        for (const slot of room.players.values()) this.awardPlayed(room, slot);
        for (const slot of room.players.values()) {
            this.migration.notice(slot, 4, room.generation, room.active?.lastTick ?? 0, slot.account.id === room.creator.id, reason);
        }
        for (const session of [room.active, room.standby?.session]) {
            if (session) this.sendControl(session, { kind: 'retire' });
        }
        this.migration.dispose();
        for (const { socket } of this.connections.values()) this.closeSocket(socket, reason, 1000);
        this.tickets.clear();
        this.room = null;
        try { await this.env.DIRECTORY.getByName('global').endRoom(room.info.id); }
        catch (error) { console.warn('중계 목록 정리 실패', error.name); }
    }
}
