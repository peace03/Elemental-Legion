// 계정 진행(경험치·주력 원소 해금). .NET 온라인 중계의 FileProgressionStore와 같은 규칙이다.
// 기록은 목록 객체(전역 Durable Object)의 저장소에만 쓰고, 클라이언트가 보낸 경험치·해금 값은 받지 않는다.
// 경험치는 방 객체가 직접 본 '시작된 방' 참여 시간으로만 주고, 같은 방에서 받는 양은 판 상한을 넘지 않는다.

const recordVersion = 1;
const minuteMs = 60_000;
const accountId = /^[a-f0-9]{32}$/u;
const roomId = /^[a-f0-9]{32}$/u;
const elementId = /^[a-z_]{1,32}$/u;

function indexList(value, count) {
    const list = typeof value === 'string' && value.length ? value.split(',') : [];
    if (!list.length || list.length > 64 || !list.every(item => /^\d{1,2}$/u.test(item))) return null;
    const numbers = list.map(Number);
    return numbers.every(index => index < count) && new Set(numbers).size === numbers.length ? numbers : null;
}

function integer(value, min, max) {
    const number = Number(value);
    return Number.isInteger(number) && number >= min && number <= max ? number : null;
}

/** 배포 변수(profile.mjs)에서 진행 규칙을 읽는다. 하나라도 잘못되면 중계를 시작하지 않는다. */
export function progressionRules(env) {
    const ids = typeof env.ELEMENT_IDS === 'string' ? env.ELEMENT_IDS.split(',') : [];
    const valid = ids.length > 0 && ids.length <= 64 && ids.every(id => elementId.test(id)) && new Set(ids).size === ids.length;
    const starting = valid ? indexList(env.START_ELEMENTS, ids.length) : null;
    const defaults = valid ? indexList(env.PROGRESSION_DEFAULT, ids.length) : null;
    const rules = {
        ids, starting, defaults,
        unlockCost: integer(env.PROGRESSION_UNLOCK_COST, 1, 1_000_000),
        xpPerMinute: integer(env.PROGRESSION_XP_PER_MINUTE, 0, 1_000_000),
        matchCap: integer(env.PROGRESSION_XP_PER_MATCH_CAP, 0, 1_000_000),
        matchBonus: integer(env.PROGRESSION_MATCH_BONUS, 0, 1_000_000),
        minimumMinutes: integer(env.PROGRESSION_MINIMUM_MINUTES, 0, 1440),
    };
    if (!valid || !starting || !defaults || defaults.some(index => !starting.includes(index)) ||
        Object.values(rules).some(value => value === null)) {
        throw new Error('계정 진행 설정이 올바르지 않습니다.');
    }
    rules.defaultMask = defaults.reduce((mask, index) => mask | (1n << BigInt(index)), 0n);
    rules.defaultElement = defaults[0];
    return rules;
}

const recordKey = id => `progress:${id}`;

/** 목록 객체 저장소 위의 계정 진행 기록. 모든 쓰기는 transactionSync 안에서 읽고 고친다. */
export class ProgressionLedger {
    #storage;
    #rules;

    constructor(storage, rules) {
        this.#storage = storage;
        this.#rules = rules;
    }

    get defaultElement() { return this.#rules.defaultElement; }

    #load(id) {
        if (typeof id !== 'string' || !accountId.test(id)) throw new Error('계정 ID가 잘못됐습니다.');
        const saved = this.#storage.kv.get(recordKey(id));
        if (saved === undefined) return { version: recordVersion, xp: 0, unlocked: this.#rules.defaultMask.toString(), lastRoom: null, roomXp: 0 };
        let unlocked;
        try { unlocked = BigInt(saved?.unlocked); } catch { unlocked = -1n; }
        if (!saved || saved.version !== recordVersion || !Number.isSafeInteger(saved.xp) || saved.xp < 0 ||
            !Number.isSafeInteger(saved.roomXp) || saved.roomXp < 0 || unlocked < 0n ||
            (unlocked >> BigInt(this.#rules.ids.length)) !== 0n ||
            (saved.lastRoom !== null && (typeof saved.lastRoom !== 'string' || !roomId.test(saved.lastRoom)))) {
            throw new Error('진행 기록이 손상됐습니다.');
        }
        // 데이터에서 기본 해금이 늘어나면 기존 계정도 받는다.
        return { ...saved, unlocked: (unlocked | this.#rules.defaultMask).toString() };
    }

    #view(record) {
        const mask = BigInt(record.unlocked);
        const choices = this.#rules.starting.map(index => this.#rules.ids[index]);
        const unlocked = this.#rules.starting.filter(index => (mask >> BigInt(index)) & 1n).map(index => this.#rules.ids[index]);
        return { xp: record.xp, unlocked, choices, unlockCost: this.#rules.unlockCost };
    }

    get(id) { return this.#view(this.#load(id)); }

    /** 계정이 해금한 원소 비트. 입장권과 대기실 원소 변경 검증에 쓴다. */
    unlockedMask(id) { return BigInt(this.#load(id).unlocked); }

    isUnlocked(id, element) {
        return Number.isInteger(element) && element >= 0 && element < this.#rules.ids.length &&
            ((this.unlockedMask(id) >> BigInt(element)) & 1n) === 1n;
    }

    /** 경험치를 써서 시작 원소 하나를 해금한다. 성공하면 { view }, 실패하면 { error }다. */
    unlock(id, element) {
        const index = typeof element === 'string' ? this.#rules.ids.indexOf(element) : -1;
        if (index < 0 || !this.#rules.starting.includes(index)) return { error: 'invalidElement' };
        return this.#storage.transactionSync(() => {
            const record = this.#load(id);
            const mask = BigInt(record.unlocked);
            if ((mask >> BigInt(index)) & 1n) return { error: 'alreadyUnlocked' };
            if (record.xp < this.#rules.unlockCost) return { error: 'insufficientXp' };
            const next = { ...record, xp: record.xp - this.#rules.unlockCost, unlocked: (mask | (1n << BigInt(index))).toString() };
            this.#storage.kv.put(recordKey(id), next);
            return { view: this.#view(next) };
        });
    }

    /**
     * 시작된 방에 머문 시간만큼 경험치를 준다. 최소 시간 미만이면 0이고 같은 방에서 받은 합은 판 상한을 넘지 않는다.
     * 방 객체만 호출한다(공개 경로 없음).
     */
    award(id, room, playedMs) {
        if (typeof room !== 'string' || !roomId.test(room) || !Number.isFinite(playedMs) || playedMs <= 0) return 0;
        const minutes = Math.floor(playedMs / minuteMs);
        if (minutes < this.#rules.minimumMinutes) return 0;
        const earned = minutes * this.#rules.xpPerMinute + this.#rules.matchBonus;
        return this.#storage.transactionSync(() => {
            const record = this.#load(id);
            const already = record.lastRoom === room ? record.roomXp : 0;
            const grant = Math.max(0, Math.min(earned, this.#rules.matchCap - already));
            if (grant === 0) return 0;
            const xp = Math.min(Number.MAX_SAFE_INTEGER, record.xp + grant);
            this.#storage.kv.put(recordKey(id), { ...record, xp, lastRoom: room, roomXp: already + grant });
            return grant;
        });
    }
}
