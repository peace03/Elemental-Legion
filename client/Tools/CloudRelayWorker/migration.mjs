import { bytes, newProof, pairTimeout, parseHostControl, sha256Hex, timingSafeHexEqual } from './room-protocol.mjs';
import { ChunkBytes, MaxCompressedBytes, MigrationPhase, migrationPacket, readSnapshotMetadata,
    readTransferHeader, standbyPacket } from './migration-wire.mjs';

const Phase = MigrationPhase;
const maxParts = MaxCompressedBytes / ChunkBytes;

/** 인증된 방 서버 백업과 다음 호스트 세대의 수명을 관리한다. */
export class HostMigration {
    constructor(relay) {
        this.relay = relay;
        this.backup = null;
        this.upload = null;
        this.download = null;
        this.progress = null;
    }

    prepare() {
        const room = this.relay.room;
        if (!room?.creatorPaired || room.ended || room.standby !== null ||
            (this.progress !== null ? this.progress.phase !== 'candidate' : room.migrating)) return;
        const slots = this.remaining().filter(slot => slot.capable && slot.account.id !== room.creator.id &&
            !this.progress?.attempted.has(slot.account.id)).sort((left, right) => left.order - right.order);
        for (const slot of slots) {
            const { key, proof } = newProof();
            const candidate = { slot, proof, generation: room.generation + 1, session: null, ready: false,
                deadline: this.relay.now() + this.relay.settings.candidateMs };
            room.standby = candidate;
            if (this.relay.sendPlayer(slot, standbyPacket(room.info.id, key, candidate.generation))) return;
            if (room.standby === candidate) room.standby = null;
            slot.capable = false;
            if (room.ended || room.standby !== null) return;
        }
    }

    begin(graceful, leavingId) {
        const room = this.relay.room;
        if (!room || room.ended) return;
        if (this.progress !== null) {
            if (!graceful) this.activeLost();
            return;
        }
        if (this.remaining().length === 0) { this.relay.closeRoom('roomClosed'); return; }
        this.progress = {
            graceful: graceful && room.active !== null && !room.active.retiring,
            previous: room.active,
            leavingId,
            deadline: this.relay.now() + this.relay.settings.deadlineMs,
            candidate: null,
            attemptDeadline: null,
            attempted: new Set(),
            restore: null,
            phase: 'candidate',
        };
        if (!this.progress.graceful) this.fencePrevious();
        this.selectCandidate();
    }

    selectCandidate() {
        const progress = this.progress;
        const room = this.relay.room;
        if (!progress || !room || room.ended) return;
        this.prepare();
        const candidate = room.standby;
        if (candidate === null) {
            this.relay.closeRoom('migrationUnavailable');
            return;
        }
        progress.candidate = candidate;
        progress.attempted.add(candidate.slot.account.id);
        progress.attemptDeadline = Math.min(progress.deadline, this.relay.now() + this.relay.settings.candidateMs);
        progress.phase = 'candidate';
        if (candidate.ready) this.candidateReady();
    }

    candidateReady() {
        const progress = this.progress;
        if (!progress || progress.phase !== 'candidate' || !progress.candidate?.ready) return;
        if (this.backup !== null) {
            this.restore(progress.graceful ? 'warming' : 'restoring');
            return;
        }
        if (!progress.graceful) { this.relay.closeRoom('backupUnavailable'); return; }
        progress.phase = 'waitingBackup';
        if (!this.relay.sendControl(progress.previous, { kind: 'backup' })) this.activeLost();
    }

    restore(phase) {
        const progress = this.progress;
        const candidate = progress.candidate;
        if (this.backup === null || !candidate?.session) { this.failCandidate(); return; }
        progress.phase = phase;
        progress.restore = { backup: this.backup, served: false };
        const account = candidate.slot.account;
        if (!this.relay.sendControl(candidate.session, {
            kind: 'restore', snapshotGeneration: progress.restore.backup.generation,
            accounts: this.remaining().map(slot => slot.account.id), creatorId: account.id, creatorNickname: account.nickname,
        })) this.failCandidate();
    }

    restored(state) {
        const progress = this.progress;
        if (!progress || !['warming', 'restoring'].includes(progress.phase) || !progress.restore?.served ||
            state.tick !== progress.restore.backup.tick || state.backupNumber !== progress.restore.backup.number) return false;
        if (progress.phase === 'warming' && progress.graceful) {
            progress.phase = 'waitingFinal';
            this.relay.room.migrating = true;
            this.notify(Phase.Recovering, progress.candidate.generation);
            if (this.progress === progress && progress.phase === 'waitingFinal' &&
                !this.relay.sendControl(progress.previous, { kind: 'freeze', leavingAccountId: progress.leavingId })) this.activeLost();
        } else this.commit();
        return true;
    }

    commit() {
        const room = this.relay.room;
        const progress = this.progress;
        const candidate = progress.candidate;
        const players = this.remaining();
        if (room.standby !== candidate || !players.includes(candidate.slot) || candidate.session === null) {
            this.failCandidate();
            return;
        }

        // 승계 세대를 먼저 확정해 기존 서버와 연결에서 수신한 데이터가 섞이지 않게 한다.
        if (progress.previous !== null) progress.previous.retiring = true;
        room.migrating = true;
        room.awaitingBridges = true;
        room.generation = candidate.generation;
        room.creator = candidate.slot.account;
        room.active = candidate.session;
        room.dataProof = candidate.proof;
        room.standby = null;
        room.lastState = this.relay.now();
        room.lastListing = null;
        candidate.session.promoted = true;
        candidate.session.connection.role = 'host';
        progress.phase = 'activating';
        this.closeTransfer('upload');
        this.closeTransfer('download');
        for (const slot of players) this.relay.resetBridge(slot);

        this.notify(Phase.Resyncing, room.generation);
        if (this.progress === progress && progress.candidate === candidate && progress.phase === 'activating' &&
            !this.relay.sendControl(room.active, {
            kind: 'activate', accounts: players.map(slot => slot.account.id),
            creatorId: room.creator.id, creatorNickname: room.creator.nickname,
        })) this.failCandidate();
    }

    hostMessage(session, state) {
        const room = this.relay.room;
        const progress = this.progress;
        // 활성화 직전의 하트비트가 제어 소켓에 남아 있을 수 있다.
        if (state.kind === 'standbyReady') return room?.active === session && session.promoted && state.generation === session.generation;
        if (state.kind === 'checkpoint') {
            if (progress?.phase === 'waitingFinal' && progress.previous === session && state.final === true &&
                this.backup?.generation === session.generation && this.backup.number === state.backupNumber &&
                this.backup.tick === state.tick) this.restore('restoring');
            return true;
        }
        if (state.kind !== 'state' || progress?.phase !== 'activating' || room?.active !== session) return false;

        progress.phase = 'pairing';
        room.migrating = false;
        for (const slot of this.remaining()) {
            if (this.progress !== progress || progress.phase !== 'pairing') break;
            const { key, proof } = newProof();
            slot.key = key;
            slot.proof = proof;
            slot.deadline = this.relay.now() + pairTimeout;
            this.relay.invite(slot);
        }
        this.bridgePaired();
        return false;
    }

    bridgePaired() {
        const progress = this.progress;
        if (progress?.phase !== 'pairing') return;
        const room = this.relay.room;
        const players = this.remaining();
        if (players.length === 0) { this.relay.closeRoom('roomClosed'); return; }
        if (players.some(slot => slot.bridge?.generation !== room.generation)) return;
        room.awaitingBridges = false;
        this.progress = null;
        for (const slot of room.players.values()) {
            if (!slot.leaving) continue;
            this.notice(slot, Phase.None, room.generation, progress.restore.backup.tick, false, 'left');
            this.relay.dropPlayer(slot, 'left');
        }
        this.retire(progress.previous);
        this.prepare();
    }

    activeLost() {
        const progress = this.progress;
        if (!progress) return;
        if (['activating', 'pairing'].includes(progress.phase)) { this.failCandidate(); return; }
        if (!progress.graceful) return;
        const previousPhase = progress.phase;
        this.fencePrevious();
        if (previousPhase === 'waitingFinal') this.restore('restoring');
        else if (previousPhase === 'waitingBackup') this.candidateReadyAfterLoss();
    }

    candidateReadyAfterLoss() {
        if (this.backup === null) this.relay.closeRoom('backupUnavailable');
        else this.restore('restoring');
    }

    fencePrevious() {
        const room = this.relay.room;
        const progress = this.progress;
        const previous = progress.previous;
        progress.graceful = false;
        progress.previous = null;
        room.migrating = true;
        this.closeTransfer('upload');
        this.retire(previous);
        this.notify(Phase.Recovering, room.generation + 1);
    }

    failCandidate() {
        const progress = this.progress;
        const room = this.relay.room;
        if (!progress || !room) return;
        const failed = progress.candidate;
        const fenced = failed !== null && room.generation >= failed.generation;
        // 소켓 종료 콜백이 와도 이전 후보를 다시 처리하지 않게 먼저 상태를 해제한다.
        progress.phase = 'candidate';
        progress.candidate = null;
        progress.restore = null;
        if (room.standby === failed) room.standby = null;
        if (failed !== null) failed.slot.capable = false;
        if (fenced) {
            room.migrating = true;
            room.awaitingBridges = false;
            this.closeTransfer('upload');
            this.fencePrevious();
        } else if (progress.graceful && room.migrating) {
            room.migrating = false;
            if (this.relay.sendControl(progress.previous, { kind: 'resume' })) this.notify(Phase.None, room.generation);
            else this.fencePrevious();
        }
        this.closeTransfer('download');
        this.retire(failed?.session);
        if (this.relay.now() >= progress.deadline) this.relay.closeRoom('migrationUnavailable');
        else this.selectCandidate();
    }

    playerGone(slot) {
        const room = this.relay.room;
        if (!room) return;
        if (this.progress?.candidate?.slot === slot) { this.failCandidate(); return; }
        if (room.standby?.slot === slot) this.dropStandby();
        this.bridgePaired();
        this.prepare();
    }

    sweep(now) {
        const room = this.relay.room;
        if (!room) return;
        if (this.upload && this.upload.deadline <= now) this.closeTransfer('upload', 'invalidPacket');
        const candidate = room.standby;
        if (candidate !== null && (candidate.session === null ? candidate.deadline <= now :
            candidate.session.lastMessageAt + this.relay.settings.lossMs <= now)) {
            if (candidate === this.progress?.candidate) this.failCandidate();
            else { this.dropStandby(); this.prepare(); }
        }
        if (this.progress && (this.progress.attemptDeadline <= now || this.progress.deadline <= now)) this.failCandidate();
    }

    authenticate(connection, proof) {
        const room = this.relay.room;
        if (!room) return false;
        if (connection.role === 'standby') {
            const candidate = room.standby;
            if (candidate === null || candidate.session !== null || candidate.deadline <= this.relay.now() ||
                !this.remaining().includes(candidate.slot) || !timingSafeHexEqual(proof, candidate.proof)) return false;
            const session = this.relay.makeHostSession(connection, candidate.generation);
            connection.session = candidate.session = session;
            return this.relay.sendReady(session, candidate.slot.account, true);
        }
        if (connection.role === 'migration/upload') {
            if (this.upload !== null || room.active === null || room.active.retiring ||
                !timingSafeHexEqual(proof, room.dataProof)) return false;
            connection.session = room.active;
            this.upload = { connection, session: room.active, transfer: null, validating: false, deadline: this.uploadDeadline() };
            return true;
        }
        const progress = this.progress;
        const candidate = room.standby;
        if (connection.role !== 'migration/download' || this.download !== null || candidate === null ||
            candidate.session === null || progress?.candidate !== candidate || !progress.restore || progress.restore.served ||
            !timingSafeHexEqual(proof, candidate.proof)) return false;
        connection.session = candidate.session;
        this.download = { connection, candidate };
        return true;
    }

    async message(connection, data) {
        if (connection.role === 'migration/upload') { await this.receiveUpload(connection, data); return; }
        if (connection.role === 'migration/download') { this.sendDownload(connection, data); return; }

        const candidate = this.relay.room?.standby;
        const state = parseHostControl(data);
        if (!candidate || candidate.session !== connection.session || !state || state.generation !== candidate.generation) {
            this.relay.closeSocket(connection.socket, 'invalidPacket');
            return;
        }
        candidate.session.lastMessageAt = this.relay.now();
        if (state.kind === 'standbyReady') {
            candidate.ready = true;
            this.candidateReady();
        } else if (state.kind !== 'readyForActivation' || !this.restored(state)) {
            this.relay.closeSocket(connection.socket, 'invalidPacket');
        }
    }

    disconnected(connection) {
        if (connection === this.upload?.connection) this.upload = null;
        if (connection === this.download?.connection) this.download = null;
        if (connection.role !== 'standby' || !connection.session || this.relay.room?.standby?.session !== connection.session) return;
        if (this.relay.room.standby === this.progress?.candidate) this.failCandidate();
        else { this.dropStandby(); this.prepare(); }
    }

    uploadDeadline() {
        return this.relay.now() + this.relay.settings.candidateMs + this.relay.settings.backupMs;
    }

    async receiveUpload(connection, data) {
        const upload = this.upload;
        const room = this.relay.room;
        if (!room || upload?.connection !== connection || room.active !== upload.session || upload.session.retiring) {
            this.relay.closeSocket(connection.socket, 'invalidPacket');
            return;
        }
        if (upload.deadline <= this.relay.now() || upload.validating) { this.closeTransfer('upload', 'invalidPacket'); return; }
        if (upload.transfer === null) {
            const header = readTransferHeader(data);
            if (header === null) { this.closeTransfer('upload', 'invalidPacket'); return; }
            upload.transfer = { ...header, bytes: new Uint8Array(header.length), offset: 0, parts: 0 };
            return;
        }
        const chunk = bytes(data);
        const transfer = upload.transfer;
        if (!chunk || chunk.length > ChunkBytes || chunk.length > transfer.length - transfer.offset) {
            this.closeTransfer('upload', 'invalidPacket');
            return;
        }
        if (chunk.length !== 0) {
            if (++transfer.parts > maxParts) { this.closeTransfer('upload', 'invalidPacket'); return; }
            transfer.bytes.set(chunk, transfer.offset);
            transfer.offset += chunk.length;
            return;
        }

        upload.validating = true;
        try {
            if (transfer.offset !== transfer.length || !timingSafeHexEqual(await sha256Hex(transfer.bytes), transfer.sha256))
                throw new Error('invalidPacket');
            const metadata = await readSnapshotMetadata(transfer.bytes, room);
            if (this.upload !== upload || upload.session !== room.active || upload.session.retiring) return;
            if (upload.deadline <= this.relay.now() || this.backup?.generation === metadata.generation &&
                (metadata.number <= this.backup.number || metadata.tick < this.backup.tick)) throw new Error('invalidPacket');
            this.backup = { ...metadata, ...transfer, at: this.relay.now() };
            upload.transfer = null;
            upload.validating = false;
            upload.deadline = this.uploadDeadline();
            connection.socket.send('OK');
            if (this.progress?.phase === 'waitingBackup') this.restore('warming');
        } catch {
            if (this.upload === upload) this.closeTransfer('upload', 'invalidPacket');
        }
    }

    sendDownload(connection, data) {
        const transfer = this.download;
        const progress = this.progress;
        if (!transfer || transfer.connection !== connection || progress?.candidate !== transfer.candidate ||
            !progress.restore || progress.restore.served || data !== 'NEXT') {
            this.relay.closeSocket(connection.socket, 'invalidPacket');
            return;
        }
        const snapshot = progress.restore.backup;
        const socket = connection.socket;
        try {
            if (socket.bufferedAmount > MaxCompressedBytes) { this.closeTransfer('download', 'rateLimited'); return; }
            socket.send(JSON.stringify({ length: snapshot.length, sha256: snapshot.sha256 }));
            for (let offset = 0; offset < snapshot.length; offset += ChunkBytes) socket.send(snapshot.bytes.subarray(offset, offset + ChunkBytes));
            socket.send(new Uint8Array(0));
            progress.restore.served = true;
        } catch { this.closeTransfer('download', 'invalidPacket'); }
    }

    closeTransfer(name, reason = '') {
        const transfer = this[name];
        this[name] = null;
        if (transfer !== null) this.relay.closeSocket(transfer.connection.socket, reason, reason ? 1008 : 1000);
    }

    dropStandby() {
        const room = this.relay.room;
        const previous = room?.standby;
        if (!previous) return;
        room.standby = null;
        previous.slot.capable = false;
        this.retire(previous.session);
    }

    retire(session) {
        if (!session) return;
        session.retiring = true;
        this.relay.sendControl(session, { kind: 'retire' });
        this.relay.closeSocket(session.socket, '', 1000);
    }

    remaining() {
        return [...this.relay.room.players.values()].filter(slot => !slot.leaving && !slot.terminal && slot.player.readyState === 1);
    }

    notify(phase, generation) {
        const room = this.relay.room;
        for (const slot of room.players.values()) this.notice(slot, phase, generation, this.backup?.tick ?? 0, slot.account.id === room.creator.id);
    }

    notice(slot, phase, generation, tick, isHost, reason = '') {
        const age = this.backup === null ? -1 : Math.min(2_147_483_647, Math.max(0, this.relay.now() - this.backup.at));
        this.relay.sendPlayer(slot, migrationPacket(phase, generation, tick, isHost, age, reason));
    }

    dispose() {
        const previous = this.progress?.previous;
        this.progress = null;
        this.backup = null;
        this.closeTransfer('upload');
        this.closeTransfer('download');
        if (previous !== this.relay.room?.active) this.retire(previous);
    }
}
