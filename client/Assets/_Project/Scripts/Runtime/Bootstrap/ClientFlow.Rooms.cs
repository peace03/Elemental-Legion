using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ElementalLegion.Client.UI;
using ElementalLegion.Shared.Net;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ElementalLegion.Client.Bootstrap
{
    public sealed partial class ClientFlow
    {
        [SerializeField, Tooltip("배포에서 사용하는 고정 HTTPS 서비스 주소입니다. 예: https://play.example.com")]
        private string onlineServiceUrl;

        private IReadOnlyList<ClientScreen.RoomCard> roomCards = Array.Empty<ClientScreen.RoomCard>();
        private NetworkSettings network;
        private CancellationTokenSource roomOperation;
        private ClientConnection pendingConnection;
        private JoinTarget pendingRoomTarget;
        private bool showingRoomForm;
        /// <summary>true면 현재 대기실·전장이 인프로세스 싱글플레이라서 종료 시 서버 목록 대신 타이틀로 돌아간다.</summary>
        private bool singleplayerSession;

        private static string ReadRelayTestUrl()
        {
            try
            {
                string directory = Application.dataPath;
#if UNITY_EDITOR
                directory = Path.Combine(directory, "../../.artifacts/relay-test");
                try
                {
                    using FileStream stopped = File.Open(Path.Combine(directory, "relay.lock"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    return null;
                }
                // Windows 공유 위반은 실행기가 잠금을 보유하고 있다는 뜻이다.
                catch (IOException error) when ((error.HResult & 0xffff) == 32) { }
#endif
                var file = new FileInfo(Path.Combine(directory, "relay-test-url.txt"));
                if (!file.Exists || file.Length > 128) return null;
                string address = File.ReadAllText(file.FullName).Trim();
                return RelayDiscovery.IsTestRelayAddress(address) ? address : null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        private async Task<string> ResolveOnlineService(CancellationToken stop)
        {
            if (!string.IsNullOrWhiteSpace(onlineServiceUrl)) return onlineServiceUrl;
            string directory = Application.dataPath;
            string cloudDirectory = directory;
#if UNITY_EDITOR
            string artifacts = Path.Combine(directory, "../../.artifacts");
            cloudDirectory = Path.Combine(artifacts, "cloud-relay");
            directory = Path.Combine(artifacts, "relay-test");
#endif
            string cloudRelay = RelayDiscovery.ReadCloudRelayUrl(cloudDirectory);
            if (cloudRelay != null) return cloudRelay;
            Uri discovery = RelayDiscovery.ReadConfiguration(directory);
            return discovery == null ? ReadRelayTestUrl() : await RelayDiscovery.Resolve(discovery, stop);
        }

        private void NewScreen()
        {
            if (screen != null)
            {
                screen.gameObject.SetActive(false);
                Destroy(screen.gameObject);
            }
            var holder = new GameObject("Observatory screen");
            SceneManager.MoveGameObjectToScene(holder, primary);
            screen = holder.AddComponent<ClientScreen>();
            screen.UseCelestialMenu = true;
            screen.Initialize(ui, 20);
            screen.Scale(preferences.Display.UiPercent);
        }

        private void ShowBrowser(string detail = "")
        {
            PlayMenuBackgroundMusic();
            showingRoomForm = false;
            NewScreen();
            screen.BuildRoomIndex(roomCards, ShowRoomForm, RefreshRooms, ServerBack);
            if (detail.Length > 0) screen.SetConnecting(false, detail);
            screen.Focus();
        }

        /// <summary>타이틀 화면을 새로 만든다. 싱글플레이 취소·종료 후 복귀에도 쓴다.</summary>
        private void ShowTitle()
        {
            singleplayerSession = false;
            PlayMenuBackgroundMusic();
            showingRoomForm = false;
            NewScreen();
            screen.BuildTitle(preferences.Nickname, preferences.SaveNickname, null,
                StartSingleplayer, () => Navigate("ServerBrowser"), OpenSettings,
                () => screen.ShowMatchups(rules, document, elementNames), Quit);
            screen.Focus();
        }

        private void ShowRoomForm()
        {
            if (busy) return;
            showingRoomForm = true;
            NewScreen();
            screen.BuildRoomForm(rules.MaxPlayers, CreateRoom, ServerBack);
            screen.Focus();
        }

        private void RefreshRooms()
        {
            if (busy) return;
            if (roomCards.Count > 0)
            {
                roomCards = Array.Empty<ClientScreen.RoomCard>();
                ShowBrowser();
            }
            StartCoroutine(RoomRequest(async token =>
            {
                string serviceUrl = await ResolveOnlineService(token);
                return new { ServiceUrl = serviceUrl, Rooms = await new OnlineRoomService(serviceUrl).List(token) };
            }, listing =>
            {
                var cards = new List<ClientScreen.RoomCard>(listing.Rooms.Length);
                foreach (OnlineRoomService.Room room in listing.Rooms)
                    cards.Add(new ClientScreen.RoomCard(room.title, room.count, room.capacity, room.running,
                        () => OpenOnlineRoom(listing.ServiceUrl, room), room.persistent, room.passwordRequired));
                roomCards = cards;
                ShowBrowser();
            }, "인터넷 방을 불러오는 중…"));
        }

        private void CreateRoom(string title, int minimum, int capacity, string password)
        {
            if (busy) return;
            StartCoroutine(RoomRequest(async token =>
            {
                string serviceUrl = await ResolveOnlineService(token);
                var online = new OnlineRoomService(serviceUrl);
                var hosted = await online.CreateHosted(title, minimum, capacity, password, preferences.Nickname, rules.DataHash, token);
                LanRoomService.HostedLaunch host = await LanRoomService.LaunchHosted(hosted.LaunchInput,
                    useTestRelayBuild: serviceUrl == ReadRelayTestUrl(), stop: token);
                try
                {
                    var join = await online.Join(hosted.Room, preferences.Nickname, rules.DataHash, rules.StartingElements[element], token);
                    return new JoinTarget { ServiceUrl = serviceUrl, Endpoint = join.Endpoint, Secret = join.Ticket, PlayerHosted = hosted.Room.playerHosted, Host = host };
                }
                catch { host.Dispose(); throw; }
            }, target => StartCoroutine(ConnectToRoom(target)), "방을 만드는 중…"));
        }

        private void OpenOnlineRoom(string serviceUrl, OnlineRoomService.Room room)
        {
            if (busy) return;
            if (!room.passwordRequired)
            {
                JoinOnlineRoom(serviceUrl, room, null);
                return;
            }
            showingRoomForm = true;
            screen.BuildRoomPassword(room.title, password => JoinOnlineRoom(serviceUrl, room, password), ServerBack);
            screen.Focus();
        }

        private void JoinOnlineRoom(string serviceUrl, OnlineRoomService.Room room, string password)
        {
            if (busy) return;
            StartCoroutine(RoomRequest(async token =>
            {
                var join = await new OnlineRoomService(serviceUrl).Join(
                    room, preferences.Nickname, rules.DataHash, rules.StartingElements[element], token, password);
                return new JoinTarget { ServiceUrl = serviceUrl, Endpoint = join.Endpoint, Secret = join.Ticket, PlayerHosted = room.playerHosted };
            }, target => StartCoroutine(ConnectToRoom(target)), "입장권을 받는 중…"));
        }

        private IEnumerator RoomRequest<T>(Func<CancellationToken, Task<T>> request, Action<T> apply, string progress) where T : class
        {
            busy = joining = true;
            cancelled = false;
            screen.SetConnecting(true, progress);
            using var lifetime = new CancellationTokenSource();
            roomOperation = lifetime;
            Task<T> task = null;
            Exception failure = null;
            try { task = request(lifetime.Token); }
            catch (Exception exception) { failure = exception; }
            if (task != null)
                while (!task.IsCompleted) yield return null;
            roomOperation = null;
            busy = joining = false;
            if (cancelled)
            {
                if (task?.Status == TaskStatus.RanToCompletion && task.Result is IDisposable disposable) disposable.Dispose();
                _ = task?.Exception;
                screen.SetConnecting(false, "요청을 취소했습니다.");
            }
            else if (task?.Status == TaskStatus.RanToCompletion)
            {
                screen.SetConnecting(false, "");
                apply(task.Result);
            }
            else
            {
                screen.ShowRoomFailure(RoomRequestError(failure ?? task?.Exception?.GetBaseException()));
            }
        }

        /// <summary>타이틀의 싱글플레이: 서버 프로세스 없이 로컬 대기실에 들어가 인터넷 방과 같은 대기실 화면을 쓴다.</summary>
        internal void MarkSingleplayerSession() => singleplayerSession = true;

        private void StartSingleplayer()
        {
            if (busy) return;
            var transport = new ClientConnection(rules, network) { DeferGameplay = true };
            transport.ConnectSingleplayer(rules.StartingElements[element], preferences.Nickname,
                startImmediately: false, initialAiCount: 1, openingEnabled: true);
            StartCoroutine(ConnectToRoom(null, transport));
        }

        /// <summary>target이 null이고 local이 있으면 싱글플레이 연결이다.</summary>
        private IEnumerator ConnectToRoom(JoinTarget target, ClientConnection local = null)
        {
            using var lifetime = target;
            pendingRoomTarget = target;
            busy = joining = true;
            cancelled = false;
            singleplayerSession = local != null;
            if (local == null) screen.SetConnecting(true, "서버에 접속 중…");
            ClientConnection transport = local ?? new ClientConnection(rules, network) { DeferGameplay = true };
            pendingConnection = transport;
            if (target?.PlayerHosted == true) EnableHostMigration(transport, target.ServiceUrl);
            string error = null;
            if (local == null)
            {
                try
                {
                    transport.ConnectOnline(target.Endpoint, target.Secret, supportsReports: !target.PlayerHosted);
                }
                catch (Exception exception) { error = RoomRequestError(exception); }
                finally { target.ClearSecret(); }
            }

            LobbyMember[] members = null;
            LobbyError? lobbyError = null;
            bool confirmedOpening = false;
            MigrationPhase shownMigration = MigrationPhase.None;
            bool chatChanged = true;
            void MarkLobbyChatChanged() => chatChanged = true;
            transport.LobbyChatChanged += MarkLobbyChatChanged;
            try
            {
                while (!cancelled && error == null && transport.State is ConnectionState.Connecting or ConnectionState.Lobby)
                {
                    transport.Poll();
                    if (!cancelled && transport.State is ConnectionState.Lobby or ConnectionState.Connected)
                        target?.DetachHost();
                    if (transport.Lobby is LobbyState lobby && (lobby.Members != members || confirmedOpening != lobby.OpeningEnabled ||
                        lobbyError != transport.LastLobbyError || shownMigration != transport.MigrationStatus))
                    {
                        if (members == null)
                        {
                            NewScreen();
                            screen.LobbyOpeningRequested = transport.SetLobbyOpening;
                            screen.BuildLobby(startingNames, rules, element, lobby.Capacity, (chosen, ready) =>
                            {
                                element = chosen;
                                transport.SetLobbyReady(rules.StartingElements[chosen], ready);
                            },
                                transport.SetLobbyAiCount, transport.SetLobbyAiDifficulty, transport.StartRoom, ServerBack, transport.SetLobbyColor);
                            if (singleplayerSession) screen.ConfigureLobbySingleplayer();
                            else screen.ConfigureLobbyChat(network.ChatMaxLength, transport.SendLobbyChat);
                            screen.Focus();
                            if (rules.StartingElements[element] != lobby.Members[lobby.SelfIndex].Element)
                                transport.SetLobbyReady(rules.StartingElements[element], false);
                        }
                        members = lobby.Members;
                        lobbyError = transport.LastLobbyError;
                        confirmedOpening = lobby.OpeningEnabled;
                        screen.SetLobby(lobby, elementNames, rules.StartingElements, lobbyError, transport.IsMigrating);
                    }
                    if (chatChanged && members != null && transport.State == ConnectionState.Lobby)
                    {
                        chatChanged = false;
                        screen.SetLobbyChat(transport.LobbyChatHistory);
                    }
                    shownMigration = transport.MigrationStatus;
                    yield return null;
                }
            }
            finally { transport.LobbyChatChanged -= MarkLobbyChatChanged; }
            if (!cancelled && error == null && transport.State == ConnectionState.Connected && transport.IssuedAccountKey != null)
            {
                Array.Clear(transport.IssuedAccountKey, 0, transport.IssuedAccountKey.Length);
                error = "온라인 서버의 입장 응답이 잘못됐습니다.";
            }
            if (!cancelled && error == null && transport.State == ConnectionState.Connected)
            {
                if (members != null)
                {
                    screen.SetInteractive(false);
                    screen.SetLobbyStarting(transport.Opening.IsHolding);
                }
                else if (transport.Resumed)
                {
                    screen.SetConnecting(true, "이전 군단으로 복귀하는 중…");
                }
                yield return LoadField(transport);
            }
            else
            {
                if (singleplayerSession)
                {
                    if (error == null && !cancelled && !string.IsNullOrEmpty(transport.Error))
                        Debug.LogWarning("싱글플레이 시작 실패: " + transport.Error);
                    ShowTitle();
                }
                else if (cancelled) ShowBrowser("접속을 취소했습니다.");
                else
                {
                    ShowBrowser();
                    screen.ShowRoomFailure(error ?? ClientBootstrap.FailureText(transport.JoinFailure, transport.Error));
                }
            }
            if (game == null) { DisposeHostMigration(); transport.Dispose(); }
            pendingConnection = null;
            pendingRoomTarget = null;
            busy = joining = false;
            RefreshInput();
        }

        private static string RoomRequestError(Exception error) => error switch
        {
            InvalidOperationException invalid => invalid.Message,
            OperationCanceledException => "서버 응답 시간이 초과됐습니다.",
            System.Security.Cryptography.CryptographicException => "Windows에 저장된 복귀 키를 읽을 수 없습니다.",
            _ => "서버 연결을 확인하세요. 요청을 완료하지 못했습니다."
        };

        private sealed class JoinTarget : IDisposable
        {
            internal string ServiceUrl;
            internal Uri Endpoint;
            internal byte[] Secret;
            internal bool PlayerHosted;
            internal LanRoomService.HostedLaunch Host;

            internal void ClearSecret()
            {
                if (Secret == null) return;
                Array.Clear(Secret, 0, Secret.Length);
                Secret = null;
            }

            internal void DetachHost()
            {
                Host?.Detach();
                Host = null;
            }

            public void Dispose()
            {
                ClearSecret();
                Host?.Dispose();
                Host = null;
            }
        }
    }
}
