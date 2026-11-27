using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ElementalLegion.Client.Bootstrap;
using NUnit.Framework;

namespace ElementalLegion.Client.Tests
{
    public sealed class RelayDiscoveryTests
    {
        private static readonly Uri Worker = new Uri("https://elemental-legion-relay.legion-tests.workers.dev/relay");
        private const string Relay = "https://drifting-planets.trycloudflare.com";

        [Test]
        public void MissingFileAllowsLocalRelayFallback()
        {
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Assert.That(RelayDiscovery.ReadCloudRelayUrl(directory), Is.Null);
            Assert.That(RelayDiscovery.ReadConfiguration(directory), Is.Null);
        }

        [TestCase("https://elemental-legion-online.legion-tests.workers.dev", true)]
        [TestCase("https://elemental-legion-online-v36.legion-tests.workers.dev", true)]
        [TestCase("https://elemental-legion-online-v036.legion-tests.workers.dev", false)]
        [TestCase("https://elemental-legion-online-v36.legion-tests.workers.dev/rooms", false)]
        [TestCase("https://elemental-legion-online.legion-tests.workers.dev/", false)]
        [TestCase("https://elemental-legion-online.legion-tests.workers.dev:443", false)]
        [TestCase("https://elemental-legion-online.legion-tests.workers.dev?x=1", false)]
        [TestCase("https://elemental-legion-online.legion-tests.workers.dev#fragment", false)]
        [TestCase("https://elemental-legion-online.legion-tests.workers.dev/rooms", false)]
        [TestCase("https://name@elemental-legion-online.legion-tests.workers.dev", false)]
        [TestCase("https://elemental-legion-online.legion-tests.workers.dev.example.com", false)]
        [TestCase("https://elemental-legion-relay.legion-tests.workers.dev", false)]
        [TestCase("http://elemental-legion-online.legion-tests.workers.dev", false)]
        public void CloudRelayRequiresExpectedHttpsOrigin(string address, bool valid)
        {
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                File.WriteAllText(Path.Combine(directory, RelayDiscovery.CloudRelayConfigFileName), address + "\r\n");
                if (valid)
                    Assert.That(RelayDiscovery.ReadCloudRelayUrl(directory), Is.EqualTo(address));
                else
                    Assert.Throws<InvalidOperationException>(() => RelayDiscovery.ReadCloudRelayUrl(directory));
            }
            finally { Directory.Delete(directory, true); }
        }

        [TestCase("https://elemental-legion-relay.legion-tests.workers.dev/relay", true)]
        [TestCase("https://elemental-legion-relay.legion.tests.workers.dev/relay", false)]
        [TestCase("https://elemental-legion-relay.legion-tests.workers.dev/relay?random=1", false)]
        [TestCase("https://elemental-legion-relay.legion-tests.workers.dev:443/relay", false)]
        [TestCase("https://legion.example.com/relay", false)]
        [TestCase("", false)]
        public void ConfigurationRequiresExpectedWorkerAddress(string address, bool valid)
        {
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                File.WriteAllText(Path.Combine(directory, RelayDiscovery.ConfigFileName), address + "\r\n");
                if (valid)
                    Assert.That(RelayDiscovery.ReadConfiguration(directory), Is.EqualTo(Worker));
                else
                    Assert.Throws<InvalidOperationException>(() => RelayDiscovery.ReadConfiguration(directory));
            }
            finally { Directory.Delete(directory, true); }
        }

        [Test]
        public async Task EachLookupRequestsCurrentAddressWithoutCredentials()
        {
            string current = Relay;
            using var http = new HttpClient(new Handler(request =>
            {
                Assert.That(request.RequestUri, Is.EqualTo(Worker));
                Assert.That(request.Method, Is.EqualTo(HttpMethod.Get));
                Assert.That(request.Content, Is.Null);
                Assert.That(request.Headers.Authorization, Is.Null);
                Assert.That(request.Headers.Contains("Cookie"), Is.False);
                Assert.That(request.Headers.UserAgent.ToString(), Does.Contain("ElementalLegion-RelayDiscovery"));
                return Reply(HttpStatusCode.OK, current);
            }));

            Assert.That(await RelayDiscovery.Resolve(http, Worker, default), Is.EqualTo(Relay));
            current = "https://spinning-planets.trycloudflare.com";
            Assert.That(await RelayDiscovery.Resolve(http, Worker, default), Is.EqualTo(current));
        }

        [TestCase("https://drifting-planets.trycloudflare.com/", "text/plain")]
        [TestCase("https://drifting-planets.trycloudflare.com\n", "text/plain")]
        [TestCase("https://drifting.planets.trycloudflare.com", "text/plain")]
        [TestCase("https://drifting-planets.trycloudflare.com.example.com", "text/plain")]
        [TestCase(Relay, "application/json")]
        public void InvalidRelayResponseIsRejected(string address, string mediaType)
        {
            using var http = new HttpClient(new Handler(_ => Reply(HttpStatusCode.OK, address, mediaType)));
            Assert.ThrowsAsync<InvalidOperationException>(async () => await RelayDiscovery.Resolve(http, Worker, default));
        }

        [Test]
        public void OversizedRelayResponseIsRejected()
        {
            using var http = new HttpClient(new Handler(_ => Reply(HttpStatusCode.OK, new string('a', 129))));
            Assert.ThrowsAsync<InvalidOperationException>(async () => await RelayDiscovery.Resolve(http, Worker, default));
        }

        [TestCase(HttpStatusCode.NotFound, "공개된 인터넷 중계기 주소가 없습니다")]
        [TestCase(HttpStatusCode.Redirect, "인터넷 중계기 주소를 가져오지 못했습니다")]
        public void FailedLookupDoesNotReturnAnAddress(HttpStatusCode status, string message)
        {
            using var http = new HttpClient(new Handler(_ => Reply(status, Relay)));
            var failure = Assert.ThrowsAsync<InvalidOperationException>(async () => await RelayDiscovery.Resolve(http, Worker, default));
            Assert.That(failure.Message, Does.Contain(message));
        }

        private static HttpResponseMessage Reply(HttpStatusCode status, string body, string mediaType = "text/plain") =>
            new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, mediaType) };

        private sealed class Handler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> reply;

            internal Handler(Func<HttpRequestMessage, HttpResponseMessage> reply) => this.reply = reply;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
                Task.FromResult(reply(request));
        }
    }
}
