using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Security;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using ElementalLegion.Server;
using ElementalLegion.Shared.Net;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>방 서버를 띄우지 못한 방장이 기존 방장 인증 경로로 중계 예약을 즉시 정리하는지 확인한다.</summary>
[Collection(RealTimeNetworkCollection.Name)]
public sealed class HostedRoomReleaseTests
{
    [Fact]
    public async Task UnusedHostKeyReleasesTheReservationSoTheCreatorCanCreateAgain()
    {
        await using var fixture = await RelayFixture.Start();
        string creator = await fixture.Account("방장");
        var (roomId, hostKey) = await fixture.CreateHosted(creator);
        Assert.Equal("alreadyInRoom", await fixture.CreateHostedError(creator));

        Assert.True(await HostedRoomRelease.ReleaseAsync(fixture.Origin, roomId, hostKey, fixture.Stop, HostedRoomRelease.DefaultTimeoutSeconds, fixture.Socket));

        // 중계는 방장 연결 종료를 비동기로 처리한다. 예약 시한(30초)보다 훨씬 빨리 풀려야 한다.
        var released = System.Diagnostics.Stopwatch.StartNew();
        while (await fixture.CreateHostedError(creator) == "alreadyInRoom")
        {
            Assert.True(released.Elapsed < TimeSpan.FromSeconds(5), "방 예약이 정리되지 않았습니다.");
            await Task.Delay(50, fixture.Stop);
        }
        // 이미 쓴 키는 다시 방장 권한을 얻지 못한다.
        Assert.False(await HostedRoomRelease.ReleaseAsync(fixture.Origin, roomId, hostKey, fixture.Stop, HostedRoomRelease.DefaultTimeoutSeconds, fixture.Socket));
    }

    [Fact]
    public async Task ReleaseRejectsMalformedInputsWithoutContactingTheRelay()
    {
        var origin = new Uri("https://127.0.0.1:1");
        string room = Guid.NewGuid().ToString("N");
        string key = new('a', 64);
        await Assert.ThrowsAsync<ArgumentException>(() => HostedRoomRelease.ReleaseAsync(new Uri("http://127.0.0.1:1"), room, key, default));
        await Assert.ThrowsAsync<ArgumentException>(() => HostedRoomRelease.ReleaseAsync(origin, room.ToUpperInvariant(), key, default));
        await Assert.ThrowsAsync<ArgumentException>(() => HostedRoomRelease.ReleaseAsync(origin, room, key[..63], default));
        await Assert.ThrowsAsync<ArgumentException>(() => HostedRoomRelease.ReleaseAsync(origin, room, new string('g', 64), default));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => HostedRoomRelease.ReleaseAsync(origin, room, key, default, double.NaN));
    }

    [Fact]
    public async Task UnreachableRelayReportsFailureInsteadOfThrowing()
    {
        // 사용하지 않는 루프백 포트: 연결 거부를 정리 실패(false)로 돌려준다.
        using var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        Assert.False(await HostedRoomRelease.ReleaseAsync(new Uri($"https://127.0.0.1:{port}"),
            Guid.NewGuid().ToString("N"), new string('a', 64), default, timeoutSeconds: 3));
    }

    private sealed class RelayFixture : IAsyncDisposable
    {
        private readonly CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));
        private readonly X509Certificate2 certificate;
        private readonly Microsoft.AspNetCore.Builder.WebApplication relay;
        private readonly HttpClient http;
        private readonly string directory;
        private readonly string dataHash;

        private RelayFixture(X509Certificate2 certificate, Microsoft.AspNetCore.Builder.WebApplication relay, Uri origin, string directory, string dataHash)
        {
            this.certificate = certificate;
            this.relay = relay;
            this.directory = directory;
            this.dataHash = dataHash;
            Origin = origin;
            http = new HttpClient(new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = (_, presented, _, errors) => IsTestCertificate(presented, errors)
            }) { BaseAddress = origin };
        }

        internal Uri Origin { get; }
        internal CancellationToken Stop => timeout.Token;

        internal static async Task<RelayFixture> Start()
        {
            string directory = Directory.CreateTempSubdirectory("elemental-release-test-").FullName;
            var rules = GameRulesTests.Rules();
            var settings = new NetworkSettings(GameRulesTests.Data());
            using var rsa = RSA.Create(2048);
            var request = new CertificateRequest("CN=127.0.0.1", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var names = new SubjectAlternativeNameBuilder();
            names.AddIpAddress(IPAddress.Loopback);
            request.CertificateExtensions.Add(names.Build());
            using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(30));
            var certificate = X509CertificateLoader.LoadPkcs12(generated.Export(X509ContentType.Pkcs12), null);
            var relay = OnlineGameServer.Build(rules, settings, 0, certificate, directory);
            await relay.StartAsync();
            var address = new Uri(relay.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single());
            return new RelayFixture(certificate, relay, address, directory, rules.DataHash);
        }

        internal ClientWebSocket Socket()
        {
            var socket = new ClientWebSocket();
            socket.Options.RemoteCertificateValidationCallback = (_, presented, _, errors) => IsTestCertificate(presented, errors);
            return socket;
        }

        internal async Task<string> Account(string nickname)
            => (await Post("/accounts", new { nickname }, null)).Body.GetProperty("token").GetString()!;

        internal async Task<(string RoomId, string HostKey)> CreateHosted(string token)
        {
            var (status, body) = await Post("/hosted-rooms", HostedBody(), token);
            Assert.Equal(HttpStatusCode.OK, status);
            return (body.GetProperty("room").GetProperty("id").GetString()!, body.GetProperty("hostKey").GetString()!);
        }

        /// <summary>방 생성이 성공하면 null, 실패하면 오류 코드를 돌려준다.</summary>
        internal async Task<string?> CreateHostedError(string token)
        {
            var (status, body) = await Post("/hosted-rooms", HostedBody(), token);
            return status == HttpStatusCode.OK ? null : body.GetProperty("error").GetString();
        }

        private object HostedBody() => new { title = "정리 확인 방", minimumPlayers = 2, capacity = 2, version = Protocol.Version, dataHash };

        private async Task<(HttpStatusCode Status, JsonElement Body)> Post(string path, object payload, string? token)
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(payload) };
            if (token != null) message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await http.SendAsync(message, Stop);
            return (response.StatusCode, await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: Stop));
        }

        private bool IsTestCertificate(X509Certificate? presented, SslPolicyErrors errors) =>
            (errors & SslPolicyErrors.RemoteCertificateNameMismatch) == 0 && presented?.GetCertHashString() == certificate.Thumbprint;

        public async ValueTask DisposeAsync()
        {
            http.Dispose();
            await relay.StopAsync();
            await relay.DisposeAsync();
            certificate.Dispose();
            timeout.Dispose();
            try { Directory.Delete(directory, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
