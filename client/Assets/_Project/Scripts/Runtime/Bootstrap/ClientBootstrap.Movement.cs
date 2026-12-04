using System;
using ElementalLegion.Client.Legion;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using Vector2 = System.Numerics.Vector2;

namespace ElementalLegion.Client.Bootstrap
{
    public sealed partial class ClientBootstrap
    {
        private readonly MovementCommandPacer movementPacer = new MovementCommandPacer();
        private double movementClock;
        private byte waitingStopMask;
        private bool waitingStopCue;
        private MovementReceipt pendingMovement;

        private readonly struct MovementReceipt
        {
            internal readonly ulong Sequence;
            internal readonly byte Mask, ReplacedDirectMask;
            internal readonly Vector2 Point;
            internal readonly uint PointRevision;
            internal readonly bool IsStop, IsPoint, PlayCue;
            internal readonly RouteMode Route;

            internal MovementReceipt(ulong sequence, byte mask, bool isStop = false, bool playCue = false,
                bool isPoint = false, Vector2 point = default, uint pointRevision = 0, byte replacedDirectMask = 0,
                RouteMode route = RouteMode.Replace)
            {
                Route = route;
                Sequence = sequence;
                Mask = mask;
                IsStop = isStop;
                PlayCue = playCue;
                IsPoint = isPoint;
                Point = point;
                PointRevision = pointRevision;
                ReplacedDirectMask = replacedDirectMask;
            }
        }

        private bool TickMovement(Vector2 direction, double seconds)
        {
            movementClock += seconds;
            accumulator += seconds;
            if (accumulator < rules.DeltaTime) return true;
            if (!DispatchMovement(direction, out bool advancedDirection)) return false;
            // 대기 중에는 이미 보여 준 한 틱의 외삽을 되감지 않는다.
            accumulator = direction != Vector2.Zero && !advancedDirection
                ? rules.DeltaTime : Math.Min(accumulator - rules.DeltaTime, rules.DeltaTime);
            return true;
        }

        private bool DispatchMovement(Vector2 direction, out bool advancedDirection)
        {
            advancedDirection = false;
            bool direct = direction != Vector2.Zero;
            bool hasPoint = !direct && squadControl.HasPendingPoint;
            if (!direct && !hasPoint && squadControl.NextDirect(false, out byte releasedMask))
                QueueMovementStop(releasedMask, playCue: true);

            if (!movementPacer.CanSend(movementClock, rules.CommandRateLimit, waitingStopMask != 0)) return true;
            if (waitingStopMask != 0)
            {
                byte stopMask = waitingStopMask;
                bool playCue = waitingStopCue;
                waitingStopMask = 0;
                waitingStopCue = false;
                return SendDirection(stopMask, Vector2.Zero, playCue);
            }

            if (hasPoint)
            {
                squadControl.NextDirect(false, out byte replacedDirectMask);
                if (squadControl.TryTakePoint(out byte pointMask, out Vector2 point, out bool pressed, out RouteMode route))
                {
                    ulong next = ++sequence;
                    pendingMovement = new MovementReceipt(next, pointMask, playCue: pressed, isPoint: true, point: point,
                        pointRevision: squadControl.PointRevision, replacedDirectMask: replacedDirectMask, route: route);
                    movementPacer.Sent(next, movementClock);
                    if (pressed) pendingMoveAudio = (next, pointMask, "move_order_accepted");
                    connection.SendMoveTo(next, pointMask, point, route);
                    visuals.ShowMoveDestination(point, pressed);
                }
            }
            else if (direct && squadControl.NextDirect(true, out byte directMask))
            {
                advancedDirection = true;
                return SendDirection(directMask, direction);
            }
            return true;
        }

        private bool SendDirection(byte mask, Vector2 direction, bool playCue = false)
        {
            ulong next = ++sequence;
            bool isStop = direction == Vector2.Zero;
            if ((mask & (1 << (squadControl.Representative - 1))) != 0 && !prediction.Push(next, direction))
            {
                Disconnect();
                Show(ConnectionState.Disconnected, "서버 응답이 지연되어 연결을 종료했습니다.");
                return false;
            }

            pendingMovement = new MovementReceipt(next, mask, isStop: isStop, playCue: playCue);
            movementPacer.Sent(next, movementClock);
            if (playCue) pendingMoveAudio = (next, mask, "stop_order_accepted");
            connection.SendMove(next, mask, direction);
            return true;
        }

        private void QueueMovementStop(byte mask, bool playCue = false)
        {
            if (mask == 0) return;
            waitingStopMask |= mask;
            waitingStopCue |= playCue;
        }

        private bool HandleMovementAdmission(ulong command, CommandAdmission admission)
        {
            if (command == 0 || command != pendingMovement.Sequence) return false;
            bool retry = admission == CommandAdmission.RateLimited || admission == CommandAdmission.QueueFull;
            if (!movementPacer.Complete(command, retry, movementClock, rules.DeltaTime)) return false;
            MovementReceipt sent = pendingMovement;
            pendingMovement = default;
            if (admission == CommandAdmission.Accepted) return true;
            if (pendingMoveAudio.Sequence == command) pendingMoveAudio = default;

            if (retry)
            {
                if (sent.IsStop) QueueMovementStop(sent.Mask, sent.PlayCue);
                if (sent.IsPoint)
                {
                    // 지점 명령이 거부되면 이 명령이 대체하려던 방향 이동은 서버에 남아 있다.
                    QueueMovementStop(sent.ReplacedDirectMask);
                    squadControl.RetryPoint(sent.Mask, sent.Point, sent.PlayCue, sent.PointRevision, sent.Route);
                }
                return true;
            }

            if (sent.IsPoint) QueueMovementStop(sent.ReplacedDirectMask);
            hud.Admission(admission);
            audioPool.PlayUi("command_rejected");
            return true;
        }

        private void ResetMovementDispatch()
        {
            waitingStopMask = 0;
            waitingStopCue = false;
            squadControl.ClearDirect();
            pendingMovement = default;
            movementClock = 0;
            movementPacer.Reset();
        }

        private void QueueRestoredDirectStops()
        {
            // 승계한 상태에 남은 이전 키 입력만 정지한다. 지점 이동은 서버에서 이어 간다.
            foreach (SquadView squad in connection.Gameplay.State.Squads)
                if (squad.Order == SquadOrderKind.MoveDir && squad.Id >= 1 && squad.Id <= 4)
                    QueueMovementStop((byte)(1 << (squad.Id - 1)));
        }
    }
}
