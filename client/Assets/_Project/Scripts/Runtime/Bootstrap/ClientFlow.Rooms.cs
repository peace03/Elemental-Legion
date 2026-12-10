using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ElementalLegion.Client.UI;
using ElementalLegion.Shared.Data;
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
        /// <summary>진행 중인 방 요청의 최신 안내 문구다. 어느 스레드에서든 쓰고 RoomRequest가 화면에 반영한다.</summary>
        private volatile string roomProgress;
        private ClientConnection pendingConnection;
        private JoinTarget pendingRoomTarget;
        private bool showingRoomForm;
        /// <summary>true면 현재 대기실·전장이 인프로세스 싱글플레이라서 종료 시 서버 목록 대신 타이틀로 돌아간다.</summary>
        private bool singleplayerSession;
        /// <summary>true면 현재 전장이 튜토리얼이다. 승리하면 완료를 저장한다.</summary>
        private bool tutorialSession;
        /// <summary>마지막으로 받은 인터넷 계정 진행. 서버 검증 결과를 보여 주기만 하고 판단은 서버가 한다.</summary>
        private OnlineRoomService.Progression onlineProgression;
        private string progressionServiceUrl;
        /// <summary>오프라인(싱글플레이·튜토리얼) 진행. 처음 쓸 때 이 PC 사용자 폴더에서 읽는다.</summary>
        private LocalProgression localProgression;
        /// <summary>현재 로컬 전장 시간을 이미 경험치로 바꿨으면 true다. 한 판에 한 번만 준다.</summary>
        private bool localAwarded;

        private LocalProgression Local => localProgression ??= LocalProgressionStore.Load(rules);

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
            screen.BuildRoomIndex(roomCards, ShowRoomForm, RefreshRooms, ServerBack, ProgressionSummary(), ProgressionUnlocks());
            if (detail.Length > 0) screen.SetConnecting(false, detail);
            screen.Focus();
        }

        /// <summary>타이틀 화면을 새로 만든다. 싱글플레이 취소·종료 후 복귀에도 쓴다.</summary>
        private void ShowTitle()
        {
            singleplayerSession = tutorialSession = false;
            PlayMenuBackgroundMusic();
            showingRoomForm = false;
            NewScreen();
            screen.BuildTitle(preferences.Nickname, preferences.SaveNickname, null,
                () => Navigate("ServerBrowser"), StartSingleplayer, StartTutorial, OpenSettings,
                () => screen.ShowMatchups(rules, document, elementNames), Quit, preferences.TutorialCompleted);
            screen.Focus();
        }

        /// <summary>시작 원소 목록 순번이 계정 해금 범위 밖이면 해금한 첫 원소로 바꾼다. 진행이 없으면 그대로 둔다.</summary>
        private int UnlockedStartingIndex(int index)
        {
            if (onlineProgression == null || IsStartingUnlocked(index)) return index;
            for (int option = 0; option < rules.StartingElements.Count; option++)
                if (IsStartingUnlocked(option)) return option;
            return index;
        }

        private bool IsStartingUnlocked(int index) =>
            onlineProgression == null || Array.IndexOf(onlineProgression.unlocked, rules.Elements[rules.StartingElements[index]].Id) >= 0;

        private bool[] LockedStartingElements()
        {
            if (onlineProgression == null) return null;
            var locked = new bool[rules.StartingElements.Count];
            for (int index = 0; index < locked.Length; index++) locked[index] = !IsStartingUnlocked(index);
            return locked;
        }

        private string ProgressionSummary()
        {
            if (onlineProgression == null) return null;
            var unlocked = new List<string>();
            foreach (string id in onlineProgression.unlocked)
                if (rules.TryElementIndex(id, out int index)) unlocked.Add(elementNames[index]);
            return $"경험치 {onlineProgression.xp} · 해금 {string.Join(", ", unlocked)} · 해금 비용 {onlineProgression.unlockCost}";
        }

        private IReadOnlyList<(string Label, Action Unlock)> ProgressionUnlocks()
        {
            var unlocks = new List<(string, Action)>();
            if (onlineProgression == null || onlineProgression.xp < onlineProgression.unlockCost) return unlocks;
            foreach (string id in onlineProgression.choices)
            {
                if (!rules.TryElementIndex(id, out int index)) continue;
                string captured = id;
                unlocks.Add((elementNames[index], () => UnlockElement(captured)));
            }
            return unlocks;
        }

        private void UnlockElement(string id)
        {
            if (busy || progressionServiceUrl == null) return;
            string serviceUrl = progressionServiceUrl;
            StartCoroutine(RoomRequest(async token =>
                await new OnlineRoomService(serviceUrl).Unlock(preferences.Nickname, id, token), progress =>
            {
                onlineProgression = progress;
                ShowBrowser("주력 원소를 해금했습니다.");
            }, "원소를 해금하는 중…"));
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
                var service = new OnlineRoomService(serviceUrl);
                OnlineRoomService.Room[] rooms = await service.List(token);
                OnlineRoomService.Progression progress = null;
                // 진행 조회가 실패해도 방 목록은 보여 준다. 입장권 발급 때 서버가 다시 검증한다.
                try { progress = await service.GetProgression(preferences.Nickname, token); }
                catch (Exception failure) when (!(failure is OperationCanceledException)) { Debug.Log("계정 진행을 불러오지 못했습니다: " + failure.Message); }
                return new { ServiceUrl = serviceUrl, Rooms = rooms, Progress = progress };
            }, listing =>
            {
                onlineProgression = listing.Progress;
                progressionServiceUrl = listing.ServiceUrl;
                element = UnlockedStartingIndex(element);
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
                // 중계 예약은 30초만 유지되므로 Editor의 방 서버 빌드는 예약보다 먼저 끝낸다.
                string executable = await LanRoomService.PrepareServer(serviceUrl == ReadRelayTestUrl(), allowBuild: true, ReportRoomProgress, token);
                ReportRoomProgress("방을 만드는 중…");
                var online = new OnlineRoomService(serviceUrl);
                // 응답 전에 취소하면 hostKey를 받지 못해 예약을 정리할 수 없다. 생성 요청은 자체 시한(8초)까지 마친다.
                var hosted = await online.CreateHosted(title, minimum, capacity, password, preferences.Nickname, rules.DataHash, CancellationToken.None);
                LanRoomService.HostedLaunch host;
                try
                {
                    token.ThrowIfCancellationRequested();
                    host = await LanRoomService.LaunchHosted(executable, hosted.LaunchInput, token);
                }
                catch
                {
                    // 방 서버가 준비되지 못하면 같은 계정의 재시도가 alreadyInRoom으로 막히지 않게 예약을 바로 닫는다.
                    ReportRoomProgress("방 예약을 정리하는 중…");
                    // 정리는 최선의 노력이다. 정리 중 오류가 사용자에게 보일 원래 실패를 덮지 않게 여기서 끝낸다.
                    try { await online.ReleaseHosted(hosted.Room, hosted.LaunchInput); }
                    catch (Exception cleanup) { Debug.LogWarning("방 예약 정리 중 오류: " + cleanup.GetType().Name); }
                    throw;
                }
                try
                {
                    var join = await online.Join(hosted.Room, preferences.Nickname, rules.DataHash, rules.StartingElements[element], token);
                    return new JoinTarget
                    {
                        ServiceUrl = serviceUrl, Endpoint = join.Endpoint, Secret = join.Ticket, PlayerHosted = hosted.Room.playerHosted,
                        Host = host, HostExecutable = executable
                    };
                }
                // 이미 방장 키를 사용한 방 서버를 종료하면 참가자 없는 방을 중계가 닫고 예약도 지운다.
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
                // 승계 후보는 이미 준비된 최신 방 서버만 쓴다. 입장을 늦추지 않도록 여기서는 빌드하지 않는다.
                string executable = room.playerHosted
                    ? await LanRoomService.PrepareServer(serviceUrl == ReadRelayTestUrl(), allowBuild: false, ReportRoomProgress, token)
                    : null;
                ReportRoomProgress("입장권을 받는 중…");
                var join = await new OnlineRoomService(serviceUrl).Join(
                    room, preferences.Nickname, rules.DataHash, rules.StartingElements[element], token, password);
                return new JoinTarget
                {
                    ServiceUrl = serviceUrl, Endpoint = join.Endpoint, Secret = join.Ticket, PlayerHosted = room.playerHosted,
                    HostExecutable = executable
                };
            }, target => StartCoroutine(ConnectToRoom(target)), "입장권을 받는 중…"));
        }

        private IEnumerator RoomRequest<T>(Func<CancellationToken, Task<T>> request, Action<T> apply, string progress) where T : class
        {
            busy = joining = true;
            cancelled = false;
            screen.SetConnecting(true, progress);
            roomProgress = progress;
            string shownProgress = progress;
            using var lifetime = new CancellationTokenSource();
            roomOperation = lifetime;
            Task<T> task = null;
            Exception failure = null;
            try { task = request(lifetime.Token); }
            catch (Exception exception) { failure = exception; }
            if (task != null)
                while (!task.IsCompleted)
                {
                    // 요청 작업은 스레드 풀에서 진행 문구를 바꿀 수 있으므로 화면 갱신은 메인 스레드에서만 한다.
                    string next = roomProgress;
                    if (!cancelled && next != shownProgress)
                    {
                        shownProgress = next;
                        screen.SetConnecting(true, next);
                    }
                    yield return null;
                }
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

        private void ReportRoomProgress(string message)
        {
            if (!string.IsNullOrEmpty(message)) roomProgress = message;
        }

        /// <summary>타이틀의 싱글플레이: 서버 프로세스 없이 로컬 대기실에 들어가 인터넷 방과 같은 대기실 화면을 쓴다.</summary>
        internal void MarkSingleplayerSession() => singleplayerSession = true;

        private void StartSingleplayer()
        {
            if (busy) return;
            // 오프라인에서도 로컬 진행에서 해금한 주력 원소만 고를 수 있다. 잠긴 원소를 고른 상태면 해금한 첫 원소로 바꾼다.
            element = LocalUnlockedIndex(element);
            localAwarded = false;
            var transport = new ClientConnection(rules, network) { DeferGameplay = true };
            transport.ConnectSingleplayer(rules.StartingElements[element], preferences.Nickname,
                startImmediately: false, initialAiCount: 1, openingEnabled: true, allowedElements: Local.UnlockedMask);
            StartCoroutine(ConnectToRoom(null, transport));
        }

        /// <summary>
        /// 타이틀의 튜토리얼: 대기실 없이 튜토리얼 전용 로컬 전장에 바로 들어간다.
        /// 고른 원소가 아직 잠겨 있으면 튜토리얼이 막히지 않도록 기본 해금 원소로 진행한다(로컬 세션이 대신 고른다).
        /// </summary>
        private void StartTutorial()
        {
            if (busy) return;
            localAwarded = false;
            var transport = new ClientConnection(rules, network) { DeferGameplay = true };
            transport.ConnectTutorial(rules.StartingElements[element], preferences.Nickname, Local.UnlockedMask);
            StartCoroutine(ConnectToRoom(null, transport));
        }

        private bool IsLocallyUnlocked(int index) => Local.IsUnlocked(rules.StartingElements[index]);

        /// <summary>시작 원소 목록 순번이 로컬 해금 범위 밖이면 해금한 첫 원소로 바꾼다.</summary>
        private int LocalUnlockedIndex(int index)
        {
            if (IsLocallyUnlocked(index)) return index;
            for (int option = 0; option < rules.StartingElements.Count; option++)
                if (IsLocallyUnlocked(option)) return option;
            return index;
        }

        private bool[] LocalLockedElements()
        {
            var locked = new bool[rules.StartingElements.Count];
            for (int index = 0; index < locked.Length; index++) locked[index] = !IsLocallyUnlocked(index);
            return locked;
        }

        private string LocalProgressionSummary(string notice = null) =>
            (notice == null ? "" : notice + "\n") +
            $"오프라인 경험치 {Local.Xp} · 잠긴 원소를 누르면 {rules.ProgressionUnlockCost}로 해금";

        /// <summary>싱글플레이 대기실에서 잠긴 원소를 눌렀을 때 로컬 경험치로 해금하고 세션의 허용 범위를 넓힌다.</summary>
        private void UnlockLocalElement(ClientConnection transport, int index)
        {
            string failure = Local.Unlock(rules.StartingElements[index]);
            string notice = failure switch
            {
                null => $"{startingNames[index]} 원소를 해금했습니다.",
                "insufficientXp" => $"경험치가 부족합니다. 해금에 {rules.ProgressionUnlockCost}이(가) 필요합니다.",
                _ => "해금할 수 없는 원소입니다."
            };
            if (failure == null)
            {
                if (!LocalProgressionStore.Save(Local)) notice += " (저장 실패: 이번 실행에만 유지됩니다)";
                transport.UpdateLocalAllowedElements(Local.UnlockedMask);
            }
            screen.SetLobbyLockedElements(LocalLockedElements(), option => UnlockLocalElement(transport, option), LocalProgressionSummary(notice));
        }

        /// <summary>끝난 로컬 전장의 시간을 온라인과 같은 규칙으로 경험치로 바꾼다. 같은 판은 한 번만 준다.</summary>
        private void AwardLocalSession(TimeSpan played)
        {
            if (localAwarded) return;
            localAwarded = true;
            if (Local.Award(played) > 0) LocalProgressionStore.Save(Local);
        }

        /// <summary>target이 null이고 local이 있으면 싱글플레이 연결이다.</summary>
        private IEnumerator ConnectToRoom(JoinTarget target, ClientConnection local = null)
        {
            using var lifetime = target;
            pendingRoomTarget = target;
            busy = joining = true;
            cancelled = false;
            singleplayerSession = local != null;
            tutorialSession = local?.IsTutorial == true;
            if (local == null) screen.SetConnecting(true, "서버에 접속 중…");
            ClientConnection transport = local ?? new ClientConnection(rules, network) { DeferGameplay = true };
            pendingConnection = transport;
            if (target?.PlayerHosted == true) EnableHostMigration(transport, target.ServiceUrl, target.HostExecutable);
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
                            if (singleplayerSession)
                            {
                                screen.ConfigureLobbySingleplayer();
                                ClientConnection lobbyTransport = transport;
                                screen.SetLobbyLockedElements(LocalLockedElements(), option => UnlockLocalElement(lobbyTransport, option),
                                    LocalProgressionSummary());
                            }
                            else if (target?.ServiceUrl != null) screen.SetLobbyLockedElements(LockedStartingElements());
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
            /// <summary>방장 서버와 승계 예비 서버가 함께 쓰는 실행 파일이다. null이면 승계 후보가 되지 않는다.</summary>
            internal string HostExecutable;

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
