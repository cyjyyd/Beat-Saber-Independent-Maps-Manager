using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace BeatSaberIndependentMapsManager
{
    internal sealed class BsrHashIndex
    {
        internal const string SidecarExtension = ".id2hash";
        private static readonly byte[] Magic = { (byte)'B', (byte)'2', (byte)'H', (byte)'1' };
        private const byte FormatVersion = 1;

        private readonly Dictionary<string, string> _map;
        private readonly long _cacheLength;
        private readonly long _cacheTicks;

        public int Count => _map.Count;
        public long CacheDate { get; }

        private BsrHashIndex(Dictionary<string, string> map, long cacheLength, long cacheTicks, long cacheDate)
        {
            _map = map;
            _cacheLength = cacheLength;
            _cacheTicks = cacheTicks;
            CacheDate = cacheDate;
        }

        internal static string GetSidecarPath(string cachePath) => cachePath + SidecarExtension;

        internal static string NormalizeBsr(string key)
        {
            if (string.IsNullOrEmpty(key)) return key;
            int bracket = key.IndexOf('[');
            if (bracket > 0)
                key = key.Substring(0, bracket);
            return key.ToLowerInvariant();
        }

        public bool TryGet(string bsr, out string hash)
        {
            hash = null;
            if (_map == null || string.IsNullOrEmpty(bsr)) return false;
            return _map.TryGetValue(NormalizeBsr(bsr), out hash);
        }

        public bool IsValidFor(string cachePath)
        {
            if (string.IsNullOrEmpty(cachePath) || !File.Exists(cachePath) || _map == null)
                return false;
            var fi = new FileInfo(cachePath);
            return fi.Length == _cacheLength && fi.LastWriteTimeUtc.Ticks == _cacheTicks;
        }

        public static BsrHashIndex TryLoad(string cachePath)
        {
            if (string.IsNullOrEmpty(cachePath) || !File.Exists(cachePath))
                return null;

            string sidecarPath = GetSidecarPath(cachePath);
            if (!File.Exists(sidecarPath))
                return null;

            var cacheInfo = new FileInfo(cachePath);
            try
            {
                using var fs = new FileStream(sidecarPath, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, FileOptions.SequentialScan);
                using var reader = new BinaryReader(fs, Encoding.UTF8, leaveOpen: false);

                var magic = reader.ReadBytes(4);
                if (magic.Length != 4 || magic[0] != Magic[0] || magic[1] != Magic[1] || magic[2] != Magic[2] || magic[3] != Magic[3])
                    return null;
                if (reader.ReadByte() != FormatVersion)
                    return null;

                long cacheLength = reader.ReadInt64();
                long cacheTicks = reader.ReadInt64();
                long cacheDate = reader.ReadInt64();
                if (cacheInfo.Length != cacheLength || cacheInfo.LastWriteTimeUtc.Ticks != cacheTicks)
                    return null;

                int count = reader.ReadInt32();
                if (count < 0)
                    return null;

                var map = new Dictionary<string, string>(count, StringComparer.Ordinal);
                Span<byte> hashBuf = stackalloc byte[20];
                for (int i = 0; i < count; i++)
                {
                    int idLen = reader.ReadByte();
                    if (idLen <= 0)
                        return null;
                    var id = Encoding.UTF8.GetString(reader.ReadBytes(idLen));
                    if (reader.Read(hashBuf) != 20)
                        return null;
                    map[id] = Convert.ToHexStringLower(hashBuf);
                }

                return new BsrHashIndex(map, cacheLength, cacheTicks, cacheDate);
            }
            catch
            {
                return null;
            }
        }

        public static BsrHashIndex LoadOrBuild(string cachePath)
        {
            return TryLoad(cachePath) ?? Build(cachePath);
        }

        public static BsrHashIndex Build(string cachePath)
        {
            if (string.IsNullOrEmpty(cachePath) || !File.Exists(cachePath))
                return new BsrHashIndex(new Dictionary<string, string>(StringComparer.Ordinal), 0, 0, 0);

            var cacheInfo = new FileInfo(cachePath);
            var extracted = Extract(cachePath);
            var index = new BsrHashIndex(extracted.Map, cacheInfo.Length, cacheInfo.LastWriteTimeUtc.Ticks, extracted.Date);
            index.WriteSidecar(GetSidecarPath(cachePath));
            return index;
        }

        public static void DeleteSidecar(string cachePath)
        {
            if (string.IsNullOrEmpty(cachePath)) return;
            string sidecarPath = GetSidecarPath(cachePath);
            try
            {
                if (File.Exists(sidecarPath))
                    File.Delete(sidecarPath);
            }
            catch { }

            string tmp = sidecarPath + ".tmp";
            try
            {
                if (File.Exists(tmp))
                    File.Delete(tmp);
            }
            catch { }
        }

        private void WriteSidecar(string sidecarPath)
        {
            string tmp = sidecarPath + ".tmp";
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, FileOptions.SequentialScan))
            using (var writer = new BinaryWriter(fs, Encoding.UTF8, leaveOpen: false))
            {
                writer.Write(Magic);
                writer.Write(FormatVersion);
                writer.Write(_cacheLength);
                writer.Write(_cacheTicks);
                writer.Write(CacheDate);
                writer.Write(_map.Count);
                foreach (var kvp in _map)
                {
                    var idBytes = Encoding.UTF8.GetBytes(kvp.Key);
                    if (idBytes.Length == 0 || idBytes.Length > 255) continue;
                    byte[] hashBytes;
                    try
                    {
                        hashBytes = Convert.FromHexString(kvp.Value);
                    }
                    catch
                    {
                        continue;
                    }
                    if (hashBytes.Length != 20) continue;
                    writer.Write((byte)idBytes.Length);
                    writer.Write(idBytes);
                    writer.Write(hashBytes);
                }
            }

            if (File.Exists(sidecarPath))
                File.Replace(tmp, sidecarPath, null);
            else
                File.Move(tmp, sidecarPath);
        }

        private static (Dictionary<string, string> Map, long Date) Extract(string cachePath)
        {
            var map = new Dictionary<string, string>(256000, StringComparer.Ordinal);
            long date = 0;

            using var fs = new FileStream(cachePath, FileMode.Open, FileAccess.Read, FileShare.Read, 256 * 1024, FileOptions.SequentialScan);
            using var sr = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 64 * 1024);
            using var reader = new JsonTextReader(sr) { CloseInput = false, DateParseHandling = DateParseHandling.None };

            if (!NavigateToDocs(reader))
                return (map, 0);

            while (reader.Read())
            {
                if (reader.TokenType == JsonToken.EndArray && reader.Depth == 1)
                    break;
                if (reader.TokenType != JsonToken.StartObject)
                    continue;

                ReadMapIdAndHash(reader, out string id, out string hash);
                if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(hash) || hash.Length != 40)
                    continue;
                try
                {
                    Convert.FromHexString(hash);
                }
                catch
                {
                    continue;
                }
                map[id.ToLowerInvariant()] = hash.ToLowerInvariant();
            }

            while (reader.Read())
            {
                if (reader.TokenType == JsonToken.PropertyName && string.Equals(reader.Value as string, "date", StringComparison.Ordinal))
                {
                    if (reader.Read() && reader.Value != null)
                        date = Convert.ToInt64(reader.Value);
                    break;
                }
            }

            return (map, date);
        }

        private static bool NavigateToDocs(JsonTextReader reader)
        {
            while (reader.Read())
            {
                if (reader.TokenType == JsonToken.StartArray && reader.Path == "docs")
                    return true;
            }
            return false;
        }

        private static void ReadMapIdAndHash(JsonReader reader, out string id, out string hash)
        {
            id = null;
            hash = null;
            int depth = reader.Depth;
            while (reader.Read())
            {
                if (reader.TokenType == JsonToken.EndObject && reader.Depth == depth)
                    return;
                if (reader.TokenType != JsonToken.PropertyName)
                    continue;

                string prop = reader.Value as string;
                if (prop == "id")
                {
                    if (reader.Read() && reader.TokenType == JsonToken.String)
                        id = reader.Value as string;
                }
                else if (prop == "versions" && hash == null)
                {
                    hash = ReadFirstVersionHash(reader);
                }
                else
                {
                    reader.Skip();
                }
            }
        }

        private static string ReadFirstVersionHash(JsonReader reader)
        {
            if (!reader.Read())
                return null;
            if (reader.TokenType != JsonToken.StartArray)
            {
                reader.Skip();
                return null;
            }

            string hash = null;
            int arrayDepth = reader.Depth;
            bool firstObject = true;
            while (reader.Read())
            {
                if (reader.TokenType == JsonToken.EndArray && reader.Depth == arrayDepth)
                    break;
                if (reader.TokenType != JsonToken.StartObject)
                    continue;
                if (firstObject)
                {
                    hash = ReadHashFromVersionObject(reader);
                    firstObject = false;
                }
                else
                {
                    reader.Skip();
                }
            }
            return hash;
        }

        private static string ReadHashFromVersionObject(JsonReader reader)
        {
            int depth = reader.Depth;
            string hash = null;
            while (reader.Read())
            {
                if (reader.TokenType == JsonToken.EndObject && reader.Depth == depth)
                    break;
                if (reader.TokenType != JsonToken.PropertyName)
                    continue;
                if (string.Equals(reader.Value as string, "hash", StringComparison.Ordinal))
                {
                    if (reader.Read() && reader.TokenType == JsonToken.String)
                        hash = reader.Value as string;
                }
                else
                {
                    reader.Skip();
                }
            }
            return hash;
        }
    }
}
