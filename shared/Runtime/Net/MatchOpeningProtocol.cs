using System;
using System.Diagnostics;
using LiteNetLib.Utils;

namespace ElementalLegion.Shared.Net
{
    public enum MatchOpeningPhase : byte { None, Preparing, Scheduled, Finished }

    public readonly struct MatchOpeningState
    {
        public ulong Id { get; }
        public MatchOpeningPhase Phase { get; }
        public long ServerMilliseconds { get; }
        public long StartMilliseconds { get; }
        public long EchoMilliseconds { get; }
        public bool IsHolding => Phase == MatchOpeningPhase.Preparing || Phase == MatchOpeningPhase.Scheduled;

        public MatchOpeningState(ulong id, MatchOpeningPhase phase, long serverMilliseconds, long startMilliseconds, long echoMilliseconds = 0)
        {
            Id = id;
            Phase = phase;
            ServerMilliseconds = serverMilliseconds;
            StartMilliseconds = startMilliseconds;
            EchoMilliseconds = echoMilliseconds;
        }
    }

    public static class MatchOpeningProtocol
    {
        public const int DurationMilliseconds = 10_000;
        public static long NowMilliseconds => (long)(Stopwatch.GetTimestamp() * (1000d / Stopwatch.Frequency));

        public static void WriteReady(NetDataWriter writer, ulong id, long clientMilliseconds)
        {
            if (id == 0 || clientMilliseconds <= 0) throw new ArgumentException("연출 준비 정보가 잘못됐습니다.");
            writer.Reset();
            writer.Put((byte)PacketKind.OpeningReady);
            writer.Put(id);
            writer.Put(clientMilliseconds);
        }

        public static bool TryReadReady(NetDataReader reader, out ulong id, out long clientMilliseconds)
        {
            id = 0;
            clientMilliseconds = 0;
            if (reader.AvailableBytes != 17 || reader.GetByte() != (byte)PacketKind.OpeningReady) return false;
            id = reader.GetULong();
            clientMilliseconds = reader.GetLong();
            return id != 0 && clientMilliseconds > 0;
        }

        public static void WriteState(NetDataWriter writer, MatchOpeningState state)
        {
            if (!ValidState(state)) throw new ArgumentException("연출 상태가 잘못됐습니다.", nameof(state));
            writer.Reset();
            writer.Put((byte)PacketKind.OpeningState);
            writer.Put(state.Id);
            writer.Put((byte)state.Phase);
            writer.Put(state.ServerMilliseconds);
            writer.Put(state.StartMilliseconds);
            writer.Put(state.EchoMilliseconds);
        }

        public static bool TryReadState(NetDataReader reader, out MatchOpeningState state)
        {
            state = default;
            if (reader.AvailableBytes != 34 || reader.GetByte() != (byte)PacketKind.OpeningState) return false;
            var value = new MatchOpeningState(reader.GetULong(), (MatchOpeningPhase)reader.GetByte(), reader.GetLong(),
                reader.GetLong(), reader.GetLong());
            if (!ValidState(value)) return false;
            state = value;
            return true;
        }

        private static bool ValidState(MatchOpeningState state)
            => state.Id != 0 && state.ServerMilliseconds > 0 && state.EchoMilliseconds >= 0 &&
                (state.Phase == MatchOpeningPhase.Scheduled
                    ? state.StartMilliseconds > 0
                    : (state.Phase == MatchOpeningPhase.Preparing || state.Phase == MatchOpeningPhase.Finished) && state.StartMilliseconds == 0);
    }
}
