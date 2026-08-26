using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BeatSaberIndependentMapsManager.BeatSpiderSharp;
using BeatSpiderSharp.Core;
using BeatSpiderSharp.Models;

namespace BeatSaberIndependentMapsManager.Services
{
    public class BeatSpiderPlaylistService
    {
        public async Task ExportPlaylistAsync(
            List<BeatSaverMap> maps, string title, string author, string targetPath,
            CancellationToken cToken = default)
        {
            var songs = maps.Select(m => m.ToBeatSpiderSong()).ToList();
            var exporter = new PlaylistExporter { PostProcess = false };
            var description = "本歌单由 BSIMM 使用 BeatSpiderSharp 导出\r\n项目地址：https://github.com/cyjyyd/Beat-Saber-Independent-Maps-Manager";
            await exporter.ExportAsync(
                songs,
                title,
                string.IsNullOrWhiteSpace(author) ? "BSIMM" : author,
                description,
                targetPath,
                cToken);
        }
    }
}
