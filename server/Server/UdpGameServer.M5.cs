using System.Net;
using System.Security.Cryptography;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using LiteNetLib;
using LiteNetLib.Utils;

namespace ElementalLegion.Server;

public sealed partial class UdpGameServer
{
    private readonly IAccountStore? accountStore;
    private readonly Dictionary<string, int> accountOwners;
    private readonly ChatRouter chat;
    private readonly Dictionary<int, Admission> pending = new();
    private readonly List<int> admissionsDone = new();
    private long accountWindowEnd;
    private int accountsInWindow;
    private sealed record Admission(NetPeer Peer, int Element, Task<IssuedAccount?> Account, int Bytes, long At);
    internal Dictionary<string, int> CaptureAccounts()
    {
        foreach (string id in accountOwners.Where(binding => !Simulation.World.TryGetView(binding.Value, out _)).Select(binding => binding.Key).ToArray())
            accountOwners.Remove(id);
        return new Dictionary<string, int>(accountOwners);
    }

    private void QueueAdmission(ConnectionRequest request, int element, string nickname, byte[]? key, byte[]? proof, int bytes)
    {
        IPAddress address = request.RemoteEndPoint.Address;
        JoinFailure failure = JoinFailure.None;
        if (pending.Count >= rules.MaxPlayers) failure = JoinFailure.WorldFull;
        else if (!IsLocal(address) || proof != null) failure = JoinFailure.Malformed;
        long now = Environment.TickCount64;
        if (now >= accountWindowEnd)
        {
            accountWindowEnd = now + 1000;
            accountsInWindow = 0;
        }
        if (failure == JoinFailure.None && key == null && accountsInWindow >= rules.MaxPlayers) failure = JoinFailure.StorageUnavailable;
        if (failure != JoinFailure.None)
        {
            if (key != null) CryptographicOperations.ZeroMemory(key);
            writer.Reset(); writer.Put((byte)failure); request.Reject(writer);
            return;
        }
        if (key == null) accountsInWindow++;
        NetPeer peer = request.Accept();
        Task<IssuedAccount?> authenticate = Task.Run<IssuedAccount?>(() =>
        {
            if (key == null) return accountStore!.Create(nickname);
            try
            {
                var existing = accountStore!.Authenticate(key);
                return existing == null ? null : new IssuedAccount(existing, Array.Empty<byte>());
            }
            finally { CryptographicOperations.ZeroMemory(key); }
        });
        pending.Add(peer.Id, new Admission(peer, element, authenticate, bytes, now));
    }

    private void ProcessAdmissions()
    {
        admissionsDone.Clear();
        foreach (var item in pending)
        {
            Admission entry = item.Value;
            bool timedOut = Environment.TickCount64 - entry.At > 8_000;
            if (!timedOut && (!entry.Account.IsCompleted || entry.Peer.ConnectionState != LiteNetLib.ConnectionState.Connected)) continue;
            admissionsDone.Add(item.Key);
            JoinFailure failure = JoinFailure.StorageUnavailable;
            if (!timedOut && entry.Account.IsCompletedSuccessfully)
            {
                IssuedAccount? account = entry.Account.Result;
                failure = account == null ? JoinFailure.InvalidResumeKey : Admit(entry, account);
            }
            if (failure != JoinFailure.None)
            {
                DiscardAdmission(entry);
                manager.DisconnectPeer(entry.Peer, [(byte)PacketKind.JoinError, (byte)failure]);
            }
        }
        foreach (int id in admissionsDone) pending.Remove(id);
    }

    private static void DiscardAdmission(Admission entry)
    {
        _ = entry.Account.ContinueWith(task =>
        {
            if (task.IsCompletedSuccessfully && task.Result != null) CryptographicOperations.ZeroMemory(task.Result.Token);
            else if (task.IsFaulted) _ = task.Exception;
        }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    private JoinFailure Admit(Admission entry, IssuedAccount account)
    {
        string id = account.Account.Id;
        int owner;
        bool resumed = false;
        if (accountOwners.TryGetValue(id, out owner) && Simulation.World.TryGetView(owner, out _))
        {
            if (Simulation.ConnectedOwners.Contains(owner)) return JoinFailure.AlreadyConnected;
            if (!Simulation.TryResume(owner)) return JoinFailure.InvalidResumeKey;
            resumed = true;
        }
        else
        {
            var result = Simulation.TryJoin(entry.Element, out owner, account.Account.Nickname);
            if (result != JoinFailure.None) return result;
            accountOwners[id] = owner;
        }
        Attach(entry.Peer, owner, account, entry.Bytes, resumed);
        return JoinFailure.None;
    }

    private void Attach(NetPeer peer, int owner, IssuedAccount? account, int bytes, bool resumed)
    {
        var session = new Session(owner, peer, Simulation.Rules, Simulation.World.GetView(owner))
        { Resumed = resumed, AccountKey = account?.Token is { Length: > 0 } token ? token : null };
        session.Traffic.RecordReceived(bytes, session.Clock.Elapsed.TotalSeconds);
        sessions.Add(peer.Id, session);
        Welcome(session);
    }

    private void Welcome(Session session)
    {
        if (!Simulation.World.TryGetView(session.Owner, out var view)) { EndSession(session, SessionEndReason.BaseDestroyed); return; }
        try
        {
            Protocol.WriteWelcome(writer, session.Owner, Simulation.Rules.MapSize, session.Resumed, session.AccountKey,
                Simulation.Rules.RoomPlayers, Simulation.World.MapLayout == null ? (byte)0 : WorldMapLayout.CurrentVersion);
            Send(session, DeliveryMethod.ReliableOrdered);
            SendFog(session, view);
            SendGameplay(session, view);
        }
        catch (ReplicationOverflowException) { manager.DisconnectPeerForce(session.Peer); }
        finally
        {
            if (session.AccountKey != null) CryptographicOperations.ZeroMemory(session.AccountKey);
            session.AccountKey = null;
        }
    }

    private void DeliverChat(int owner, ChatMessage message)
    {
        foreach (Session session in sessions.Values)
        {
            if (session.Owner != owner) continue;
            try
            {
                M5Protocol.WriteChatMessage(writer, message);
                Send(session, DeliveryMethod.ReliableOrdered, M5Protocol.ChatChannel);
            }
            catch (ReplicationOverflowException) { manager.DisconnectPeerForce(session.Peer); }
            return;
        }
    }

    private static bool IsLocal(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address) || address.IsIPv6LinkLocal) return true;
        byte[] bytes = address.GetAddressBytes();
        return bytes.Length == 4 && (bytes[0] == 10 || bytes[0] == 172 && bytes[1] is >= 16 and <= 31 ||
            bytes[0] == 192 && bytes[1] == 168 || bytes[0] == 169 && bytes[1] == 254);
    }
}
