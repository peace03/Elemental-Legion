using System;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace ElementalLegion.Shared.Net
{

/// <summary>경기 시작에 참여한 사람만 준비에 포함하며 월드 틱과 별도의 단조 시계를 사용한다.</summary>
internal sealed class MatchOpening
{
    internal const int PreparationMilliseconds = 30_000;
    internal const int ScheduleLeadMilliseconds = 750;
    private readonly HashSet<int> waiting = new HashSet<int>();
    internal ulong Id { get; private set; }
    internal MatchOpeningPhase Phase { get; private set; }
    internal long Deadline { get; private set; }
    private long start;
    internal bool BlocksPlay => Phase is MatchOpeningPhase.Preparing or MatchOpeningPhase.Scheduled;

    internal void Begin(IEnumerable<int> humans, long now)
    {
        waiting.UnionWith(humans);
        using (var random = RandomNumberGenerator.Create())
        {
            var bytes = new byte[sizeof(ulong)];
            do { random.GetBytes(bytes); Id = BitConverter.ToUInt64(bytes, 0); } while (Id == 0);
        }
        Phase = MatchOpeningPhase.Preparing;
        Deadline = now + PreparationMilliseconds;
    }

    internal MatchOpeningState State(long now, long echo = 0) => new(Id, Phase, now, start, echo);

    internal bool Ready(int owner, ulong id, long now)
    {
        if (id != Id || Phase != MatchOpeningPhase.Preparing || now >= Deadline ||
            !waiting.Remove(owner) || waiting.Count != 0) return false;
        Phase = MatchOpeningPhase.Scheduled;
        start = now + ScheduleLeadMilliseconds;
        Deadline = start + MatchOpeningProtocol.DurationMilliseconds;
        return true;
    }

    internal bool Advance(long now)
    {
        if (!BlocksPlay || now < Deadline) return false;
        Finish(Id);
        return true;
    }

    internal void Finish(ulong id)
    {
        waiting.Clear();
        Id = id;
        Phase = MatchOpeningPhase.Finished;
        start = Deadline = 0;
    }
}
}
