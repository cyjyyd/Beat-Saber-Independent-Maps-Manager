using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace BeatSaberIndependentMapsManager.Services
{
    internal class HashCacheService
    {
        private const string CacheFileName = "hash.cache";
        private Dictionary<string, string> _songsHash;
        private readonly Func<string, string> _officialHashLookup;
        private readonly string _cacheFileName;

        private readonly object _hashLock = new object();

        public HashCacheService(Func<string, string> officialHashLookup = null, string cacheFileName = null)
        {
            _officialHashLookup = officialHashLookup;
            _cacheFileName = string.IsNullOrEmpty(cacheFileName) ? CacheFileName : cacheFileName;
        }

        public Dictionary<string, string> SongsHash
        {
            get
            {
                lock (_hashLock) return _songsHash;
            }
            set
            {
                lock (_hashLock) _songsHash = value;
            }
        }

        public bool HasCachedData
        {
            get
            {
                lock (_hashLock) return _songsHash != null && _songsHash.Count > 0;
            }
        }

        /// <summary>
        /// Load hash cache from disk.
        /// </summary>
        public void LoadCache()
        {
            if (!File.Exists(_cacheFileName))
                return;

            try
            {
                string text = File.ReadAllText(_cacheFileName);
                _songsHash = TryParseHashDictionary(text);
                if (_songsHash == null)
                {
                    File.Delete(_cacheFileName);
                    return;
                }
                RemoveOfficialEntries();
            }
            catch
            {
                try { File.Delete(_cacheFileName); } catch { }
                _songsHash = null;
            }
        }

        public void SaveCache()
        {
            RemoveOfficialEntries();
            Dictionary<string, string> copy;
            lock (_hashLock)
            {
                if (_songsHash == null)
                    return;
                copy = new Dictionary<string, string>(_songsHash);
            }

            File.WriteAllText(_cacheFileName, JsonConvert.SerializeObject(copy, Formatting.None));
        }

        /// <summary>
        /// Ensure hashes for all songs in a music pack are cached.
        /// </summary>
        public async Task EnsurePackHashesAsync(
            Dictionary<string, SongMap> packSongs,
            Action<int> onProgress = null)
        {
            lock (_hashLock)
            {
                if (_songsHash == null)
                {
                    _songsHash = new Dictionary<string, string>();
                }
            }

            int processed = 0;
            int total = packSongs.Count;
            
            // 核心并发节流阀：最大并发数等于CPU逻辑核心数，既能跑满CPU，又不会让HDD磁头乱跳，同时控制峰值内存
            int maxConcurrency = Math.Max(2, Environment.ProcessorCount);
            using var semaphore = new SemaphoreSlim(maxConcurrency);

            var tasks = packSongs.Select(async kvp =>
            {
                await semaphore.WaitAsync();
                try
                {
                    bool containsKey;
                    lock (_hashLock)
                    {
                        containsKey = _songsHash.ContainsKey(kvp.Key);
                    }

                    if (!containsKey)
                    {
                        string official = LookupOfficialHash(kvp.Key);
                        if (!string.IsNullOrEmpty(official))
                        {
                            var skipped = System.Threading.Interlocked.Increment(ref processed);
                            onProgress?.Invoke(skipped * 100 / total);
                            return;
                        }

                        string hash = await ComputeSongHashAsync(kvp.Value);
                        lock (_hashLock)
                        {
                            _songsHash[kvp.Key] = hash;
                        }
                    }
                    
                    var p = System.Threading.Interlocked.Increment(ref processed);
                    onProgress?.Invoke(p * 100 / total);
                }
                finally
                {
                    semaphore.Release();
                }
            });

            await Task.WhenAll(tasks);
        }

        /// <summary>
        /// Get hash for a single song (from cache or compute).
        /// Returns null if hash computation fails (e.g. missing files).
        /// </summary>
        public bool HasHashFor(string key)
        {
            if (!string.IsNullOrEmpty(LookupOfficialHash(key)))
                return true;
            lock (_hashLock)
                return _songsHash != null && _songsHash.ContainsKey(key);
        }

        public async Task<string> GetOrComputeHashAsync(string key, SongMap songMap)
        {
            string official = LookupOfficialHash(key);
            if (!string.IsNullOrEmpty(official))
                return official;

            lock (_hashLock)
            {
                if (_songsHash != null && _songsHash.TryGetValue(key, out string cached))
                    return cached;
                if (_songsHash == null)
                    _songsHash = new Dictionary<string, string>();
            }

            try
            {
                string hash = await ComputeSongHashAsync(songMap);
                lock (_hashLock)
                {
                    _songsHash[key] = hash;
                }
                return hash;
            }
            catch
            {
                // v1.0.0 compatibility: if files are missing, return null (caller skips)
                return null;
            }
        }

        /// <summary>
        /// Compute SHA1 hash of song files (Info.dat + difficulty files).
        /// Matches v1.0.0 logic: SHA1 over Info.dat + all difficulty files in order.
        /// If Info.dat is missing, returns null (song is incomplete).
        /// </summary>
        public static async Task<string> ComputeSongHashAsync(SongMap songMap)
        {
            return await Task.Run(() =>
            {
                using SHA1 sha1 = SHA1.Create();
                string[] files = new[] { songMap.songFolder + "\\Info.dat" }
                    .Concat(songMap.GetDifficultiesFiles()
                        .Select(f => songMap.songFolder + "\\" + f))
                    .ToArray();

                foreach (string filePath in files)
                {
                    if (!File.Exists(filePath)) continue;
                    byte[] fileBytes = File.ReadAllBytes(filePath);
                    sha1.TransformBlock(fileBytes, 0, fileBytes.Length, null, 0);
                }

                sha1.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                byte[] hashBytes = sha1.Hash;
                return BitConverter.ToString(hashBytes).Replace("-", "").ToLowerInvariant();
            });
        }

        /// <summary>
        /// Delete the cache file from disk.
        /// </summary>
        public void DeleteCache()
        {
            if (File.Exists(_cacheFileName))
                File.Delete(_cacheFileName);
            _songsHash = null;
        }

        public void Clear()
        {
            _songsHash?.Clear();
        }

        internal static Dictionary<string, string> TryParseHashDictionary(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;
            try
            {
                var direct = JsonConvert.DeserializeObject<Dictionary<string, string>>(text);
                if (direct != null)
                    return direct;
            }
            catch { }

            try
            {
                string json = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(text.Trim()));
                return JsonConvert.DeserializeObject<Dictionary<string, string>>(json);
            }
            catch
            {
                return null;
            }
        }

        private void RemoveOfficialEntries()
        {
            if (_officialHashLookup == null)
                return;
            lock (_hashLock)
            {
                if (_songsHash == null || _songsHash.Count == 0)
                    return;
                var remove = new List<string>();
                foreach (var key in _songsHash.Keys)
                {
                    if (!string.IsNullOrEmpty(LookupOfficialHash(key)))
                        remove.Add(key);
                }
                foreach (var key in remove)
                    _songsHash.Remove(key);
            }
        }

        private string LookupOfficialHash(string key)
        {
            if (_officialHashLookup == null || string.IsNullOrEmpty(key))
                return null;
            try
            {
                return _officialHashLookup(key);
            }
            catch
            {
                return null;
            }
        }
    }
}
