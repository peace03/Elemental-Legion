using System;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ElementalLegion.Shared.Net
{
    /// <summary>
    /// 방 서버가 준비되지 못했을 때 방장이 받은 예약을 중계에서 즉시 닫는다.
    /// 새 통신 경로를 만들지 않고 기존 <c>/rooms/{roomId}/host</c> 인증을 그대로 쓴다.
    /// 중계는 인증된 방장 연결이 참가자 없이 끊기면 방과 목록 예약을 함께 종료한다.
    /// </summary>
    public static class HostedRoomRelease
    {
        /// <summary>중계의 인증 대기 시한(5초)과 같다. 정리는 이 시간 안에 끝나지 않으면 포기한다.</summary>
        public const double DefaultTimeoutSeconds = 5;
        private const int KeyBytes = 32;
        private const int MaxControlBytes = 2048;

        /// <summary>
        /// 아직 방장 서버가 사용하지 않은 hostKey로 방장 연결을 열고 바로 닫는다.
        /// 중계가 준비 응답을 보냈으면 true다. 이미 방 서버가 키를 사용했거나 예약이 끝났으면 false이며,
        /// 이때는 방 서버 프로세스 종료로 중계가 방을 정리한다. 키는 로그·예외 메시지에 남기지 않는다.
        /// </summary>
        public static Task<bool> ReleaseAsync(Uri serviceOrigin, string roomId, string hostKey, CancellationToken stop,
            double timeoutSeconds = DefaultTimeoutSeconds)
            => ReleaseAsync(serviceOrigin, roomId, hostKey, stop, timeoutSeconds, null);

        /// <summary>테스트가 자체 서명 인증서를 신뢰하는 소켓을 넣을 때만 쓴다. 게임 코드는 기본 소켓을 쓴다.</summary>
        internal static async Task<bool> ReleaseAsync(Uri serviceOrigin, string roomId, string hostKey, CancellationToken stop,
            double timeoutSeconds, Func<ClientWebSocket> socketFactory)
        {
            if (serviceOrigin == null || !serviceOrigin.IsAbsoluteUri || serviceOrigin.Scheme != Uri.UriSchemeHttps ||
                serviceOrigin.UserInfo.Length != 0 || serviceOrigin.Query.Length != 0 || serviceOrigin.Fragment.Length != 0)
                throw new ArgumentException("보안 중계 주소가 필요합니다.", nameof(serviceOrigin));
            if (!Guid.TryParseExact(roomId, "N", out Guid parsed) || parsed.ToString("N") != roomId)
                throw new ArgumentException("방 ID 형식이 잘못됐습니다.", nameof(roomId));
            if (double.IsNaN(timeoutSeconds) || double.IsInfinity(timeoutSeconds) || timeoutSeconds <= 0)
                throw new ArgumentOutOfRangeException(nameof(timeoutSeconds));
            byte[] key = DecodeKey(hostKey);
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
                timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
                using ClientWebSocket socket = socketFactory?.Invoke() ?? new ClientWebSocket();
                bool accepted = false;
                try
                {
                    socket.Options.SetRequestHeader("User-Agent", Protocol.OnlineUserAgent);
                    Uri address = new UriBuilder(serviceOrigin)
                    {
                        Scheme = "wss", Port = serviceOrigin.Port, Path = "/rooms/" + roomId + "/host"
                    }.Uri;
                    await socket.ConnectAsync(address, timeout.Token).ConfigureAwait(false);
                    await socket.SendAsync(new ArraySegment<byte>(key), WebSocketMessageType.Binary, true, timeout.Token).ConfigureAwait(false);
                    Array.Clear(key, 0, key.Length);
                    accepted = await ReceiveReady(socket, timeout.Token).ConfigureAwait(false);
                    // 종료 프레임만 보내고 응답은 기다리지 않는다. 중계는 이를 방장 연결 종료로 처리하며
                    // 닫기 응답 없이 소켓을 정리할 수 있다.
                    if (socket.State == WebSocketState.Open || socket.State == WebSocketState.CloseReceived)
                        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", timeout.Token).ConfigureAwait(false);
                    return accepted;
                }
                catch (Exception error) when (error is WebSocketException || error is IOException ||
                    error is OperationCanceledException && !stop.IsCancellationRequested)
                {
                    // 정리는 최선의 노력이다. 준비 응답 뒤의 전송 오류도 연결이 끊긴 것이므로 중계가 방을 닫는다.
                    // 그 밖의 실패는 중계의 예약 시한(30초)이 남은 예약을 지운다.
                    socket.Abort();
                    return accepted;
                }
            }
            finally { Array.Clear(key, 0, key.Length); }
        }

        private static async Task<bool> ReceiveReady(ClientWebSocket socket, CancellationToken stop)
        {
            var buffer = new byte[MaxControlBytes];
            int length = 0;
            while (true)
            {
                if (length == buffer.Length) return false;
                WebSocketReceiveResult result = await socket.ReceiveAsync(
                    new ArraySegment<byte>(buffer, length, buffer.Length - length), stop).ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close) return false;
                if (result.MessageType != WebSocketMessageType.Text) return false;
                length += result.Count;
                if (result.EndOfMessage) break;
            }
            try
            {
                var message = JObject.Parse(new UTF8Encoding(false, true).GetString(buffer, 0, length));
                return message["kind"]?.Type == JTokenType.String && (string)message["kind"] == "ready";
            }
            // DecoderFallbackException은 ArgumentException이다.
            catch (Exception error) when (error is JsonException || error is ArgumentException) { return false; }
        }

        private static byte[] DecodeKey(string hex)
        {
            if (hex == null || hex.Length != KeyBytes * 2) throw new ArgumentException("방장 키 형식이 잘못됐습니다.", nameof(hex));
            var key = new byte[KeyBytes];
            for (int index = 0; index < key.Length; index++)
            {
                int high = HexValue(hex[index * 2]), low = HexValue(hex[index * 2 + 1]);
                if (high < 0 || low < 0)
                {
                    Array.Clear(key, 0, key.Length);
                    throw new ArgumentException("방장 키 형식이 잘못됐습니다.", nameof(hex));
                }
                key[index] = (byte)(high << 4 | low);
            }
            return key;
        }

        private static int HexValue(char digit) => digit switch
        {
            >= '0' and <= '9' => digit - '0',
            >= 'a' and <= 'f' => digit - 'a' + 10,
            >= 'A' and <= 'F' => digit - 'A' + 10,
            _ => -1
        };
    }
}
