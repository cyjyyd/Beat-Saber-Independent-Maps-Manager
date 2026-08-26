using System;
using System.Collections.Generic;

namespace BeatSaberIndependentMapsManager
{
    internal static class LevelDetailBundle
    {
        public static bool IsLevelCondition(FilterConditionType type)
        {
            switch (type)
            {
                case FilterConditionType.MinNps:
                case FilterConditionType.MaxNps:
                case FilterConditionType.NpsRange:
                case FilterConditionType.MinNjs:
                case FilterConditionType.MaxNjs:
                case FilterConditionType.NjsRange:
                case FilterConditionType.MinSsStars:
                case FilterConditionType.MaxSsStars:
                case FilterConditionType.SsStarsRange:
                case FilterConditionType.MinBlStars:
                case FilterConditionType.MaxBlStars:
                case FilterConditionType.BlStarsRange:
                case FilterConditionType.Chroma:
                case FilterConditionType.Noodle:
                case FilterConditionType.Ne:
                case FilterConditionType.Me:
                case FilterConditionType.Cinema:
                case FilterConditionType.Vivify:
                case FilterConditionType.Characteristic:
                case FilterConditionType.Difficulty:
                case FilterConditionType.MinBombs:
                case FilterConditionType.MaxBombs:
                case FilterConditionType.BombsRange:
                case FilterConditionType.MinOffset:
                case FilterConditionType.MaxOffset:
                case FilterConditionType.OffsetRange:
                case FilterConditionType.MinEvents:
                case FilterConditionType.MaxEvents:
                case FilterConditionType.EventsRange:
                case FilterConditionType.MinObstacles:
                case FilterConditionType.MaxObstacles:
                case FilterConditionType.ObstaclesRange:
                case FilterConditionType.MinBombsMap:
                case FilterConditionType.MaxBombsMap:
                case FilterConditionType.BombsMapRange:
                case FilterConditionType.MinNotes:
                case FilterConditionType.MaxNotes:
                case FilterConditionType.NotesRange:
                case FilterConditionType.MinSeconds:
                case FilterConditionType.MaxSeconds:
                case FilterConditionType.SecondsRange:
                case FilterConditionType.MinLength:
                case FilterConditionType.MaxLength:
                case FilterConditionType.LengthRange:
                case FilterConditionType.MinParityErrors:
                case FilterConditionType.MaxParityErrors:
                case FilterConditionType.ParityErrorsRange:
                case FilterConditionType.MinParityWarns:
                case FilterConditionType.MaxParityWarns:
                case FilterConditionType.ParityWarnsRange:
                case FilterConditionType.MinParityResets:
                case FilterConditionType.MaxParityResets:
                case FilterConditionType.ParityResetsRange:
                case FilterConditionType.MinMaxScore:
                case FilterConditionType.MaxMaxScore:
                case FilterConditionType.MaxScoreRange:
                    return true;
                default:
                    return false;
            }
        }

        public static bool AnyDiffMatchesAll(IList<BeatSaverVersionDiff> diffs, List<FilterCondition> conditions)
        {
            if (conditions == null || conditions.Count == 0) return true;
            if (diffs == null || diffs.Count == 0) return false;

            var remaining = new List<BeatSaverVersionDiff>(diffs.Count);
            foreach (var d in diffs)
                if (d != null) remaining.Add(d);

            remaining = NarrowByCharacteristic(remaining, conditions, d => d.Characteristic);
            if (remaining == null) return false;
            remaining = NarrowByDifficulty(remaining, conditions, d => d.Difficulty);
            if (remaining == null) return false;

            foreach (var diff in remaining)
            {
                if (DiffMatchesAll(From(diff), conditions))
                    return true;
            }
            return false;
        }

        public static bool AnyDiffMatchesAllSlim(IList<BeatSaverVersionDiffSlim> diffs, List<FilterCondition> conditions)
        {
            if (conditions == null || conditions.Count == 0) return true;
            if (diffs == null || diffs.Count == 0) return false;

            var remaining = new List<BeatSaverVersionDiffSlim>(diffs.Count);
            foreach (var d in diffs)
                if (d != null) remaining.Add(d);

            remaining = NarrowByCharacteristic(remaining, conditions, d => d.Characteristic);
            if (remaining == null) return false;
            remaining = NarrowByDifficulty(remaining, conditions, d => d.Difficulty);
            if (remaining == null) return false;

            foreach (var diff in remaining)
            {
                if (DiffMatchesAll(From(diff), conditions))
                    return true;
            }
            return false;
        }

        private static List<T> NarrowByCharacteristic<T>(List<T> diffs, List<FilterCondition> conditions, Func<T, string> getChar)
        {
            var required = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in conditions)
            {
                if (c.Type != FilterConditionType.Characteristic) continue;
                var v = c.Value?.ToString();
                if (!string.IsNullOrWhiteSpace(v)) required.Add(v);
            }
            if (required.Count == 0) return diffs;

            var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in diffs)
            {
                var name = getChar(d);
                if (!string.IsNullOrEmpty(name)) present.Add(name);
            }
            foreach (var need in required)
                if (!present.Contains(need)) return null;

            var filtered = new List<T>();
            foreach (var d in diffs)
            {
                var name = getChar(d);
                if (!string.IsNullOrEmpty(name) && required.Contains(name))
                    filtered.Add(d);
            }
            return filtered.Count == 0 ? null : filtered;
        }

        private static List<T> NarrowByDifficulty<T>(List<T> diffs, List<FilterCondition> conditions, Func<T, string> getDiff)
        {
            var required = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in conditions)
            {
                if (c.Type != FilterConditionType.Difficulty) continue;
                var v = c.Value?.ToString();
                if (!string.IsNullOrWhiteSpace(v)) required.Add(v);
            }
            if (required.Count == 0) return diffs;

            var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in diffs)
            {
                var name = getDiff(d);
                if (!string.IsNullOrEmpty(name)) present.Add(name);
            }
            foreach (var need in required)
                if (!present.Contains(need)) return null;

            var filtered = new List<T>();
            foreach (var d in diffs)
            {
                var name = getDiff(d);
                if (!string.IsNullOrEmpty(name) && required.Contains(name))
                    filtered.Add(d);
            }
            return filtered.Count == 0 ? null : filtered;
        }

        private static DiffSnap From(BeatSaverVersionDiff d)
        {
            return new DiffSnap
            {
                Nps = d.Nps,
                Njs = d.Njs,
                Offset = d.Offset,
                Notes = d.Notes,
                Bombs = d.Bombs,
                Obstacles = d.Obstacles,
                Events = d.Events,
                Seconds = d.Seconds,
                Length = d.Length,
                Stars = d.Stars,
                BlStars = d.BlStars,
                MaxScore = d.MaxScore,
                Chroma = d.Chroma,
                Me = d.Me,
                Ne = d.Ne,
                Cinema = d.Cinema,
                Vivify = d.Vivify,
                ParityErrors = d.ParitySummary?.Errors ?? 0,
                ParityWarns = d.ParitySummary?.Warns ?? 0,
                ParityResets = d.ParitySummary?.Resets ?? 0
            };
        }

        private static DiffSnap From(BeatSaverVersionDiffSlim d)
        {
            return new DiffSnap
            {
                Nps = d.Nps,
                Njs = d.Njs,
                Offset = d.Offset,
                Notes = d.Notes,
                Bombs = d.Bombs,
                Obstacles = d.Obstacles,
                Events = d.Events,
                Seconds = d.Seconds,
                Length = d.Length,
                Stars = d.Stars,
                BlStars = d.BlStars,
                MaxScore = d.MaxScore,
                Chroma = d.Chroma,
                Me = d.Me,
                Ne = d.Ne,
                Cinema = d.Cinema,
                Vivify = d.Vivify,
                ParityErrors = d.ParityErrors,
                ParityWarns = d.ParityWarns,
                ParityResets = d.ParityResets
            };
        }

        private static bool DiffMatchesAll(DiffSnap diff, List<FilterCondition> conditions)
        {
            foreach (var c in conditions)
            {
                if (c.Type == FilterConditionType.Characteristic || c.Type == FilterConditionType.Difficulty)
                    continue;
                if (!DiffMatches(diff, c))
                    return false;
            }
            return true;
        }

        private static bool DiffMatches(DiffSnap d, FilterCondition c)
        {
            switch (c.Type)
            {
                case FilterConditionType.Chroma: return BoolMod(c, d.Chroma);
                case FilterConditionType.Noodle:
                case FilterConditionType.Ne: return BoolMod(c, d.Ne);
                case FilterConditionType.Me: return BoolMod(c, d.Me);
                case FilterConditionType.Cinema: return BoolMod(c, d.Cinema);
                case FilterConditionType.Vivify: return BoolMod(c, d.Vivify);

                case FilterConditionType.MinNps: return d.Nps > 0 && d.Nps >= ToDouble(c.Value);
                case FilterConditionType.MaxNps: return d.Nps > 0 && d.Nps <= ToDouble(c.Value);
                case FilterConditionType.NpsRange: return d.Nps > 0 && InRange(d.Nps, c.Value);

                case FilterConditionType.MinNjs: return d.Njs >= ToDouble(c.Value);
                case FilterConditionType.MaxNjs: return d.Njs <= ToDouble(c.Value);
                case FilterConditionType.NjsRange: return InRange(d.Njs, c.Value);

                case FilterConditionType.MinSsStars: return d.Stars.HasValue && d.Stars.Value >= ToDouble(c.Value);
                case FilterConditionType.MaxSsStars: return d.Stars.HasValue && d.Stars.Value <= ToDouble(c.Value);
                case FilterConditionType.SsStarsRange: return d.Stars.HasValue && InRange(d.Stars.Value, c.Value);

                case FilterConditionType.MinBlStars: return d.BlStars.HasValue && d.BlStars.Value >= ToDouble(c.Value);
                case FilterConditionType.MaxBlStars: return d.BlStars.HasValue && d.BlStars.Value <= ToDouble(c.Value);
                case FilterConditionType.BlStarsRange: return d.BlStars.HasValue && InRange(d.BlStars.Value, c.Value);

                case FilterConditionType.MinBombs:
                case FilterConditionType.MinBombsMap: return d.Bombs >= ToInt(c.Value);
                case FilterConditionType.MaxBombs:
                case FilterConditionType.MaxBombsMap: return d.Bombs <= ToInt(c.Value);
                case FilterConditionType.BombsRange:
                case FilterConditionType.BombsMapRange: return InRange(d.Bombs, c.Value);

                case FilterConditionType.MinOffset: return d.Offset >= ToDouble(c.Value);
                case FilterConditionType.MaxOffset: return d.Offset <= ToDouble(c.Value);
                case FilterConditionType.OffsetRange: return InRange(d.Offset, c.Value);

                case FilterConditionType.MinEvents: return d.Events >= ToInt(c.Value);
                case FilterConditionType.MaxEvents: return d.Events <= ToInt(c.Value);
                case FilterConditionType.EventsRange: return InRange(d.Events, c.Value);

                case FilterConditionType.MinObstacles: return d.Obstacles >= ToInt(c.Value);
                case FilterConditionType.MaxObstacles: return d.Obstacles <= ToInt(c.Value);
                case FilterConditionType.ObstaclesRange: return InRange(d.Obstacles, c.Value);

                case FilterConditionType.MinNotes: return d.Notes >= ToInt(c.Value);
                case FilterConditionType.MaxNotes: return d.Notes <= ToInt(c.Value);
                case FilterConditionType.NotesRange: return InRange(d.Notes, c.Value);

                case FilterConditionType.MinSeconds: return d.Seconds >= ToDouble(c.Value);
                case FilterConditionType.MaxSeconds: return d.Seconds <= ToDouble(c.Value);
                case FilterConditionType.SecondsRange: return InRange(d.Seconds, c.Value);

                case FilterConditionType.MinLength: return d.Length >= ToDouble(c.Value);
                case FilterConditionType.MaxLength: return d.Length <= ToDouble(c.Value);
                case FilterConditionType.LengthRange: return InRange(d.Length, c.Value);

                case FilterConditionType.MinParityErrors: return d.ParityErrors >= ToInt(c.Value);
                case FilterConditionType.MaxParityErrors: return d.ParityErrors <= ToInt(c.Value);
                case FilterConditionType.ParityErrorsRange: return InRange(d.ParityErrors, c.Value);

                case FilterConditionType.MinParityWarns: return d.ParityWarns >= ToInt(c.Value);
                case FilterConditionType.MaxParityWarns: return d.ParityWarns <= ToInt(c.Value);
                case FilterConditionType.ParityWarnsRange: return InRange(d.ParityWarns, c.Value);

                case FilterConditionType.MinParityResets: return d.ParityResets >= ToInt(c.Value);
                case FilterConditionType.MaxParityResets: return d.ParityResets <= ToInt(c.Value);
                case FilterConditionType.ParityResetsRange: return InRange(d.ParityResets, c.Value);

                case FilterConditionType.MinMaxScore: return d.MaxScore.HasValue && d.MaxScore.Value >= ToInt(c.Value);
                case FilterConditionType.MaxMaxScore: return d.MaxScore.HasValue && d.MaxScore.Value <= ToInt(c.Value);
                case FilterConditionType.MaxScoreRange: return d.MaxScore.HasValue && InRange(d.MaxScore.Value, c.Value);

                default:
                    return true;
            }
        }

        private static bool BoolMod(FilterCondition c, bool has)
        {
            if (c.Value == null) return true;
            return Convert.ToBoolean(c.Value) == has;
        }

        private static bool InRange(double value, object raw)
        {
            if (raw is not RangeValue range || !range.HasValue) return true;
            if (range.Min.HasValue && value < range.Min.Value) return false;
            if (range.Max.HasValue && value > range.Max.Value) return false;
            return true;
        }

        private static double ToDouble(object value)
        {
            if (value == null) return 0;
            return Convert.ToDouble(value);
        }

        private static int ToInt(object value)
        {
            if (value == null) return 0;
            return Convert.ToInt32(Convert.ToDouble(value));
        }

        private struct DiffSnap
        {
            public double Nps, Njs, Offset, Length, Seconds;
            public int Notes, Bombs, Obstacles, Events;
            public double? Stars, BlStars;
            public int? MaxScore;
            public bool Chroma, Me, Ne, Cinema, Vivify;
            public int ParityErrors, ParityWarns, ParityResets;
        }
    }
}
