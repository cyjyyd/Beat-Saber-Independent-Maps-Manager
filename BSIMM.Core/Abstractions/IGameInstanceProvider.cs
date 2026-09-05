using System.Collections.Generic;

namespace BeatSaberIndependentMapsManager.Abstractions
{
    /// <summary>
    /// Provides the detected Beat Saber game instances.
    /// Keys are version labels (duplicates suffixed with [n]), values are the game install paths.
    /// </summary>
    internal interface IGameInstanceProvider
    {
        Dictionary<string, string> BSInstancePath { get; }

        /// <summary>
        /// SongCore/mod readiness per instance, using the same indices as GameInstanceDetector.modCheck:
        /// [3] = SongCore ready, [4] = no mods installed at all.
        /// </summary>
        Dictionary<string, bool[]> InstanceSongCoreReady { get; }
    }
}
