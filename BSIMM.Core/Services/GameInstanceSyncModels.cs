using System;

namespace BeatSaberIndependentMapsManager.Services
{
    internal enum InstanceSyncStatus
    {
        Success,
        MissingSongCoreFolder,
        SongCoreNotInstalled,
        GameNotLaunchedAfterModInstall,
        WriteFailed
    }

    internal class InstanceSyncResult
    {
        public string InstanceKey { get; }
        public string GamePath { get; }
        public InstanceSyncStatus Status { get; }
        public string ErrorMessage { get; }

        public bool Success => Status == InstanceSyncStatus.Success;

        public string StatusDescription => Status switch
        {
            InstanceSyncStatus.Success => "同步成功",
            InstanceSyncStatus.MissingSongCoreFolder => "缺少SongCore目录，请启动游戏后重试",
            InstanceSyncStatus.SongCoreNotInstalled => "未安装SongCore插件",
            InstanceSyncStatus.GameNotLaunchedAfterModInstall => "安装mod后未启动游戏",
            InstanceSyncStatus.WriteFailed => string.IsNullOrEmpty(ErrorMessage)
                ? "写入失败"
                : $"写入失败：{ErrorMessage}",
            _ => "未知状态"
        };

        public InstanceSyncResult(string instanceKey, string gamePath, InstanceSyncStatus status, string errorMessage = null)
        {
            InstanceKey = instanceKey;
            GamePath = gamePath;
            Status = status;
            ErrorMessage = errorMessage;
        }
    }

    internal class GameInstanceInfo
    {
        public string Key { get; }
        public string GamePath { get; }

        /// <summary>
        /// Same layout as GameInstanceDetector.modCheck: [3] = SongCore ready, [4] = no mods at all.
        /// </summary>
        public bool[] ModStatus { get; }

        public bool SongCoreReady => ModStatus != null && ModStatus.Length > 3 && ModStatus[3];

        public string ReadyLabel
        {
            get
            {
                if (ModStatus == null) return "未知状态";
                if (SongCoreReady) return "就绪";
                return ModStatus.Length > 4 && ModStatus[4] ? "未装SongCore" : "待启动游戏";
            }
        }

        public GameInstanceInfo(string key, string gamePath, bool[] modStatus)
        {
            Key = key;
            GamePath = gamePath;
            ModStatus = modStatus;
        }
    }
}
