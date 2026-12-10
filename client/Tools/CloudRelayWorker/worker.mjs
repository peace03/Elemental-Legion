import { DurableObject } from 'cloudflare:workers';
import { DirectoryState } from './directory.mjs';
import { routeRequest } from './routes.mjs';
export { RelayRoom } from './room.mjs';

export class RelayDirectory extends DurableObject {
    #directory;

    constructor(ctx, env) {
        super(ctx, env);
        this.#directory = new DirectoryState(ctx.storage, env);
    }

    fetch(request) { return this.#directory.fetch(request); }

    publish(roomInfo, creatorId, generation) { return this.#directory.publish(roomInfo, creatorId, generation); }

    endRoom(roomId) { return this.#directory.endRoom(roomId); }

    award(accountId, roomId, playedMs) { return this.#directory.award(accountId, roomId, playedMs); }
}

export default { fetch: routeRequest };
