using System;
using System.Collections.Generic;
using System.Numerics;
using ElementalLegion.Shared.Sim;

namespace ElementalLegion.Client.Legion
{
    /// <summary>분대 선택과 직접 이동·우클릭 목적지의 입력 상태를 관리한다. 서버 판정은 변경하지 않는다.</summary>
    public sealed class SquadControlState
    {
        public byte SelectedMask { get; private set; } = 1;
        public byte Representative => SelectedMask == 7 ? (byte)1 : SelectedMask == 8 ? (byte)4 : SelectedMask == 4 ? (byte)3 : SelectedMask == 2 ? (byte)2 : (byte)1;
        internal bool PointHeld => pointActive;
        internal bool HasPendingPoint => pendingPoints.Count > 0;
        /// <summary>경로를 교체하거나 취소할 때만 오른다. 경유점 추가·갱신은 앞선 명령을 무효로 만들지 않으므로 올리지 않는다.</summary>
        internal uint PointRevision { get; private set; }
        private byte directMask;
        private bool pointActive, pointBlocked, pointAppend;
        private Vector2 pointDestination;

        private readonly struct PendingPoint
        {
            internal readonly RouteMode Route;
            internal readonly Vector2 Destination;
            internal readonly bool Pressed;
            internal PendingPoint(RouteMode route, Vector2 destination, bool pressed) { Route = route; Destination = destination; Pressed = pressed; }
        }

        // 전송 전 지점 명령이다. 교체는 앞선 항목을 모두 지우고, 추가는 순서대로 쌓는다. 한 번의 누름에서 끄는 동안은
        // 아직 보내지 않은 마지막 항목만 최신 지점으로 고치므로 추가가 합쳐져 사라지거나 두 번 보내지지 않는다.
        private readonly List<PendingPoint> pendingPoints = new List<PendingPoint>(SquadView.MaxRoutePoints + 1);

        /// <summary>
        /// 프레임마다 최신 목적지를 보관한다. append는 누른 순간의 Shift 상태이며, 그 누름 동안 끌면 마지막 경유점만 옮긴다.
        /// 취소한 홀드는 버튼을 놓을 때까지 다시 시작하지 않는다.
        /// </summary>
        public void ObservePoint(bool held, bool pressed, bool allowed, bool direct, Vector2? destination, bool append = false)
        {
            if (!held && !pressed)
            {
                pointActive = pointBlocked = false;
                if (!allowed || direct) DiscardPendingPoint();
                return;
            }
            if (!allowed || direct) { CancelPoint(); return; }
            if (pointBlocked) return;
            if (pressed) { pointActive = true; pointAppend = append; }
            if (!pointActive) return;
            if (!destination.HasValue) { CancelPoint(); return; }
            if (pressed && pointAppend && !CanAppend(0)) { BlockPoint(); return; }
            if (pressed || pointDestination != destination.Value)
            {
                pointDestination = destination.Value;
                Queue(pressed, destination.Value);
            }
            if (!held) pointActive = false;
        }

        private void Queue(bool pressed, Vector2 destination)
        {
            int last = pendingPoints.Count - 1;
            // 누름 뒤 끌기: 이 누름의 미전송 항목이 남아 있으면 그 자리만 갱신한다.
            if (!pressed && last >= 0)
            {
                PendingPoint tail = pendingPoints[last];
                pendingPoints[last] = new PendingPoint(tail.Route, destination, tail.Pressed);
                if (tail.Route == RouteMode.Replace) PointRevision++;
                return;
            }
            RouteMode route = !pointAppend ? RouteMode.Replace : pressed ? RouteMode.Append : RouteMode.ReplaceLast;
            if (route == RouteMode.Replace) { pendingPoints.Clear(); PointRevision++; }
            pendingPoints.Add(new PendingPoint(route, destination, pressed));
        }

        /// <summary>명령 전송 틱에서 가장 오래된 지점 명령을 한 번 소비한다. 짧은 클릭도 다음 틱까지 유지한다.</summary>
        public bool TryTakePoint(out byte mask, out Vector2 destination, out bool pressed) =>
            TryTakePoint(out mask, out destination, out pressed, out _);

        public bool TryTakePoint(out byte mask, out Vector2 destination, out bool pressed, out RouteMode route)
        {
            mask = SelectedMask;
            destination = default;
            pressed = false;
            route = RouteMode.Replace;
            if (pendingPoints.Count == 0) return false;
            PendingPoint point = pendingPoints[0];
            pendingPoints.RemoveAt(0);
            destination = point.Destination;
            pressed = point.Pressed;
            route = point.Route;
            ClearDirect();
            return true;
        }

        /// <summary>
        /// 서버가 잠시 거절한 지점 명령을 맨 앞에 되돌린다. 그 뒤 경로를 교체·취소했거나 선택이 바뀌었으면 버린다.
        /// </summary>
        internal void RetryPoint(byte mask, Vector2 destination, bool pressed, uint revision, RouteMode route = RouteMode.Replace)
        {
            if (mask != SelectedMask || revision != PointRevision) return;
            pendingPoints.Insert(0, new PendingPoint(route, destination, pressed));
        }

        /// <summary>서버 경로의 지점 수(현재 목적지 포함)에 미전송 교체·추가를 반영해도 한 점을 더할 수 있으면 참이다.</summary>
        internal bool CanAppend(int serverRoutePoints)
        {
            int points = serverRoutePoints;
            foreach (PendingPoint point in pendingPoints)
                if (point.Route == RouteMode.Replace) points = 1;
                else if (point.Route == RouteMode.Append) points++;
            return points < SquadView.MaxRoutePoints;
        }

        /// <summary>이번 누름만 무시한다. 이미 쌓인 지점 명령은 유지한다.</summary>
        internal void BlockPoint()
        {
            pointActive = false;
            pointBlocked = true;
        }

        public void CancelPoint()
        {
            pointActive = false;
            DiscardPendingPoint();
            pointBlocked = true;
        }

        internal void DiscardPendingPoint()
        {
            pendingPoints.Clear();
            PointRevision++;
        }

        public byte Select(byte mask)
        {
            if (mask != 1 && mask != 2 && mask != 4 && mask != 8 && mask != 7)
                throw new ArgumentOutOfRangeException(nameof(mask));
            CancelPoint();
            if (mask == SelectedMask) return 0;
            byte stop = directMask;
            directMask = 0;
            SelectedMask = mask;
            return stop;
        }

        public bool NextDirect(bool held, out byte mask)
        {
            mask = held ? SelectedMask : directMask;
            directMask = held ? SelectedMask : (byte)0;
            return mask != 0;
        }

        public void ClearDirect() => directMask = 0;
        public static bool ShouldMoveTo(bool allowed, bool pointerOverUi, bool placementCancelled) =>
            allowed && !pointerOverUi && !placementCancelled;
    }
}
