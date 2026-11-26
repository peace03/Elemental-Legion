using System.Numerics;
using ElementalLegion.Client.Legion;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Sim;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>클라이언트의 이동 입력과 서버의 초당 명령 접수 한도를 함께 검사한다.</summary>
public sealed class ClientMovementCommandTests
{
    [Fact]
    public void PreviousTickCadenceCanRejectTheSelectionStopWithinTheSameServerWindow()
    {
        var rules = GameRulesTests.Rules();
        var world = CreateWorld(rules);
        var controls = new SquadControlState();
        Assert.Equal(20, rules.TickRate);
        Assert.Equal(20, rules.CommandRateLimit);

        for (int tick = 0; tick < rules.TickRate; tick++)
        {
            Assert.True(controls.NextDirect(true, out byte mask));
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Move((ulong)tick + 1, mask, Vector2.UnitX)));
            if (tick + 1 < rules.TickRate) world.Step();
        }

        byte stop = controls.Select(2);
        Assert.Equal(1, stop);
        Assert.Equal(CommandAdmission.RateLimited, world.TryEnqueue(1, SimCommand.Move(21, stop, Vector2.Zero)));
    }

    [Fact]
    public void StationaryPointHoldSendsOnlyTheInitialOrder()
    {
        var rules = GameRulesTests.Rules();
        var world = CreateWorld(rules);
        var controls = new SquadControlState();
        var target = new Vector2(100, 80);
        ulong sent = 0;

        for (int tick = 0; tick < rules.TickRate; tick++)
        {
            controls.ObservePoint(true, tick == 0, true, false, target);
            if (controls.TryTakePoint(out byte mask, out Vector2 destination, out _))
                Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.MoveTo(++sent, mask, destination)));
            world.Step();
        }

        Assert.Equal(1UL, sent);
    }

    [Fact]
    public void PointDragRetainsOnlyTheLatestDestinationAndAnIdenticalNewClickStillSends()
    {
        var controls = new SquadControlState();
        var target = new Vector2(100, 80);
        controls.ObservePoint(true, true, true, false, new Vector2(80));
        controls.ObservePoint(true, false, true, false, new Vector2(90));
        controls.ObservePoint(true, false, true, false, target);

        Assert.True(controls.HasPendingPoint);
        Assert.True(controls.TryTakePoint(out _, out Vector2 latest, out bool pressed));
        Assert.Equal(target, latest);
        Assert.True(pressed);
        controls.ObservePoint(false, false, true, false, null);

        controls.ObservePoint(false, true, true, false, target);
        Assert.True(controls.TryTakePoint(out _, out latest, out pressed));
        Assert.Equal(target, latest);
        Assert.True(pressed);
    }

    [Fact]
    public void RejectedShortClickCanRetryAfterTheButtonWasReleased()
    {
        var controls = new SquadControlState();
        var target = new Vector2(100, 80);
        controls.ObservePoint(true, true, true, false, target);
        Assert.True(controls.TryTakePoint(out byte mask, out Vector2 destination, out bool pressed));
        uint revision = controls.PointRevision;
        controls.ObservePoint(false, false, true, false, null);

        controls.RetryPoint(mask, destination, pressed, revision);

        Assert.True(controls.TryTakePoint(out byte retryMask, out Vector2 retryTarget, out bool retryPressed));
        Assert.Equal(mask, retryMask);
        Assert.Equal(target, retryTarget);
        Assert.True(retryPressed);
    }

    [Fact]
    public void RejectedEarlierPointCannotReplaceAChangedPointOrRestoreACancelledPoint()
    {
        var controls = new SquadControlState();
        controls.ObservePoint(true, true, true, false, new Vector2(80));
        Assert.True(controls.TryTakePoint(out byte mask, out Vector2 earlier, out bool pressed));
        uint earlierRevision = controls.PointRevision;
        var latest = new Vector2(100, 80);
        controls.ObservePoint(true, false, true, false, latest);

        controls.RetryPoint(mask, earlier, pressed, earlierRevision);
        Assert.True(controls.TryTakePoint(out _, out Vector2 destination, out _));
        Assert.Equal(latest, destination);
        uint latestRevision = controls.PointRevision;
        controls.RetryPoint(mask, earlier, pressed, earlierRevision);
        Assert.False(controls.HasPendingPoint);

        controls.CancelPoint();
        controls.RetryPoint(mask, latest, false, latestRevision);
        Assert.False(controls.HasPendingPoint);
    }

    [Fact]
    public void PacedDirectionalInputLeavesRoomForTheSelectionStopInTheSameServerWindow()
    {
        var rules = GameRulesTests.Rules();
        var world = CreateWorld(rules);
        var controls = new SquadControlState();
        var pacer = new MovementCommandPacer();
        ulong sequence = 0;

        for (int tick = 0; tick < rules.TickRate; tick++)
        {
            double now = (double)tick / rules.TickRate;
            if (pacer.CanSend(now, rules.CommandRateLimit, priority: false))
            {
                Assert.True(controls.NextDirect(true, out byte mask));
                Send(now, mask, Vector2.UnitX);
            }
            if (tick + 1 < rules.TickRate) world.Step();
        }

        Assert.Equal(18UL, sequence);
        double stopAt = (double)(rules.TickRate - 1) / rules.TickRate;
        byte stop = controls.Select(2);
        Assert.Equal(1, stop);
        Assert.False(pacer.CanSend(stopAt, rules.CommandRateLimit, priority: false));
        Assert.True(pacer.CanSend(stopAt, rules.CommandRateLimit, priority: true));
        Send(stopAt, stop, Vector2.Zero);
        Assert.False(pacer.CanSend(stopAt, rules.CommandRateLimit, priority: true));
        world.Step();
        Assert.Equal(SquadOrderKind.Hold, world.GetView(1).Squads[0].Order);
        Assert.True(pacer.CanSend(1.05, rules.CommandRateLimit, priority: false));

        void Send(double now, byte mask, Vector2 direction)
        {
            pacer.Sent(++sequence, now);
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Move(sequence, mask, direction)));
            Assert.True(pacer.Complete(sequence, retry: false, now, retryDelay: 1));
        }
    }

    [Fact]
    public void ARejectedStopWaitsForItsReceiptAndRetryDeadline()
    {
        var pacer = new MovementCommandPacer();
        Assert.True(pacer.CanSend(0, 20, priority: false));
        pacer.Sent(1, 0);
        Assert.False(pacer.Complete(2, retry: false, 0.05, retryDelay: 1));
        Assert.False(pacer.CanSend(0.1, 20, priority: true));
        Assert.True(pacer.Complete(1, retry: false, 0.15, retryDelay: 1));
        Assert.True(pacer.CanSend(0.15, 20, priority: true));
        pacer.Sent(3, 0.15);

        Assert.True(pacer.Complete(3, retry: true, 0.25, retryDelay: 1));
        Assert.False(pacer.Complete(3, retry: false, 0.5, retryDelay: 1));
        Assert.False(pacer.CanSend(1.24, 20, priority: true));
        Assert.True(pacer.CanSend(1.25, 20, priority: true));
        pacer.Sent(4, 1.25);

        pacer.Reset();
        Assert.True(pacer.CanSend(1.25, 1, priority: false));
        Assert.False(pacer.Complete(4, retry: true, 1.25, retryDelay: 1));
    }

    private static SimulationWorld CreateWorld(GameRules rules)
    {
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(50), new Vector2(60)));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(60)));
        return new SimulationWorld(rules, setup, 1);
    }
}
