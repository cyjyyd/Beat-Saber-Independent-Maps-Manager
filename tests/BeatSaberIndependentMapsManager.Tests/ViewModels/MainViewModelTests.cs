using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using BeatSaberIndependentMapsManager.Services;
using BeatSaberIndependentMapsManager.ViewModels;
using BeatSaberIndependentMapsManager.Abstractions;

namespace BeatSaberIndependentMapsManager.Tests.Services
{
    public class DummyMainView : IMainView
    {
        private readonly object _runLock = new();
        public bool IsDisposed => false;
        public void InvokeLog(string message) { }
        public void Log(string message) { }
        public void UpdateProgress(int progress) { }
        public void UpdateStatus(string action, string status, int progress) { }
        public void RunOnUIThread(Action action)
        {
            lock (_runLock) { action(); }
        }
    }

    internal class FakeInstanceProvider : IGameInstanceProvider
    {
        public Dictionary<string, string> BSInstancePath { get; } = new();
        public Dictionary<string, bool[]> InstanceSongCoreReady { get; } = new();
    }

    public class MainPresenterTests
    {
        [Fact]
        public async Task ApplyScanResult_ConcurrentAccess_DoesNotThrowException()
        {
            var config = new Config();
            var viewModel = new MainViewModel(new DummyMainView(), config);

            var tasks = new List<Task>();

            // Simulate concurrent scan results applying to the same viewModel state
            for (int i = 0; i < 50; i++)
            {
                int index = i;
                tasks.Add(Task.Run(() =>
                {
                    var result = new SongScanResult
                    {
                        ResultType = ScanResultType.MusicPack,
                        MusicPackName = "Pack" + (index % 5), // Will cause duplicate names and internal collisions
                        MusicPackPath = "C:\\test\\pack" + index,
                        PackSongs = new Dictionary<string, SongMap>
                        {
                            { "A" + index, new SongMap() },
                            { "B" + index, new SongMap() }
                        }
                    };

                    viewModel.ApplyScanResult(result);
                }));

                tasks.Add(Task.Run(() =>
                {
                    var result = new SongScanResult
                    {
                        ResultType = ScanResultType.DelicatedSong,
                        DelicatedSong = new ParsedSongResult { bsr = "C" + index, song = new SongMap() }
                    };

                    viewModel.ApplyScanResult(result);
                }));
            }

            var exception = await Record.ExceptionAsync(async () => await Task.WhenAll(tasks));

            Assert.Null(exception); // Must not throw ArgumentException from Dictionary concurrent operations
            Assert.NotEmpty(viewModel.MusicPackInfo);
            Assert.NotEmpty(viewModel.DelicatedSongList);
        }

        private static readonly string[] ReadyFlags = { "true", "true", "true", "true", "false" };
        private static readonly string[] NotInstalledFlags = { "false", "false", "false", "false", "true" };
        private static readonly string[] PendingLaunchFlags = { "false", "false", "false", "false", "false" };

        private static string CreateInstanceFolder(string root, string name, bool createSongCoreDir)
        {
            string path = Path.Combine(root, name);
            if (createSongCoreDir)
                Directory.CreateDirectory(Path.Combine(path, "UserData", "SongCore"));
            else
                Directory.CreateDirectory(path);
            return path;
        }

        private static string SanitizeKey(string key) =>
            key.Replace('.', '_').Replace('[', '_').Replace(']', '_');

        private static (MainViewModel vm, FakeInstanceProvider provider, string root) CreateViewModelWithInstances(
            params (string key, bool ready, bool createSongCoreDir)[] instances)
        {
            string root = Path.Combine(Path.GetTempPath(), "bsimm_sync_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);

            var provider = new FakeInstanceProvider();
            foreach (var (key, ready, createSongCoreDir) in instances)
            {
                provider.BSInstancePath[key] = CreateInstanceFolder(root, SanitizeKey(key), createSongCoreDir);
                provider.InstanceSongCoreReady[key] = Array.ConvertAll(
                    ready ? ReadyFlags : NotInstalledFlags, bool.Parse);
            }

            var vm = new MainViewModel(new DummyMainView(), new Config(), provider);
            vm.MusicPackInfo["TestPack"] = new Dictionary<string, SongMap> { ["song1"] = new SongMap { _songName = "Song" } };
            vm.MusicPackPath["TestPack"] = Path.Combine(root, "packs", "TestPack");
            return (vm, provider, root);
        }

        [Fact]
        public void SaveSongCoreFolders_WithTargetSelection_WritesOnlySelectedInstances()
        {
            var (vm, _, root) = CreateViewModelWithInstances(
                ("1.40.8", true, true),
                ("1.39.1", true, true));

            var results = vm.SaveSongCoreFolders(new[] { "1.39.1" });

            Assert.Single(results);
            Assert.Equal("1.39.1", results[0].InstanceKey);
            Assert.True(results[0].Success);
            Assert.True(File.Exists(Path.Combine(providerPath(root, "1_39_1"), "UserData", "SongCore", "folders.xml")));
            Assert.False(File.Exists(Path.Combine(providerPath(root, "1_40_8"), "UserData", "SongCore", "folders.xml")));

            Directory.Delete(root, true);
        }
        [Fact]
        public void SaveSongCoreFolders_NullTargets_WritesAllReadyAndSkipsUnready()
        {
            var (vm, _, root) = CreateViewModelWithInstances(
                ("1.40.8", true, true),
                ("1.39.1", false, true));

            var results = vm.SaveSongCoreFolders(null);

            Assert.Equal(2, results.Count);
            Assert.True(results.Single(r => r.InstanceKey == "1.40.8").Success);
            Assert.True(File.Exists(Path.Combine(providerPath(root, "1_40_8"), "UserData", "SongCore", "folders.xml")));

            var skipped = results.Single(r => r.InstanceKey == "1.39.1");
            Assert.False(skipped.Success);
            Assert.Equal(InstanceSyncStatus.SongCoreNotInstalled, skipped.Status);
            Assert.False(File.Exists(Path.Combine(providerPath(root, "1_39_1"), "UserData", "SongCore", "folders.xml")));

            Directory.Delete(root, true);
        }

        [Fact]
        public void SaveSongCoreFolders_PendingModLaunch_ReportsGameNotLaunched()
        {
            string root = Path.Combine(Path.GetTempPath(), "bsimm_sync_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);

            var provider = new FakeInstanceProvider();
            provider.BSInstancePath["1.38.0"] = CreateInstanceFolder(root, "1_38_0", false);
            provider.InstanceSongCoreReady["1.38.0"] = Array.ConvertAll(PendingLaunchFlags, bool.Parse);

            var vm = new MainViewModel(new DummyMainView(), new Config(), provider);
            vm.MusicPackInfo["TestPack"] = new Dictionary<string, SongMap> { ["song1"] = new SongMap() };
            vm.MusicPackPath["TestPack"] = Path.Combine(root, "packs", "TestPack");

            var results = vm.SaveSongCoreFolders(null);

            var result = Assert.Single(results);
            Assert.Equal(InstanceSyncStatus.GameNotLaunchedAfterModInstall, result.Status);
            Assert.False(File.Exists(Path.Combine(provider.BSInstancePath["1.38.0"], "UserData", "SongCore", "folders.xml")));

            Directory.Delete(root, true);
        }

        [Fact]
        public void SaveSongCoreFolders_MissingSongCoreDirectory_ReportsMissingFolder()
        {
            var (vm, provider, root) = CreateViewModelWithInstances(
                ("1.40.8[2]", true, false));

            var results = vm.SaveSongCoreFolders(null);

            var result = Assert.Single(results);
            Assert.Equal(InstanceSyncStatus.MissingSongCoreFolder, result.Status);
            Assert.False(File.Exists(Path.Combine(provider.BSInstancePath["1.40.8[2]"], "UserData", "SongCore", "folders.xml")));

            Directory.Delete(root, true);
        }

        [Fact]
        public void GetGameInstances_ReturnsAllDetectedInstancesWithReadiness()
        {
            var (vm, provider, root) = CreateViewModelWithInstances(
                ("1.40.8", true, true),
                ("1.39.1", false, true));

            var instances = vm.GetGameInstances();

            Assert.Equal(2, instances.Count);
            var ready = instances.Single(i => i.Key == "1.40.8");
            Assert.True(ready.SongCoreReady);
            Assert.Equal("就绪", ready.ReadyLabel);
            Assert.Equal(provider.BSInstancePath["1.40.8"], ready.GamePath);
            var unready = instances.Single(i => i.Key == "1.39.1");
            Assert.False(unready.SongCoreReady);
            Assert.Equal("未装SongCore", unready.ReadyLabel);

            Directory.Delete(root, true);
        }

        private static string providerPath(string root, string name) => Path.Combine(root, name);

        [Fact]
        public void Config_SyncTargetSettings_RoundTrip()
        {
            var config = new Config();
            config.RememberSyncTargets = true;
            config.SyncTargetVersions = "1.40.8,1.39.1";
            config.configUpdate();

            var reloaded = new Config();
            Assert.True(reloaded.RememberSyncTargets);
            Assert.Equal("1.40.8,1.39.1", reloaded.SyncTargetVersions);

            // Restore defaults so other tests / runs are unaffected
            reloaded.RememberSyncTargets = false;
            reloaded.SyncTargetVersions = "";
            reloaded.configUpdate();
        }
    }
}

