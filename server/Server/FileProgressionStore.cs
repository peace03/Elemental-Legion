using System.Text.Json;
using ElementalLegion.Shared.Data;

namespace ElementalLegion.Server;

/// <summary>계정의 경험치와 해금한 주력 원소다. 응답·표시용 사본이다.</summary>
public sealed record ProgressionView(long Xp, IReadOnlyList<string> Unlocked, IReadOnlyList<string> Choices, int UnlockCost);

/// <summary>
/// 메타 진행(경험치·주력 원소 해금)을 계정별 파일에 저장한다. 서버(중계)만 쓰며 클라이언트가 보낸 값은 받지 않는다.
/// 경험치는 중계가 직접 관측한 접속 시간으로만 주고, 같은 방에서 받는 양은 상한이 있다.
/// 해금은 시작 원소 안에서의 수평 선택이며 능력치를 바꾸지 않는다.
/// </summary>
public sealed class FileProgressionStore
{
    private const int Version = 1;
    private const int MaxRecordBytes = 1024;
    private readonly string directory;
    private readonly GameRules rules;
    private readonly object gate = new();
    private readonly Dictionary<string, ProgressRecord> cache = new(StringComparer.Ordinal);
    private readonly ulong defaultMask;

    private sealed record ProgressRecord(int Version, string Id, long Xp, ulong Unlocked, string? LastRoom, long RoomXp);

    public FileProgressionStore(string directory, GameRules rules)
    {
        this.directory = Path.GetFullPath(directory);
        this.rules = rules;
        Directory.CreateDirectory(this.directory);
        foreach (int element in rules.ProgressionDefaultUnlocked) defaultMask |= 1UL << element;
    }

    /// <summary>해금하지 않은 계정이 고를 기본 주력 원소다(데이터 첫 기본 해금 원소).</summary>
    public int DefaultElement => rules.ProgressionDefaultUnlocked[0];

    public ProgressionView Get(string accountId)
    {
        lock (gate) return View(Load(accountId));
    }

    public bool IsUnlocked(string accountId, int element)
    {
        if (element < 0 || element >= rules.Elements.Count) return false;
        lock (gate) return (Load(accountId).Unlocked & (1UL << element)) != 0;
    }

    /// <summary>계정이 해금한 원소 비트를 돌려준다. 대기실 원소 변경 검증에 쓴다.</summary>
    public ulong UnlockedMask(string accountId)
    {
        lock (gate) return Load(accountId).Unlocked;
    }

    /// <summary>경험치를 써서 시작 원소 하나를 해금한다. 실패하면 오류 코드를 돌려준다.</summary>
    public string? Unlock(string accountId, string? elementId, out ProgressionView? view)
    {
        view = null;
        if (elementId == null || !rules.TryElementIndex(elementId, out int element) || !rules.StartingElements.Contains(element))
            return "invalidElement";
        lock (gate)
        {
            ProgressRecord record = Load(accountId);
            if ((record.Unlocked & (1UL << element)) != 0) return "alreadyUnlocked";
            if (record.Xp < rules.ProgressionUnlockCost) return "insufficientXp";
            record = record with { Xp = record.Xp - rules.ProgressionUnlockCost, Unlocked = record.Unlocked | 1UL << element };
            Save(record);
            view = View(record);
            return null;
        }
    }

    /// <summary>
    /// 시작된 방에 머문 시간만큼 경험치를 준다. 최소 시간 미만이면 0이고, 같은 방에서 받은 합은 판 상한을 넘지 않는다.
    /// </summary>
    public long Award(string accountId, string roomId, TimeSpan played)
    {
        if (played <= TimeSpan.Zero) return 0;
        long minutes = (long)Math.Floor(played.TotalMinutes);
        if (minutes < rules.ProgressionMinimumMinutes) return 0;
        long earned = minutes * rules.ProgressionXpPerMinute + rules.ProgressionMatchBonus;
        lock (gate)
        {
            ProgressRecord record = Load(accountId);
            long already = string.Equals(record.LastRoom, roomId, StringComparison.Ordinal) ? record.RoomXp : 0;
            long grant = Math.Max(0, Math.Min(earned, rules.ProgressionXpPerMatchCap - already));
            if (grant == 0) return 0;
            record = record with { Xp = record.Xp > long.MaxValue - grant ? long.MaxValue : record.Xp + grant, LastRoom = roomId, RoomXp = already + grant };
            Save(record);
            return grant;
        }
    }

    private ProgressionView View(ProgressRecord record)
    {
        var unlocked = new List<string>();
        var choices = new List<string>();
        foreach (int element in rules.StartingElements)
        {
            choices.Add(rules.Elements[element].Id);
            if ((record.Unlocked & (1UL << element)) != 0) unlocked.Add(rules.Elements[element].Id);
        }
        return new ProgressionView(record.Xp, unlocked, choices, rules.ProgressionUnlockCost);
    }

    private ProgressRecord Load(string accountId)
    {
        if (!IsAccountId(accountId)) throw new ArgumentException("계정 ID가 잘못됐습니다.", nameof(accountId));
        if (cache.TryGetValue(accountId, out ProgressRecord? cached)) return cached;
        string path = RecordPath(accountId);
        ProgressRecord record = new(Version, accountId, 0, defaultMask, null, 0);
        if (File.Exists(path))
        {
            var info = new FileInfo(path);
            if (info.Length > MaxRecordBytes) throw new InvalidDataException("진행 기록이 너무 큽니다.");
            ProgressRecord? saved = JsonSerializer.Deserialize<ProgressRecord>(File.ReadAllBytes(path));
            if (saved == null || saved.Version != Version || saved.Id != accountId || saved.Xp < 0 || saved.RoomXp < 0 ||
                (saved.Unlocked >> rules.Elements.Count) != 0)
                throw new InvalidDataException("진행 기록이 손상됐습니다.");
            // 데이터에서 기본 해금이 늘어나면 기존 계정도 받는다.
            record = saved with { Unlocked = saved.Unlocked | defaultMask };
        }
        cache[accountId] = record;
        return record;
    }

    private void Save(ProgressRecord record)
    {
        string path = RecordPath(record.Id);
        string pending = path + ".tmp";
        try
        {
            using (var stream = new FileStream(pending, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, record);
                stream.Flush(true);
            }
            File.Move(pending, path, overwrite: true);
            cache[record.Id] = record;
        }
        finally { File.Delete(pending); }
    }

    private string RecordPath(string accountId) => Path.Combine(directory, accountId + ".progress");
    private static bool IsAccountId(string value) => value.Length == 32 && value.All(Uri.IsHexDigit);
}
