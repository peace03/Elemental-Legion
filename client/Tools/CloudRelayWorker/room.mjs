import { DurableObject } from 'cloudflare:workers';
import { HostMigration } from './migration.mjs';
import { RoomRelay } from './room-state.mjs';

/** Cloudflare의 방별 Durable Object에 기존 게임 연결을 연결한다. */
export class RelayRoom extends DurableObject {
    constructor(ctx, env) {
        super(ctx, env);
        this.relay = new RoomRelay(env, HostMigration);
    }

    reserve(spec) { return this.relay.reserve(spec); }
    issueTicket(spec) { return this.relay.issueTicket(spec); }
    fetch(request) { return this.relay.upgrade(request); }
}
