using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ElementalLegion.Client.Bootstrap
{
    internal static class RelayDiscovery
    {
        internal const string ConfigFileName = "relay-discovery-url.txt";
        internal const string CloudRelayConfigFileName = "cloud-relay-url.txt";
        private const int MaxAddressBytes = 128;
        private const string DnsLabel = @"[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?";
        private static readonly Regex WorkerAddress = new Regex(@"\Ahttps://elemental-legion-relay\." + DnsLabel + @"\.workers\.dev/relay\z");
        private static readonly Regex CloudRelayAddress = new Regex(@"\Ahttps://elemental-legion-online(?:-v[1-9][0-9]{0,4})?\." + DnsLabel + @"\.workers\.dev\z");
        private static readonly Regex TestRelayAddress = new Regex(@"\Ahttps://" + DnsLabel + @"\.trycloudflare\.com\z");
        private static readonly HttpClient Http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });

        internal static bool IsTestRelayAddress(string address) => address != null && TestRelayAddress.IsMatch(address);

        internal static Uri ReadConfiguration(string directory)
        {
            string address = ReadAddressFile(directory, ConfigFileName, WorkerAddress, "인터넷 중계기 주소를 찾는 설정이 올바르지 않습니다.");
            return address == null ? null : new Uri(address);
        }

        internal static string ReadCloudRelayUrl(string directory) =>
            ReadAddressFile(directory, CloudRelayConfigFileName, CloudRelayAddress, "Cloudflare 중계 주소 설정이 올바르지 않습니다.");

        private static string ReadAddressFile(string directory, string fileName, Regex pattern, string error)
        {
            try
            {
                using FileStream stream = File.Open(Path.Combine(directory, fileName), FileMode.Open, FileAccess.Read,
                    FileShare.Read | FileShare.Delete);
                var data = new byte[MaxAddressBytes + 1];
                int size = 0;
                int read;
                while (size < data.Length && (read = stream.Read(data, size, data.Length - size)) != 0)
                    size += read;

                string address = Encoding.UTF8.GetString(data, 0, size).Trim('\ufeff', '\r', '\n', ' ', '\t');
                if (size > MaxAddressBytes || !pattern.IsMatch(address))
                    throw new InvalidOperationException(error);
                return address;
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }

        internal static Task<string> Resolve(Uri discovery, CancellationToken stop) => Resolve(Http, discovery, stop);

        internal static async Task<string> Resolve(HttpClient http, Uri discovery, CancellationToken stop)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            using var request = new HttpRequestMessage(HttpMethod.Get, discovery);
            request.Headers.UserAgent.ParseAdd("ElementalLegion-RelayDiscovery/1.0");
            using HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (response.StatusCode == HttpStatusCode.NotFound)
                throw new InvalidOperationException("공개된 인터넷 중계기 주소가 없습니다. 방장이 중계기를 켠 뒤 새로고침하세요.");
            if (response.StatusCode != HttpStatusCode.OK)
                throw new InvalidOperationException("인터넷 중계기 주소를 가져오지 못했습니다. 잠시 후 다시 시도하세요.");
            if (!string.Equals(response.Content?.Headers.ContentType?.MediaType, "text/plain", StringComparison.OrdinalIgnoreCase) ||
                response.Content.Headers.ContentLength > MaxAddressBytes)
                throw InvalidRelayAddress();

            using Stream stream = await response.Content.ReadAsStreamAsync();
            var data = new byte[MaxAddressBytes + 1];
            int size = 0;
            int read;
            while (size < data.Length && (read = await stream.ReadAsync(data, size, data.Length - size, timeout.Token)) != 0)
                size += read;

            string address = Encoding.UTF8.GetString(data, 0, size);
            return size <= MaxAddressBytes && IsTestRelayAddress(address) ? address : throw InvalidRelayAddress();
        }

        private static InvalidOperationException InvalidRelayAddress() =>
            new InvalidOperationException("공개된 인터넷 중계기 주소가 올바르지 않습니다.");
    }
}
