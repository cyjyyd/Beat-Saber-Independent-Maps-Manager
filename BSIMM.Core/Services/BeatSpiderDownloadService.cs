using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BeatSaberIndependentMapsManager.BeatSpiderSharp;
using BeatSpiderSharp.Core;
using BeatSpiderSharp.Models;
using BeatSpiderSharp.Models.BeatSaver;
using BeatSpiderSharp.Models.Preset;

namespace BeatSaberIndependentMapsManager.Services
{
    internal sealed class OutdatedLocalMap
    {
        public string Key { get; init; }
        public SongMap Song { get; init; }
        public string LocalHash { get; init; }
        public string OfficialHash { get; init; }
    }

    internal sealed class BeatSpiderDownloadService
    {
        public const string CdnBase = "https://r2cdn.beatsaver.com/";

        public static string CdnUrl(string hash) => CdnBase + hash.ToLowerInvariant() + ".zip";

        public async Task<IReadOnlyCollection<BeatSpiderSong>> DownloadAsync(
            IEnumerable<BeatSaverMap> maps,
            string destDir,
            bool skipExisting,
            string folderTemplate,
            CancellationToken ct = default)
        {
            Directory.CreateDirectory(destDir);
            var songs = maps.Select(ToDownloadSong).Where(s => s != null).ToArray();
            if (songs.Length == 0)
                return Array.Empty<BeatSpiderSong>();

            using var downloader = new SongDownloader(new SongDownloadConfig
            {
                DownloadSongs = true,
                DownloadPath = destDir,
                FolderNameTemplate = string.IsNullOrWhiteSpace(folderTemplate)
                    ? $"{Templates.BSR} ({Templates.SONG_NAME} - {Templates.MAPPER})"
                    : folderTemplate,
                SkipExisting = skipExisting,
                ExistingSongPaths = skipExisting ? new List<string> { destDir } : new List<string>()
            });
            return await downloader.DownloadSongs(songs, ct);
        }

        public async Task<List<OutdatedLocalMap>> FindOutdatedAsync(
            Dictionary<string, SongMap> packSongs,
            Func<string, string> officialHashLookup,
            IProgress<int> progress = null,
            CancellationToken ct = default)
        {
            var result = new List<OutdatedLocalMap>();
            if (packSongs == null || packSongs.Count == 0 || officialHashLookup == null)
                return result;

            int processed = 0;
            int total = packSongs.Count;
            int maxConcurrency = Math.Max(2, Environment.ProcessorCount);
            using var semaphore = new SemaphoreSlim(maxConcurrency);
            var bag = new System.Collections.Concurrent.ConcurrentBag<OutdatedLocalMap>();

            var tasks = packSongs.Select(async kvp =>
            {
                await semaphore.WaitAsync(ct);
                try
                {
                    ct.ThrowIfCancellationRequested();
                    string official = officialHashLookup(kvp.Key);
                    if (string.IsNullOrEmpty(official))
                        return;
                    string local = await HashCacheService.ComputeSongHashAsync(kvp.Value);
                    if (string.IsNullOrEmpty(local))
                        return;
                    if (!string.Equals(local, official, StringComparison.OrdinalIgnoreCase))
                    {
                        bag.Add(new OutdatedLocalMap
                        {
                            Key = kvp.Key,
                            Song = kvp.Value,
                            LocalHash = local,
                            OfficialHash = official
                        });
                    }
                }
                finally
                {
                    semaphore.Release();
                    int p = Interlocked.Increment(ref processed);
                    progress?.Report(p * 100 / total);
                }
            });

            await Task.WhenAll(tasks);
            result.AddRange(bag);
            return result;
        }

        public int ReplaceUpdatedFolders(
            IReadOnlyList<OutdatedLocalMap> outdated,
            IReadOnlyCollection<BeatSpiderSong> failed,
            string downloadDir)
        {
            var failedBsr = new HashSet<string>(
                failed.Select(s => s.Bsr), StringComparer.OrdinalIgnoreCase);
            int updated = 0;
            foreach (var item in outdated)
            {
                string bsr = BsrHashIndex.NormalizeBsr(item.Key);
                if (string.IsNullOrEmpty(bsr) || failedBsr.Contains(bsr))
                    continue;
                string downloaded = Path.Combine(downloadDir, bsr);
                if (!Directory.Exists(downloaded) || string.IsNullOrEmpty(item.Song.songFolder))
                    continue;
                if (ReplaceDirectory(downloaded, item.Song.songFolder))
                    updated++;
            }
            return updated;
        }

        public static BeatSpiderSong ToDownloadSong(BeatSaverMap map)
        {
            if (map == null) return null;
            try
            {
                if (map.Versions != null && map.Versions.Count > 0
                    && string.IsNullOrEmpty(map.Versions[0].DownloadURL)
                    && !string.IsNullOrEmpty(map.Versions[0].Hash))
                {
                    map.Versions[0].DownloadURL = CdnUrl(map.Versions[0].Hash);
                }
                return map.ToBeatSpiderSong();
            }
            catch
            {
                return FromMinimal(map.Id, map.GetHash(), map.Name, map.Metadata?.LevelAuthorName, map.GetDownloadUrl());
            }
        }

        public static BeatSpiderSong FromMinimal(string bsr, string hash, string name, string mapper, string downloadUrl)
        {
            if (string.IsNullOrWhiteSpace(bsr) || string.IsNullOrWhiteSpace(hash))
                return null;
            if (string.IsNullOrEmpty(downloadUrl))
                downloadUrl = CdnUrl(hash);
            try
            {
                return BeatSpiderSong.FromBeatSaverSong(new Song
                {
                    Id = bsr,
                    Name = name,
                    Metadata = new Metadata
                    {
                        SongName = name,
                        LevelAuthorName = mapper
                    },
                    Versions = new List<SongVersion>
                    {
                        new SongVersion { Hash = hash, DownloadURL = downloadUrl }
                    }
                });
            }
            catch
            {
                return null;
            }
        }

        private static bool ReplaceDirectory(string source, string dest)
        {
            string bak = dest.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + ".bsimm-old";
            try
            {
                if (Directory.Exists(bak))
                    Directory.Delete(bak, true);
                if (Directory.Exists(dest))
                    Directory.Move(dest, bak);
                Directory.Move(source, dest);
                if (Directory.Exists(bak))
                    Directory.Delete(bak, true);
                return true;
            }
            catch
            {
                try
                {
                    if (!Directory.Exists(dest) && Directory.Exists(bak))
                        Directory.Move(bak, dest);
                }
                catch { }
                return false;
            }
        }
    }
}
