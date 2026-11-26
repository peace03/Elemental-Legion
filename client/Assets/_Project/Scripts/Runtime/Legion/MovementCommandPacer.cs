using System;
using System.Collections.Generic;

namespace ElementalLegion.Client.Legion
{
    /// <summary>이동 명령은 한 번에 하나의 접수 응답을 기다리며 최근 1초 송신량을 제한한다.</summary>
    internal sealed class MovementCommandPacer
    {
        private const double WindowSeconds = 1;
        private readonly Queue<double> sentTimes = new Queue<double>();
        private ulong outstandingSequence;
        private double retryAt;

        /// <summary>now는 단조 증가하는 초 단위 시간이며 정지 명령에는 전송 여유를 한 건 더 둔다.</summary>
        internal bool CanSend(double now, int serverLimit, bool priority)
        {
            if (outstandingSequence != 0 || now < retryAt) return false;
            while (sentTimes.Count > 0 && now - sentTimes.Peek() >= WindowSeconds) sentTimes.Dequeue();
            return sentTimes.Count < Math.Max(1, serverLimit - (priority ? 1 : 2));
        }

        internal void Sent(ulong sequence, double now)
        {
            outstandingSequence = sequence;
            sentTimes.Enqueue(now);
        }

        /// <summary>기다리던 응답만 처리하며 일시 거절이면 다음 송신의 최소 대기 시간을 갱신한다.</summary>
        internal bool Complete(ulong sequence, bool retry, double now, double retryDelay)
        {
            if (outstandingSequence == 0 || outstandingSequence != sequence) return false;
            outstandingSequence = 0;
            if (retry) retryAt = Math.Max(retryAt, now + retryDelay);
            return true;
        }

        internal void Reset()
        {
            sentTimes.Clear();
            outstandingSequence = 0;
            retryAt = 0;
        }
    }
}
