using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Security.Cryptography;
using ElementalLegion.Server;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using LiteNetLib;
using LiteNetLib.Utils;
using Xunit;
using Xunit.Abstractions;
using ConnectionState = ElementalLegion.Shared.Net.ConnectionState;

namespace ElementalLegion.Tests;

public sealed class M5LanTests(ITestOutputHelper output)
{
    [Fact]
    public void LanRoomRejectsOpeningChangesFromGuestAndMalformedValues()
    {
        var rules = GameRulesTests.Rules();
        var data = GameRulesTests.Data();
        using (var socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            data.Root["server"]!["discoveryPort"] = ((IPEndPoint)socket.Client.LocalEndPoint!).Port;
        var settings = new NetworkSettings(data);
        byte[] proof = RandomNumberGenerator.GetBytes(Protocol.AccountKeyBytes);
        using var server = new UdpGameServer(rules, settings, room: new LanRoomOptions("설정 검사", 2, 2, rules.MaxPlayers, proof));
        using var host = new ClientConnection(rules, settings);
        var listener = new EventBasedNetListener();
        var guest = new NetManager(listener) { AutoRecycle = true, ChannelsCount = 4 };
        LobbyError? error = null;
        bool? enabled = null;
        listener.NetworkReceiveEvent += (_, reader, _, _) =>
        {
            if (reader.PeekByte() == (byte)PacketKind.LobbyState && M5Protocol.TryReadLobbyState(reader, rules, out var lobby))
                enabled = lobby.OpeningEnabled;
            else if (M5Protocol.TryReadLobbyError(reader, out var refusal)) error = refusal;
        };
        int element = rules.StartingElements[0];
        server.Start(0);
        Assert.True(guest.Start());
        try
        {
            host.Connect("127.0.0.1", server.Port, element, "방장", hostProof: proof, requestAccount: true);
            Pump(() => host.Lobby.HasValue);
            var writer = new NetDataWriter();
            Protocol.WriteHello(writer, rules.DataHash, element, "참가자", requestAccount: true);
            var peer = guest.Connect("127.0.0.1", server.Port, writer);
            Pump(() => enabled == true);
            M5Protocol.WriteLobbyOpening(writer, false);
            peer.Send(writer, DeliveryMethod.ReliableOrdered);
            Pump(() => error == LobbyError.NotHost);
            Assert.True(host.Lobby!.Value.OpeningEnabled);
            Thread.Sleep(60);
            peer.Send(new byte[] { (byte)PacketKind.LobbyOpening, 2 }, DeliveryMethod.ReliableOrdered);
            Pump(() => error == LobbyError.InvalidPacket);
            host.SetLobbyOpening(false);
            Pump(() => enabled == false && host.Lobby?.OpeningEnabled == false);
        }
        finally { guest.Stop(); }

        void Pump(Func<bool> done)
        {
            var timer = Stopwatch.StartNew();
            while (!done() && timer.ElapsedMilliseconds < 5_000)
            { server.Poll(); host.Poll(); guest.PollEvents(); Thread.Sleep(1); }
            Assert.True(done(), "LAN 대기실 설정 응답을 받지 못했습니다.");
        }
    }

    [Fact]
    public void FifteenLanAccountsStartTogetherMoveAndRejoinAtTheirAssignedBase()
    {
        var rules = GameRulesTests.Rules();
        var data = GameRulesTests.Data();
        using (var socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            data.Root["server"]!["discoveryPort"] = ((IPEndPoint)socket.Client.LocalEndPoint!).Port;
        var settings = new NetworkSettings(data);
        byte[] proof = RandomNumberGenerator.GetBytes(Protocol.AccountKeyBytes);
        int seats = rules.MaxPlayers;
        Assert.Equal(15, seats);
        var room = new LanRoomOptions("최대 인원 검증", seats, seats, seats, proof);
        using var server = new UdpGameServer(rules, settings, room: room, mainMap: true);
        server.Start(0);
        var clients = Enumerable.Range(0, seats + 1).Select(_ => new ClientConnection(rules, settings)).ToArray();
        var members = clients.Take(seats).ToArray();
        var latency = new double[seats];
        var sampleTicks = new List<(double milliseconds, long bytes)>();
        var timer = Stopwatch.StartNew();
        double nextTick = rules.DeltaTime;
        long admissionTick = -1;
        long commandAt = 0;
        bool sample = false;
        int element = rules.StartingElements[0];
        try
        {
            members[0].Connect("127.0.0.1", server.Port, element, "방장", hostProof: proof, requestAccount: true);
            Pump(() => members[0].Lobby?.SelfIndex == 0);
            for (int index = 1; index < seats; index++)
                members[index].Connect("127.0.0.1", server.Port, element, $"참가자 {index}", requestAccount: true);
            Pump(() => members.All(client => client.Lobby?.Members.Length == seats));
            members[0].SetLobbyOpening(false);
            Pump(() => members.All(client => client.Lobby?.OpeningEnabled == false));
            double optionAt = timer.Elapsed.TotalSeconds;
            Pump(() => timer.Elapsed.TotalSeconds >= optionAt + 2.0 / rules.CommandRateLimit);
            foreach (ClientConnection client in members) client.SetLobbyReady(element, true);
            Pump(() => members[0].Lobby!.Value.Members.All(member => member.Ready));
            double readyAt = timer.Elapsed.TotalSeconds;
            Pump(() => timer.Elapsed.TotalSeconds >= readyAt + 2.0 / rules.CommandRateLimit);
            members[0].StartRoom();
            Pump(() => members.All(client => client.State == ConnectionState.Connected && client.Fog.Ready && client.Gameplay.State.SpatialReady));
            Assert.Equal(0, admissionTick);
            Assert.Equal(seats, server.Simulation.ConnectedCount);
            Assert.Equal(seats, server.CaptureAccounts().Count);
            Vector2[] bases = members.Select(client => server.Simulation.World.GetView(client.PlayerId).BasePosition).ToArray();
            for (int first = 0; first < bases.Length; first++)
                for (int second = first + 1; second < bases.Length; second++)
                    Assert.True(Vector2.Distance(bases[first], bases[second]) >= rules.RoomMinBaseDistance);
            for (int index = 0; index < seats; index++)
            {
                ClientConnection client = members[index];
                Assert.Equal(WorldMapLayout.CurrentVersion, client.MapLayoutVersion);
                int slot = index;
                client.PoseReceived += pose =>
                {
                    if (pose.SquadId == 1 && pose.AppliedSequence == 1 && latency[slot] == 0)
                        latency[slot] = Stopwatch.GetElapsedTime(commandAt).TotalMilliseconds;
                };
            }

            commandAt = Stopwatch.GetTimestamp();
            foreach (ClientConnection client in members) client.SendMove(1, Vector2.UnitY);
            double sampleStart = timer.Elapsed.TotalSeconds;
            sample = true;
            Pump(() => sampleTicks.Count == rules.TickRate * 5);
            sample = false;
            double sampleSeconds = timer.Elapsed.TotalSeconds - sampleStart;
            Assert.All(latency, milliseconds => Assert.True(milliseconds > 0, "해당 군단의 이동 적용을 받지 못했습니다."));
            Assert.All(members, client => Assert.Equal(ConnectionState.Connected, client.State));
            Assert.True(string.IsNullOrEmpty(server.LastSocketError), server.LastSocketError);

            ClientConnection extra = clients[^1];
            extra.Connect("127.0.0.1", server.Port, element, "열여섯번째", requestAccount: true);
            Pump(() => extra.State == ConnectionState.Disconnected);
            Assert.Equal(JoinFailure.RoomStarted, extra.JoinFailure);
            ClientConnection returning = members[^1];
            int owner = returning.PlayerId;
            byte[] reentry = Assert.IsType<byte[]>(returning.IssuedAccountKey).ToArray();
            try
            {
                returning.Disconnect();
                Pump(() => server.Simulation.ConnectedCount == seats - 1);
                returning.Connect("127.0.0.1", server.Port, element, resumeKey: reentry);
                Pump(() => returning.State == ConnectionState.Connected && returning.Fog.Ready);
                Assert.True(returning.Resumed);
                Assert.Equal(owner, returning.PlayerId);
                Assert.Equal(bases[^1], server.Simulation.World.GetView(owner).BasePosition);
                Assert.Equal(seats, server.Simulation.ConnectedCount);
                Assert.Equal(seats, server.Simulation.World.PlayerCount);
                Assert.Equal(seats, server.CaptureAccounts().Count);
            }
            finally { CryptographicOperations.ZeroMemory(reentry); }

            var step = sampleTicks.Select(item => item.milliseconds).Order().ToArray();
            double stepP99 = step[(int)Math.Ceiling(step.Length * .99) - 1];
            output.WriteLine(FormattableString.Invariant($"15인 LAN, 맵 {server.Simulation.Rules.MapSize}m, 틱 {rules.TickRate} Hz, n={step.Length}, 관측 {sampleSeconds:F2}초: Step p99 {stepP99:F3} ms, 최대 {step[^1]:F3} ms, 스레드 할당 평균 {sampleTicks.Average(item => (double)item.bytes):F0} B/tick, 이동 적용 왕복 최대 {latency.Max():F2} ms."));
        }
        finally { foreach (ClientConnection client in clients) client.Dispose(); }

        void Pump(Func<bool> complete)
        {
            double deadline = timer.Elapsed.TotalSeconds + 10;
            while (!complete() && timer.Elapsed.TotalSeconds < deadline)
            {
                server.Poll();
                if (server.RoomStarted && admissionTick == -1)
                {
                    admissionTick = server.Simulation.World.Metrics.Tick;
                    Assert.Equal(seats, server.Simulation.World.PlayerCount);
                }
                if (timer.Elapsed.TotalSeconds >= nextTick)
                {
                    long started = Stopwatch.GetTimestamp();
                    long allocated = GC.GetAllocatedBytesForCurrentThread();
                    server.Step();
                    if (sample) sampleTicks.Add((Stopwatch.GetElapsedTime(started).TotalMilliseconds, GC.GetAllocatedBytesForCurrentThread() - allocated));
                    nextTick += rules.DeltaTime;
                }
                foreach (ClientConnection client in clients) client.Poll();
                Thread.Sleep(1);
            }
            Assert.True(complete(), "15인 LAN 서버가 제한 시간 안에 기대 상태에 도달하지 못했습니다.");
        }
    }

    [Fact]
    public void DiscoverStartWithNewHostAndRejoinOriginalBase()
    {
        var rules = GameRulesTests.Rules();
        var data = GameRulesTests.Data();
        using (var socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            data.Root["server"]!["discoveryPort"] = ((IPEndPoint)socket.Client.LocalEndPoint!).Port;
        var settings = new NetworkSettings(data);
        byte[] proof = RandomNumberGenerator.GetBytes(Protocol.AccountKeyBytes);
        string directory = Directory.CreateTempSubdirectory("elemental-lan-").FullName;
        var store = new FileWorldStore(Path.Combine(directory, "worlds"), rules);
        string accountsPath = Path.Combine(directory, "accounts");
        var roomOptions = new LanRoomOptions("LAN 검증", 2, 3, rules.MaxPlayers, proof);
        var accounts = new FileAccountStore(accountsPath);
        long openingTime = MatchOpeningProtocol.NowMilliseconds;
        using var server = new UdpGameServer(rules, settings, accounts: accounts, room: roomOptions, mainMap: true)
        { OpeningClock = () => openingTime };
        UdpGameServer pollingServer = server;
        server.Start(0);
        using var host = new ClientConnection(rules, settings);
        using var guest = new ClientConnection(rules, settings);
        using var third = new ClientConnection(rules, settings);
        NetworkUnit[]? guestDeployment = null;
        bool thirdHasPose = false;
        guest.UnitsReceived += snapshot =>
        {
            if (snapshot.Tick == 0) guestDeployment = snapshot.Units.Take(snapshot.Count).Where(unit => unit.OwnerId == guest.PlayerId).ToArray();
        };
        third.PoseReceived += pose => thirdHasPose |= pose.Tick == 0 && pose.PlayerId == third.PlayerId;
        int element = rules.StartingElements[0];
        var clients = new[] { host, guest, third };
        var discovery = new EventBasedNetListener();
        var finder = new NetManager(discovery) { AutoRecycle = true, UnconnectedMessagesEnabled = true };
        LanRoomListing? found = null;
        discovery.NetworkReceiveUnconnectedEvent += (_, reader, _) =>
        {
            if (M5Protocol.TryReadRoomListing(reader, out uint nonce, out var listing) && nonce == 42) found = listing;
        };
        Assert.True(finder.Start());
        try
        {
            guest.Connect("127.0.0.1", server.Port, element, "먼저온손님", requestAccount: true);
            Pump(() => guest.State == ConnectionState.Disconnected);
            Assert.Equal(JoinFailure.Malformed, guest.JoinFailure);
            host.Connect("127.0.0.1", server.Port, element, "처음방장", hostProof: proof, requestAccount: true);
            Pump(() => host.Lobby?.SelfIndex == 0);
            var query = new NetDataWriter();
            M5Protocol.WriteDiscovery(query, 42);
            Assert.True(finder.SendUnconnectedMessage(query, new IPEndPoint(IPAddress.Loopback, settings.DiscoveryPort)));
            Pump(() => found.HasValue);
            Assert.Equal("LAN 검증", found!.Value.Title);
            Assert.Equal(server.Port, found.Value.Port);
            Assert.False(found.Value.Running);

            guest.Connect("127.0.0.1", server.Port, element, "새방장", requestAccount: true);
            Pump(() => guest.Lobby?.SelfIndex == 1);
            guest.StartRoom();
            Pump(() => guest.LastLobbyError == LobbyError.NotHost);
            third.Connect("127.0.0.1", server.Port, element, "참가자", requestAccount: true);
            Pump(() => third.Lobby?.SelfIndex == 2);
            host.Disconnect();
            Pump(() => guest.Lobby?.SelfIndex == 0 && third.Lobby?.SelfIndex == 1);
            Assert.True(guest.Lobby!.Value.OpeningEnabled);
            PumpFor(60);
            guest.SetLobbyColor(12);
            Pump(() => guest.Lobby?.Members[0].ColorId == 12);
            third.SetLobbyColor(12);
            Pump(() => third.LastLobbyError == LobbyError.ColorTaken);
            Assert.NotEqual(12, third.Lobby!.Value.Members[1].ColorId);
            Assert.Equal(0, server.Simulation.ConnectedCount);
            Assert.Equal(0, server.Simulation.World.Metrics.NeutralUnits);
            PumpFor(60);
            guest.StartRoom();
            Pump(() => guest.LastLobbyError == LobbyError.NotReady);
            PumpFor(60);
            int fire = rules.ElementIndex("fire");
            guest.SetLobbyReady(fire, true);
            third.SetLobbyReady(element, true);
            Pump(() => guest.Lobby is { } lobby && lobby.Members.All(member => member.Ready));
            PumpFor(60);
            guest.StartRoom();
            Pump(() => guest.Fog.Ready && third.Fog.Ready && guest.State == ConnectionState.Connected &&
                third.State == ConnectionState.Connected && guest.Gameplay.State.Tick >= 0);
            Assert.Equal(WorldMapLayout.CurrentVersion, guest.MapLayoutVersion);
            var guestBase = server.Simulation.World.GetView(guest.PlayerId).BasePosition;
            var thirdBase = server.Simulation.World.GetView(third.PlayerId).BasePosition;
            Assert.True(Vector2.Distance(guestBase, thirdBase) >= rules.RoomMinBaseDistance);
            Assert.Equal(fire, guest.Gameplay.State.MainElement);
            Assert.Equal(12, guest.Gameplay.State.Standings.Single(item => item.PlayerId == guest.PlayerId).ColorId);
            Assert.Equal(600, server.Simulation.Rules.MapSize);
            Assert.Equal(server.Simulation.Rules.MapSize, guest.WorldRules.MapSize);
            Assert.Equal((int)Math.Ceiling(server.Simulation.Rules.MapSize / rules.CellSize), third.Fog.Width);
            Pump(() => guestDeployment != null && thirdHasPose);
            var deployed = Assert.IsType<NetworkUnit[]>(guestDeployment);
            Assert.Equal(rules.StartGarrisonUnitCount, deployed.Count(unit => unit.Garrison));
            Assert.Equal(rules.StartFieldUnitCount, deployed.Count(unit => !unit.Garrison));
            Assert.All(deployed, unit => Assert.Equal(fire, unit.Element));
            Assert.Equal(0, server.Simulation.World.Metrics.Tick);
            Assert.Equal(MatchOpeningPhase.Preparing, guest.Opening.Phase);
            Assert.Equal(guest.Opening.Id, third.Opening.Id);
            guest.ConfirmOpeningReady();
            PumpFor(100);
            Assert.Equal(MatchOpeningPhase.Preparing, guest.Opening.Phase);
            third.ConfirmOpeningReady();
            Pump(() => guest.Opening.Phase == MatchOpeningPhase.Scheduled && third.Opening.Phase == MatchOpeningPhase.Scheduled);
            Assert.Equal(guest.Opening.StartMilliseconds, third.Opening.StartMilliseconds);
            openingTime = guest.Opening.StartMilliseconds + MatchOpeningProtocol.DurationMilliseconds - 1;
            Poll();
            Assert.Equal(0, server.Simulation.World.Metrics.Tick);
            openingTime++;
            Pump(() => guest.Opening.Phase == MatchOpeningPhase.Finished && third.Opening.Phase == MatchOpeningPhase.Finished);
            Assert.True(server.Simulation.World.Metrics.Tick > 0);
            int owner = guest.PlayerId;
            byte[] key = Assert.IsType<byte[]>(guest.IssuedAccountKey).ToArray();
            var originalBase = server.Simulation.World.GetView(owner).BasePosition;
            ChatMessage? chat = null;
            third.ChatReceived += message => chat = message;
            guest.SendChat(true, "같은 방 채팅");
            Pump(() => chat.HasValue);
            Assert.Equal("새방장", chat!.Value.Nickname);
            Assert.Equal(0, chat.Value.AnchorId);
            guest.Disconnect();
            Pump(() => server.Simulation.ConnectedCount == 1);
            guest.Connect("127.0.0.1", server.Port, element, "다른표시이름", resumeKey: key);
            Pump(() => guest.Fog.Ready && guest.State == ConnectionState.Connected);
            Assert.True(guest.Resumed);
            Assert.Equal(owner, guest.PlayerId);
            Assert.Equal(WorldMapLayout.CurrentVersion, guest.MapLayoutVersion);
            Assert.Equal(originalBase, server.Simulation.World.GetView(owner).BasePosition);

            string id = Guid.NewGuid().ToString("N");
            var players = new Dictionary<string, int>
            {
                [Assert.IsType<AccountIdentity>(accounts.Authenticate(key)).Id] = owner,
                [Assert.IsType<AccountIdentity>(accounts.Authenticate(third.IssuedAccountKey)).Id] = third.PlayerId
            };
            store.Save(new WorldSave(id, server.Simulation.World.CaptureCheckpoint(), players,
                server.Simulation.NextPlayerId, roomOptions.Title, roomOptions.Minimum, roomOptions.Capacity, server.Port));
            WorldSave saved = Assert.IsType<WorldSave>(store.Load(id));
            Assert.Equal(2, saved.World.RoomPlayers);
            Assert.Equal(server.Port, saved.LanPort);
            guest.Disconnect();
            third.Disconnect();
            server.Dispose();
            using var restarted = new UdpGameServer(rules, settings, restored: new NetworkWorld(rules, settings, saved.World, saved.NextPlayerId),
                accounts: new FileAccountStore(accountsPath), owners: saved.Players, room: roomOptions);
            restarted.Start(saved.LanPort);
            pollingServer = restarted;
            guest.Connect("127.0.0.1", restarted.Port, element, resumeKey: key);
            Pump(() => guest.Fog.Ready && guest.State == ConnectionState.Connected);
            Assert.True(guest.Resumed);
            Assert.Equal(owner, guest.PlayerId);
            Assert.Equal(600, guest.WorldRules.MapSize);
            Assert.Equal(originalBase, restarted.Simulation.World.GetView(owner).BasePosition);
            Assert.Equal(12, restarted.Simulation.World.GetView(owner).Standings.Single(item => item.PlayerId == owner).ColorId);
        }
        finally { finder.Stop(); Directory.Delete(directory, true); }

        void Poll()
        {
            pollingServer.Poll();
            pollingServer.Step();
            finder.PollEvents();
            foreach (var client in clients) client.Poll();
            Thread.Sleep(1);
        }

        void Pump(Func<bool> complete)
        {
            var timer = Stopwatch.StartNew();
            while (!complete() && timer.ElapsedMilliseconds < 5_000) Poll();
            Assert.True(complete(), "LAN 서버가 제한 시간 안에 기대 상태에 도달하지 못했습니다.");
        }

        void PumpFor(int milliseconds)
        {
            var timer = Stopwatch.StartNew();
            while (timer.ElapsedMilliseconds < milliseconds) Poll();
        }
    }
}
