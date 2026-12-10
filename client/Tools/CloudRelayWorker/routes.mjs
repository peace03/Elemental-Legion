const ticketRoute = /^\/rooms\/([a-f0-9]{32})\/tickets$/u;
const socketRoute = /^\/rooms\/([a-f0-9]{32})\/(?:play|host|bridge|standby|migration\/upload|migration\/download)$/u;

const errorStatus = {
    invalidRequest: 400,
    invalidNickname: 400,
    invalidRoom: 400,
    invalidPassword: 400,
    invalidElement: 400,
    versionMismatch: 400,
    dataMismatch: 400,
    invalidAccount: 401,
    roomCreationDisabled: 403,
    passwordRequired: 403,
    incorrectPassword: 403,
    roomNotFound: 404,
    upgradeRequired: 426,
    rateLimited: 429,
    unavailable: 503,
};

export function reply(body, status = 200, headers = {}) {
    return Response.json(body, { status, headers: { 'Cache-Control': 'no-store', ...headers } });
}

export function reject(error, status, headers) {
    const knownStatus = Object.hasOwn(errorStatus, error) ? errorStatus[error] : 409;
    return reply({ error }, status ?? knownStatus, headers);
}

export function directoryRoute(path) {
    if (path === '/rooms') return { action: 'list', method: 'GET' };
    if (path === '/accounts') return { action: 'register', method: 'POST' };
    if (path === '/hosted-rooms') return { action: 'create', method: 'POST' };
    // 계정 진행(경험치·주력 원소 해금). .NET 온라인 중계와 같은 경로·응답 형식이다.
    if (path === '/progression') return { action: 'progress', method: 'GET' };
    if (path === '/progression/unlock') return { action: 'unlock', method: 'POST' };
    const ticket = path.match(ticketRoute);
    return ticket ? { action: 'ticket', method: 'POST', roomId: ticket[1] } : null;
}

export async function routeRequest(request, env) {
    const url = new URL(request.url);
    if (url.search) return reject('roomNotFound');
    if (url.protocol !== 'https:' && !['localhost', '127.0.0.1', '[::1]'].includes(url.hostname)) {
        return reject('invalidRequest');
    }

    try {
        const route = directoryRoute(url.pathname);
        if (route) {
            if (request.method !== route.method) return reject('invalidRequest', 405, { Allow: route.method });
            return await env.DIRECTORY.getByName('global').fetch(request);
        }
        const socket = url.pathname.match(socketRoute);
        if (!socket) return reject('roomNotFound');
        if (request.method !== 'GET') return reject('invalidRequest', 405, { Allow: 'GET' });
        if (request.headers.get('Upgrade')?.toLowerCase() !== 'websocket') {
            return reject('upgradeRequired', undefined, { Upgrade: 'websocket' });
        }
        return await env.ROOMS.getByName(socket[1]).fetch(request);
    } catch {
        // 실행 환경과 내부 RPC 오류의 세부 내용은 공개 응답에서 숨긴다.
        return reject('unavailable');
    }
}
