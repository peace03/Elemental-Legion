using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ElementalLegion.Client.Bootstrap;
using ElementalLegion.Client.Editor;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor.Compilation;

namespace ElementalLegion.Client.Tests
{
    /// <summary>Editor 방 서버 자동 빌드의 신선도 판정·후보 선택·SDK 선택·Player 제외를 확인한다.</summary>
    public sealed class RoomServerEditorBuildTests
    {
        private const string Sdk = "10.0.302";
        private string repository;

        [SetUp]
        public void CreateRepository()
        {
            repository = Path.Combine(Path.GetTempPath(), $"elemental-room-server-{Guid.NewGuid():N}");
            Write("server/Server/ElementalLegion.Server.csproj", "<Project />");
            Write("server/Server/Program.cs", "class Program {}");
            Write("server/Shared.Build/ElementalLegion.Shared.csproj", "<Project />");
            Write("server/Directory.Build.props", "<Project />");
            Write("shared/Runtime/Sim/World.cs", "class World {}");
            Write("shared/Runtime/Sim/World.cs.meta", "guid: 1");
            Write("shared/Data/gamedata.json", "{}");
            Write("global.json", "{\"sdk\":{\"version\":\"10.0.401\",\"rollForward\":\"latestPatch\"}}");
            Write(".artifacts/editor-room-server/bin/ElementalLegion.Server/release/ElementalLegion.Server.exe", "exe");
        }

        [TearDown]
        public void DeleteRepository()
        {
            if (Directory.Exists(repository)) Directory.Delete(repository, true);
        }

        [Test]
        public void MissingStampOrExecutableIsNotFresh()
        {
            string exe = RoomServerEditorBuild.AutoBuildExecutable(repository);
            string stamp = RoomServerEditorBuild.StampPath(repository);
            string fingerprint = RoomServerFreshness.Fingerprint(repository, Sdk);
            Assert.IsFalse(RoomServerFreshness.IsFresh(stamp, exe, fingerprint), "빌드 기록이 없는 기존 실행 파일은 다시 빌드한다.");

            RoomServerFreshness.WriteStamp(stamp, exe, fingerprint);
            Assert.IsTrue(RoomServerFreshness.IsFresh(stamp, exe, fingerprint));
            File.Delete(exe);
            Assert.IsFalse(RoomServerFreshness.IsFresh(stamp, exe, fingerprint));
        }

        [Test]
        public void IncrementalBuildThatKeepsAnOldExecutableTimestampStaysFresh()
        {
            string exe = Stamp();
            // 증분 빌드는 실행 파일을 다시 쓰지 않아 소스보다 오래된 시각이 남을 수 있다. 이 경우 매번 다시 빌드하면 안 된다.
            DateTime old = DateTime.UtcNow.AddDays(-10);
            File.SetLastWriteTimeUtc(exe, old);
            RoomServerFreshness.WriteStamp(RoomServerEditorBuild.StampPath(repository), exe, RoomServerFreshness.Fingerprint(repository, Sdk));
            Assert.IsTrue(IsFresh());
            Assert.IsTrue(IsFresh(), "입력이 그대로면 반복 확인도 최신이다.");
        }

        [TestCase("server/Server/Program.cs")]
        [TestCase("server/Server/ElementalLegion.Server.csproj")]
        [TestCase("server/Shared.Build/ElementalLegion.Shared.csproj")]
        [TestCase("server/Directory.Build.props")]
        [TestCase("shared/Runtime/Sim/World.cs")]
        [TestCase("shared/Data/gamedata.json")]
        [TestCase("global.json")]
        public void ChangingAServerInputRequiresARebuild(string input)
        {
            Stamp();
            string path = Path.Combine(repository, input);
            File.AppendAllText(path, " ");
            Assert.IsFalse(IsFresh(), input);
        }

        [TestCase("NuGet.config")]
        [TestCase("server/NuGet.config")]
        [TestCase("Directory.Packages.props")]
        [TestCase("server/Directory.Packages.props")]
        [TestCase("Directory.Build.targets")]
        public void AddingAPackageOrBuildConfigurationRequiresARebuild(string input)
        {
            Stamp();
            Write(input, "<configuration />");
            Assert.IsFalse(IsFresh(), input);
        }

        [Test]
        public void ChangingTheBuildSdkRequiresARebuild()
        {
            string exe = Stamp();
            string stamp = RoomServerEditorBuild.StampPath(repository);
            Assert.IsTrue(RoomServerFreshness.IsFresh(stamp, exe, RoomServerFreshness.Fingerprint(repository, Sdk)));
            Assert.IsFalse(RoomServerFreshness.IsFresh(stamp, exe, RoomServerFreshness.Fingerprint(repository, "10.0.401")));
        }

        [Test]
        public void UnverifiableServerSkipsMigrationCandidacyButFailsRoomCreation()
        {
            // SDK 버전을 읽을 수 없으면 방 찾기 입장은 승계 후보에서만 빠지고, 방 만들기는 안내와 함께 실패한다.
            File.WriteAllText(Path.Combine(repository, "global.json"), "{\"sdk\":{\"version\":\"broken\"}}");
            Task<string> standby = RoomServerEditorBuild.Prepare(repository, false, null, false, null, CancellationToken.None);
            Assert.IsTrue(standby.IsCompleted);
            Assert.AreEqual(TaskStatus.RanToCompletion, standby.Status);
            Assert.IsNull(standby.Result);
            Task<string> create = RoomServerEditorBuild.Prepare(repository, false, null, true, null, CancellationToken.None);
            Assert.IsTrue(create.IsFaulted);
            Assert.IsInstanceOf<InvalidOperationException>(create.Exception.InnerException);
        }

        [Test]
        public void TouchingAnInputWithoutChangingItsSizeRequiresARebuild()
        {
            Stamp();
            File.SetLastWriteTimeUtc(Path.Combine(repository, "shared/Data/gamedata.json"), DateTime.UtcNow.AddMinutes(5));
            Assert.IsFalse(IsFresh());
        }

        [Test]
        public void AddingOrDeletingASourceRequiresARebuild()
        {
            Stamp();
            Write("shared/Runtime/Sim/Added.cs", "class Added {}");
            Assert.IsFalse(IsFresh());
            Stamp();
            File.Delete(Path.Combine(repository, "shared/Runtime/Sim/Added.cs"));
            Assert.IsFalse(IsFresh());
        }

        [Test]
        public void BuildOutputsMetaFilesAndUnrelatedProjectsDoNotTriggerARebuild()
        {
            Stamp();
            Write("server/Server/bin/Release/net10.0/ElementalLegion.Server.dll", "dll");
            Write("server/Server/obj/project.assets.json", "{}");
            Write("server/Shared.Build/obj/Release/cache", "x");
            File.AppendAllText(Path.Combine(repository, "shared/Runtime/Sim/World.cs.meta"), "changed");
            Write("shared/Runtime/Net/New.cs.meta", "guid: 2");
            Write("server/Tests/ExtraTests.cs", "class ExtraTests {}");
            Write("client/Assets/Script.cs", "class Script {}");
            Assert.IsTrue(IsFresh());
        }

        [Test]
        public void ReplacedExecutableOrCorruptStampIsNotFresh()
        {
            string exe = Stamp();
            File.SetLastWriteTimeUtc(exe, DateTime.UtcNow.AddMinutes(-3));
            Assert.IsFalse(IsFresh(), "다른 빌드가 실행 파일을 바꾸면 다시 확인한다.");
            Stamp();
            File.WriteAllText(RoomServerEditorBuild.StampPath(repository), "room-server-stamp-v1\nbroken");
            Assert.IsFalse(IsFresh());
        }

        [Test]
        public void CandidateOrderUsesOneExecutableForBuildAndLaunch()
        {
            const string explicitServer = @"D:\Servers\ElementalLegion.Server.exe";
            var relay = RoomServerEditorBuild.Resolve(repository, true, explicitServer);
            Assert.AreEqual(RoomServerEditorBuild.TargetKind.TestRelay, relay.Kind);
            Assert.AreEqual(RoomServerEditorBuild.TestRelayExecutable(repository), relay.Executable);

            var chosen = RoomServerEditorBuild.Resolve(repository, false, "  " + explicitServer + " ");
            Assert.AreEqual(RoomServerEditorBuild.TargetKind.Override, chosen.Kind);
            Assert.AreEqual(explicitServer, chosen.Executable);

            foreach (string unset in new[] { null, "", "   " })
            {
                var automatic = RoomServerEditorBuild.Resolve(repository, false, unset);
                Assert.AreEqual(RoomServerEditorBuild.TargetKind.AutoBuild, automatic.Kind);
                Assert.AreEqual(RoomServerEditorBuild.AutoBuildExecutable(repository), automatic.Executable);
            }
            // 자동 빌드 출력은 빌드 인수의 ArtifactsPath 아래이며 예전의 낡은 후보 경로가 아니다.
            string artifacts = RoomServerEditorBuild.ArtifactsPath(repository);
            StringAssert.StartsWith(artifacts, RoomServerEditorBuild.AutoBuildExecutable(repository));
            CollectionAssert.Contains(RoomServerEditorBuild.BuildArguments(repository, "sdk.dll").ToArray(), "-p:ArtifactsPath=" + artifacts);
            StringAssert.DoesNotContain(Path.Combine("server", "Server", "bin"), RoomServerEditorBuild.AutoBuildExecutable(repository));
            StringAssert.DoesNotContain(Path.Combine("client", "Temp"), RoomServerEditorBuild.AutoBuildExecutable(repository));
        }

        [Test]
        public void ExplicitAndRelayServersSkipBuildingAndMissingOnesFailOnlyForRoomCreation()
        {
            string explicitServer = Write("custom/ElementalLegion.Server.exe", "exe");
            Task<string> chosen = RoomServerEditorBuild.Prepare(repository, false, explicitServer, true, null, CancellationToken.None);
            Assert.IsTrue(chosen.IsCompleted, "지정한 서버는 빌드 없이 바로 돌려준다.");
            Assert.AreEqual(explicitServer, chosen.Result);

            string missing = Path.Combine(repository, "custom", "Missing.exe");
            Task<string> failed = RoomServerEditorBuild.Prepare(repository, false, missing, true, null, CancellationToken.None);
            Assert.IsTrue(failed.IsFaulted);
            Assert.IsInstanceOf<InvalidOperationException>(failed.Exception.InnerException);
            StringAssert.Contains(RoomServerEditorBuild.OverrideVariable, failed.Exception.InnerException.Message);
            Task<string> standby = RoomServerEditorBuild.Prepare(repository, false, missing, false, null, CancellationToken.None);
            Assert.IsTrue(standby.IsCompleted);
            Assert.IsNull(standby.Result, "승계 후보 준비는 실패 대신 후보에서 빠진다.");

            Task<string> relayMissing = RoomServerEditorBuild.Prepare(repository, true, null, true, null, CancellationToken.None);
            Assert.IsTrue(relayMissing.IsFaulted);
            string relay = Write(".artifacts/relay-test/build/bin/ElementalLegion.Server/release/ElementalLegion.Server.exe", "exe");
            Task<string> relayFound = RoomServerEditorBuild.Prepare(repository, true, null, true, null, CancellationToken.None);
            Assert.AreEqual(relay, relayFound.Result);
        }

        [Test]
        public void EditorRegistersTheRoomServerPreparerForRuntimeCode()
        {
            Assert.IsNotNull(LanRoomService.EditorServerPreparer, "[InitializeOnLoad]가 런타임의 방 만들기 흐름에 빌드 준비를 연결해야 한다.");
        }

        [TestCase(new[] { "10.0.302" }, "10.0.401", "10.0.302", true)]
        [TestCase(new[] { "10.0.302", "10.0.401", "10.0.403" }, "10.0.401", "10.0.403", false)]
        [TestCase(new[] { "10.0.400", "10.0.302" }, "10.0.401", "10.0.400", true)]
        [TestCase(new[] { "10.0.500", "9.0.300" }, "10.0.401", "10.0.500", true)]
        [TestCase(new[] { "10.0.401", "10.0.402-preview.1" }, "10.0.401", "10.0.401", false)]
        public void SdkSelectionFollowsGlobalJsonAndFallsBackToInstalledNet10(string[] installed, string pinned, string expected, bool fallback)
        {
            var selected = DotnetSdkLocator.SelectVersion(installed, pinned);
            Assert.IsTrue(selected.HasValue);
            Assert.AreEqual(expected, selected.Value.Version);
            Assert.AreEqual(fallback, selected.Value.Fallback);
        }

        [Test]
        public void SdkSelectionRejectsOtherMajorVersions()
        {
            Assert.IsNull(DotnetSdkLocator.SelectVersion(new[] { "9.0.300", "11.0.100" }, "10.0.401"));
            Assert.IsNull(DotnetSdkLocator.SelectVersion(new[] { "10.0.401" }, "not-a-version"));
            Assert.AreEqual("10.0.401", DotnetSdkLocator.ReadPinnedVersion(Path.Combine(repository, "global.json")));
        }

        [Test]
        public void BuildEnvironmentDropsUnityMsBuildOverrides()
        {
            var environment = new Dictionary<string, string>
            {
                ["MSBuildSDKsPath"] = "unity", ["MSBUILD_EXE_PATH"] = "unity", ["PATH"] = "keep"
            };
            RoomServerEditorBuild.PrepareEnvironment(environment);
            Assert.IsFalse(environment.ContainsKey("MSBuildSDKsPath"));
            Assert.IsFalse(environment.ContainsKey("MSBUILD_EXE_PATH"));
            Assert.AreEqual("keep", environment["PATH"]);
            Assert.AreEqual("1", environment["DOTNET_CLI_TELEMETRY_OPTOUT"]);
        }

        [Test]
        public void LockedOutputFailureExplainsHowToRecover()
        {
            StringAssert.Contains("사용 중", RoomServerEditorBuild.FailureMessage(new[] { "error MSB3027: Could not copy" }));
            StringAssert.Contains("빌드에 실패", RoomServerEditorBuild.FailureMessage(new[] { "error CS1002: ; expected" }));
        }

        [Test]
        public void AutomaticBuildIsExcludedFromPlayerBuilds()
        {
            Assert.AreEqual("ElementalLegion.Client.Editor", typeof(RoomServerEditorBuild).Assembly.GetName().Name);
            string asmdef = CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName("ElementalLegion.Client.Editor");
            var platforms = (JArray)JObject.Parse(File.ReadAllText(asmdef))["includePlatforms"];
            CollectionAssert.AreEqual(new[] { "Editor" }, platforms.Select(value => (string)value).ToArray());

            UnityEditor.Compilation.Assembly[] player = CompilationPipeline.GetAssemblies(AssembliesType.PlayerWithoutTestAssemblies);
            Assert.IsFalse(player.Any(assembly => assembly.name == "ElementalLegion.Client.Editor"), "Editor 빌드 도구가 Player에 들어가면 안 된다.");
            UnityEditor.Compilation.Assembly runtime = player.Single(assembly => assembly.name == "ElementalLegion.Client");
            // Player 컴파일에는 UNITY_EDITOR가 없으므로 LanRoomService의 Editor 준비 연결도 빠진다.
            CollectionAssert.DoesNotContain(runtime.defines, "UNITY_EDITOR");
            CollectionAssert.DoesNotContain(runtime.assemblyReferences.Select(reference => reference.name).ToArray(), "ElementalLegion.Client.Editor");
        }

        private string Stamp()
        {
            string exe = RoomServerEditorBuild.AutoBuildExecutable(repository);
            RoomServerFreshness.WriteStamp(RoomServerEditorBuild.StampPath(repository), exe, RoomServerFreshness.Fingerprint(repository, Sdk));
            return exe;
        }

        private bool IsFresh() => RoomServerFreshness.IsFresh(RoomServerEditorBuild.StampPath(repository),
            RoomServerEditorBuild.AutoBuildExecutable(repository), RoomServerFreshness.Fingerprint(repository, Sdk));

        private string Write(string relative, string content)
        {
            string path = Path.Combine(repository, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, content);
            return path;
        }
    }
}
