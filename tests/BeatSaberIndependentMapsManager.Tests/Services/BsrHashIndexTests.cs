using System;
using System.IO;
using System.Threading.Tasks;
using BeatSaberIndependentMapsManager;
using BeatSaberIndependentMapsManager.Services;
using Xunit;

namespace BeatSaberIndependentMapsManager.Tests.Services
{
    public class BsrHashIndexTests : IDisposable
    {
        private const string HashA = "1234567890abcdef1234567890abcdef12345678";
        private const string HashB = "abcdef1234567890abcdef1234567890abcdef12";
        private const string HashOld = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        private const string HashNew = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

        private readonly string _dir;
        private readonly string _cachePath;

        public BsrHashIndexTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "bsimm-id2hash-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _cachePath = Path.Combine(_dir, "cache.json");
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_dir))
                    Directory.Delete(_dir, true);
            }
            catch { }
        }

        [Fact]
        public void Build_ExtractsIdAndFirstVersionHash()
        {
            WriteCache(
                Song("25f", HashA),
                Song("1abc2", HashB, extraVersionHash: HashOld));

            var index = BsrHashIndex.Build(_cachePath);

            Assert.Equal(2, index.Count);
            Assert.True(index.TryGet("25f", out var a));
            Assert.Equal(HashA, a);
            Assert.True(index.TryGet("1abc2", out var b));
            Assert.Equal(HashB, b);
            Assert.True(File.Exists(BsrHashIndex.GetSidecarPath(_cachePath)));
        }

        [Fact]
        public void TryGet_NormalizesCaseAndDuplicateSuffix()
        {
            WriteCache(Song("25f", HashA));
            var index = BsrHashIndex.Build(_cachePath);

            Assert.True(index.TryGet("25F", out var upper));
            Assert.Equal(HashA, upper);
            Assert.True(index.TryGet("25f[1]", out var dup));
            Assert.Equal(HashA, dup);
        }

        [Fact]
        public void Build_PrefersFirstVersionHash()
        {
            WriteCache(Song("25f", HashNew, extraVersionHash: HashOld));
            var index = BsrHashIndex.Build(_cachePath);

            Assert.True(index.TryGet("25f", out var hash));
            Assert.Equal(HashNew, hash);
        }

        [Fact]
        public void Build_SkipsMapsWithoutHash()
        {
            File.WriteAllText(_cachePath,
                "{\"docs\":[{\"id\":\"nohash\",\"name\":\"x\",\"versions\":[]},{\"id\":\"ok\",\"versions\":[{\"hash\":\"" + HashA + "\"}]}],\"date\":123}");

            var index = BsrHashIndex.Build(_cachePath);

            Assert.Equal(1, index.Count);
            Assert.False(index.TryGet("nohash", out _));
            Assert.True(index.TryGet("ok", out var hash));
            Assert.Equal(HashA, hash);
            Assert.Equal(123, index.CacheDate);
        }

        [Fact]
        public void TryLoad_ReturnsNullWhenSidecarStale()
        {
            WriteCache(Song("25f", HashA));
            BsrHashIndex.Build(_cachePath);

            File.WriteAllText(_cachePath, "{\"docs\":[{\"id\":\"25f\",\"versions\":[{\"hash\":\"" + HashB + "\"}]}],\"date\":1}");

            Assert.Null(BsrHashIndex.TryLoad(_cachePath));

            var rebuilt = BsrHashIndex.LoadOrBuild(_cachePath);
            Assert.True(rebuilt.TryGet("25f", out var hash));
            Assert.Equal(HashB, hash);
        }

        [Fact]
        public void TryLoad_ReadsSidecarWithoutRescanningJson()
        {
            WriteCache(Song("25f", HashA));
            BsrHashIndex.Build(_cachePath);

            var loaded = BsrHashIndex.TryLoad(_cachePath);
            Assert.NotNull(loaded);
            Assert.True(loaded.TryGet("25f", out var hash));
            Assert.Equal(HashA, hash);
            Assert.True(loaded.IsValidFor(_cachePath));
        }

        [Fact]
        public void LocalCacheManager_TryGetOfficialHash_UsesIndex()
        {
            WriteCache(Song("25f", HashA));
            using var manager = new LocalCacheManager(_cachePath);

            Assert.True(manager.TryGetOfficialHash("25F[2]", out var hash));
            Assert.Equal(HashA, hash);
            Assert.Equal(1, manager.OfficialHashCount);
        }

        [Fact]
        public void DeleteCache_RemovesSidecar()
        {
            WriteCache(Song("25f", HashA));
            using var manager = new LocalCacheManager(_cachePath);
            Assert.True(manager.TryGetOfficialHash("25f", out _));
            Assert.True(File.Exists(BsrHashIndex.GetSidecarPath(_cachePath)));

            manager.DeleteCache();

            Assert.False(File.Exists(_cachePath));
            Assert.False(File.Exists(BsrHashIndex.GetSidecarPath(_cachePath)));
            Assert.False(manager.TryGetOfficialHash("25f", out _));
        }

        [Fact]
        public async Task GetOrComputeHashAsync_PrefersOfficialHashOverLocalFiles()
        {
            WriteCache(Song("25f", HashA));
            using var manager = new LocalCacheManager(_cachePath);
            var hashCache = new HashCacheService(
                key => manager.TryGetOfficialHash(key, out var hash) ? hash : null);

            string songDir = Path.Combine(_dir, "25f song");
            Directory.CreateDirectory(songDir);
            File.WriteAllText(Path.Combine(songDir, "Info.dat"), "local-old-version");
            var song = new SongMap
            {
                songFolder = songDir,
                _songFilename = "song.ogg",
                _coverImageFilename = "cover.jpg",
                _difficultyBeatmapSets = new Newtonsoft.Json.Linq.JArray()
            };

            string result = await hashCache.GetOrComputeHashAsync("25f", song);
            Assert.Equal(HashA, result);
            Assert.False(hashCache.SongsHash != null && hashCache.SongsHash.ContainsKey("25f"));
        }

        [Fact]
        public void GetMapsByIds_ReturnsMatchingMaps()
        {
            WriteCache(Song("25f", HashA), Song("1abc2", HashB));
            using var manager = new LocalCacheManager(_cachePath);

            var found = manager.GetMapsByIds(new[] { "25F", "missing" });
            var map = Assert.Single(found);
            Assert.Equal("25f", map.Key);
            Assert.Equal(HashA, map.Value.GetHash());
        }

        [Fact]
        public async Task FindOutdatedAsync_DetectsLocalHashMismatch()
        {
            WriteCache(Song("25f", HashA));
            using var manager = new LocalCacheManager(_cachePath);
            string songDir = Path.Combine(_dir, "25f song");
            Directory.CreateDirectory(songDir);
            File.WriteAllText(Path.Combine(songDir, "Info.dat"), "local-old-version");
            var pack = new System.Collections.Generic.Dictionary<string, SongMap>
            {
                ["25f"] = new SongMap
                {
                    songFolder = songDir,
                    _difficultyBeatmapSets = new Newtonsoft.Json.Linq.JArray()
                }
            };

            var dl = new BeatSpiderDownloadService();
            var outdated = await dl.FindOutdatedAsync(pack,
                key => manager.TryGetOfficialHash(key, out var hash) ? hash : null);

            var item = Assert.Single(outdated);
            Assert.Equal("25f", item.Key);
            Assert.Equal(HashA, item.OfficialHash);
            Assert.NotEqual(HashA, item.LocalHash);
        }

        private void WriteCache(params string[] songs)
        {
            File.WriteAllText(_cachePath,
                "{\"docs\":[" + string.Join(",", songs) + "],\"date\":1700000000}");
        }

        private static string Song(string id, string hash, string? extraVersionHash = null)
        {
            string extra = extraVersionHash == null
                ? ""
                : ",{\"hash\":\"" + extraVersionHash + "\"}";
            return "{\"id\":\"" + id + "\",\"name\":\"" + id + "\"," +
                   "\"metadata\":{\"bpm\":120.0,\"songName\":\"" + id + "\"}," +
                   "\"versions\":[{\"hash\":\"" + hash + "\",\"diffs\":[]}" + extra + "]}";
        }
    }
}
