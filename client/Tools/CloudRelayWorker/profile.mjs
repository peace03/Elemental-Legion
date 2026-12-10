import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';

const source = readFileSync(new URL('../../../shared/Data/gamedata.json', import.meta.url), 'utf8')
    .replace(/^\uFEFF/, '').replace(/\r\n?/g, '\n');
const data = JSON.parse(source);
const protocol = readFileSync(new URL('../../../shared/Runtime/Net/Protocol.cs', import.meta.url), 'utf8');
const version = Number(protocol.match(/\bpublic\s+const\s+ushort\s+Version\s*=\s*(\d+)\s*;/)?.[1]);
const indices = new Map(data.elements.map((element, index) => [element.id, index]));
const start = data.start.allowedElements.map(id => indices.get(id));
const server = data.server;
const migration = server.hostMigration;
const positive = value => typeof value === 'number' && Number.isFinite(value) && value > 0;
const positiveInt = value => positive(value) && Number.isInteger(value);
const progression = data.progression;
const unlockDefaults = (progression?.defaultUnlocked ?? []).map(id => indices.get(id));
const ranged = (value, min, max) => Number.isInteger(value) && value >= min && value <= max;

// C# GameDataDocument와 같은 줄바꿈으로 해시를 계산한다.
if (!positiveInt(version) || version > 65535 || !start.length ||
    start.some(index => data.elements[index]?.group !== 'nature') || new Set(start).size !== start.length ||
    !positiveInt(server.maxPlayers) || server.maxPlayers > 63 || !positiveInt(server.commandRateLimitPerSecond) ||
    !['backupSeconds', 'heartbeatSeconds', 'lossSeconds', 'candidateSeconds', 'deadlineSeconds', 'noticeSeconds']
        .every(name => positive(migration[name])) || migration.lossSeconds <= migration.heartbeatSeconds ||
    migration.deadlineSeconds < migration.candidateSeconds ||
    // 진행(경험치·해금) 규칙은 .NET GameRules와 같은 범위로 검사한다.
    !unlockDefaults.length || unlockDefaults.some(index => !start.includes(index)) ||
    !ranged(progression.unlockCost, 1, 1_000_000) || !ranged(progression.xpPerMinute, 0, 1_000_000) ||
    !ranged(progression.xpPerMatchCap, 0, 1_000_000) || !ranged(progression.matchBonus, 0, 1_000_000) ||
    !ranged(progression.minimumMinutes, 0, 1440)) {
    throw new Error('중계기의 프로토콜 버전과 게임 데이터 설정을 확인하세요.');
}

process.stdout.write(JSON.stringify({
    PROTOCOL_VERSION: version,
    GAME_DATA_HASH: createHash('sha256').update(source).digest('hex'),
    START_ELEMENTS: start.join(','),
    ELEMENT_IDS: data.elements.map(element => element.id).join(','),
    PROGRESSION_DEFAULT: unlockDefaults.join(','),
    PROGRESSION_UNLOCK_COST: progression.unlockCost,
    PROGRESSION_XP_PER_MINUTE: progression.xpPerMinute,
    PROGRESSION_XP_PER_MATCH_CAP: progression.xpPerMatchCap,
    PROGRESSION_MATCH_BONUS: progression.matchBonus,
    PROGRESSION_MINIMUM_MINUTES: progression.minimumMinutes,
    MAX_ROOM_PLAYERS: Math.min(15, server.maxPlayers),
    COMMAND_RATE_LIMIT: server.commandRateLimitPerSecond,
    MIGRATION_BACKUP_SECONDS: migration.backupSeconds,
    MIGRATION_HEARTBEAT_SECONDS: migration.heartbeatSeconds,
    MIGRATION_LOSS_SECONDS: migration.lossSeconds,
    MIGRATION_CANDIDATE_SECONDS: migration.candidateSeconds,
    MIGRATION_DEADLINE_SECONDS: migration.deadlineSeconds,
    MIGRATION_NOTICE_SECONDS: migration.noticeSeconds,
}) + '\n');
