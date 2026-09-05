# Beat Saber Independent Maps Manager (BSIMM)

[![License](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
[![Platform](https://img.shields.io/badge/platform-Windows-lightgrey.svg)](https://www.microsoft.com/windows)

**Beat Saber 独立曲包管理器** 是一款功能强大的 Windows 桌面应用程序，专为 Beat Saber 玩家设计，提供自定义歌曲地图的整理、分类、导出和搜索功能。

**下载地址：** [GitHub Releases](https://github.com/cyjyyd/Beat-Saber-Independent-Maps-Manager/releases)

---

## 功能特性

### 核心功能

| 功能 | 描述 |
|------|------|
| 多版本游戏管理 | 自动检测 Steam/Oculus 平台的多个 Beat Saber 安装实例并识别版本号，同步目录时可选择应用到一个或多个版本 |
| 曲包文件夹管理 | 将歌曲分类文件夹作为独立曲包添加至游戏，或导出为 `.bplist` 歌单文件 |
| BeatSaver 搜索集成 | 内置 BeatSaver API 搜索，支持高级筛选条件筛选歌曲 |
| 歌单编辑 | 创建、编辑、导出歌单，支持自定义封面图片 |
| 本地缓存筛选 | 下载 BeatSaver 全量缓存数据，支持离线筛选和批量导出 |

### 详细功能列表

- **游戏实例管理**
  - 自动检测 Steam 和 Oculus 版本的 Beat Saber 安装
  - 支持多版本共存，自动识别版本号
  - Everything 增强检测（全盘发现所有安装目录），未安装时自动回退注册表检测
  - Mod 安装状态检测（SongCore、BSML、SiraUtil）
  - 同步目录时选择目标游戏版本（支持记住选择），逐实例反馈同步结果

- **歌曲管理**
  - 拖拽添加歌曲分类文件夹
  - 歌曲完整性检测（缺失谱面文件、封面等）
  - 重复添加识别
  - 散落歌曲合并功能
  - Hash 缓存加速加载（官方哈希索引 bsr→hash 秒查）
  - 本地谱面预览与音频试听
  - 谱面更新检测与下载

- **其他**
  - 运行日志面板与本地日志文件（`BSIMM-日期.log`）
  - 亮色/暗色/跟随系统主题切换（Avalonia 版）
  - 自动检查更新（GitHub Releases）

- **歌单功能**
  - 创建自定义歌单
  - 自动生成歌单封面（从歌曲封面合成）
  - 支持自定义歌单封面
  - 导出收藏歌曲文件
  - 批量导出筛选结果为 `.bplist`

- **BeatSaver 搜索**
  - 关键词搜索（歌曲名、艺术家、谱师等）
  - 高级筛选系统（BPM、NPS、时长、星级等）
  - Mod 支持筛选（Chroma、Noodle Extensions、Mapping Extensions、Cinema、Vivify）
  - 排行榜筛选（ScoreSaber/BeatLeader 排位/待评级）
  - 筛选预设保存与加载
  - 音频预览播放（使用 NAudio）

- **本地缓存模式**
  - 下载 BeatSaver 全量数据缓存
  - 支持更丰富的筛选条件
  - 批量筛选多个预设
  - 结果数量限制与排序

---

## 系统要求

| 项目 | 要求 |
|------|------|
| 操作系统 | Windows 10/11 |
| 运行时 | .NET 10 Desktop Runtime（如发布包未内置） |
| 游戏依赖 | Beat Saber (Steam/Oculus 正版) + SongCore Mod |

### 可选组件

- **Everything** (推荐): 安装后可启用增强模式，自动检测磁盘中的多个 Beat Saber 安装实例
  - 下载地址: [Voidtools Everything](https://www.voidtools.com/)
  - 安装后保持 Everything 服务运行即可

---

## 安装与使用

### 安装

1. 从 [Releases](https://github.com/cyjyyd/Beat-Saber-Independent-Maps-Manager/releases) 页面下载最新版本
2. 解压到任意目录
3. 运行 `BeatSaberIndependentMapsManager.exe`

### 基本使用

#### 方法一：添加曲包到游戏（PC 平台）

1. 将歌曲分类文件夹加入程序（WinForms 支持拖入窗口；Avalonia 点击"添加曲包文件夹"）
2. 同步目录信息至游戏：WinForms 点击 **保存列表**；Avalonia 使用菜单 **工具 → 同步目录至游戏 (SongCore)**
3. 检测到多个游戏版本时会弹出选择框，可勾选一个或多个目标版本后同步
4. 歌曲将作为独立分类曲包添加至 Beat Saber

#### 方法二：导出歌单文件（全平台）

1. 选中要导出的曲包（或选择导出全部）
2. 点击 **导出选中歌单 (.bplist)** / **导出全部歌单 (.bplist)**
3. 将生成的 `.bplist` 文件放入游戏的 `Playlists` 目录
4. 需要安装 PlaylistManager Mod，未下载的歌曲需要在游戏中下载后才能游玩

---

## 项目架构

### 技术栈

- **框架**: .NET 10 (`net10.0-windows`)，双前端共享核心库
  - **WinForms** (`BeatSaberIndependentMapsManager`): 经典界面
  - **Avalonia 12** (`BSIMM.Avalonia`): 新版界面，支持主题切换
  - **BSIMM.Core**: 共享核心类库（检测、扫描、筛选、缓存、导出等服务）
- **MVVM**: CommunityToolkit.Mvvm
- **JSON 处理**: Newtonsoft.Json
- **音频播放**: NAudio (支持 Ogg Vorbis)
- **HTTP 请求**: HttpClient
- **文件搜索**: Everything SDK (可选增强)
- **测试**: xUnit（`tests/` 下含内置引擎与 BeatSpiderSharp 一致性对比工具）

### 目录结构

```
BeatSaberIndependentMapsManager/
├── BeatSaberIndependentMapsManager/   # WinForms 主程序（经典界面）
│   ├── Program.cs / MainForm.cs       # 入口与主窗体
│   ├── BatchExportForm.cs             # 批量导出
│   └── SettingsForm.cs 等筛选/设置窗体
├── BSIMM.Core/                        # 共享核心类库
│   ├── Services/                      # 游戏实例检测、扫描、筛选、缓存、导出、预览、日志等服务
│   ├── ViewModels/MainViewModel.cs    # 两版 UI 共用的主视图模型
│   ├── LocalCacheManager.cs 等缓存与筛选模型
│   └── BeatSpider/                    # BeatSpiderSharp 适配层
├── BSIMM.Avalonia/                    # Avalonia 界面
│   ├── Views/                         # MainWindow、歌单/设置/预览/版本选择等窗口
│   └── Services/                      # Avalonia 侧视图适配与封面缓存
├── libs/BeatSpiderSharp/              # git 子模块（可选筛选引擎）
├── tests/                             # xUnit 单元测试 + FilterCompare 引擎对比工具
├── assets/json/bs-versions.json       # Beat Saber 版本清单（用于版本识别）
└── BeatSaberIndependentMapsManager.sln
```

### 核心数据模型

#### SongMap
代表一个 Beat Saber 自定义歌曲，包含：
- 歌曲元数据（名称、艺术家、谱师、BPM）
- 难度信息
- 文件路径引用

#### PlayList
歌单容器，包含：
- 歌单标题、作者、描述
- 封面图片（Base64）
- 歌曲 Hash 列表

#### FilterPreset / FilterGroup / FilterCondition
三级筛选系统：
- `FilterPreset`: 筛选预设，包含多个条件组
- `FilterGroup`: 条件组，支持 AND/OR 逻辑
- `FilterCondition`: 单个筛选条件

---

## 高级筛选系统

### 支持的筛选条件

#### 基本条件
| 条件 | 类型 | 说明 |
|------|------|------|
| 搜索关键词 | 文本 | 支持指定搜索字段（歌曲名、艺术家、谱师等） |
| 排序方式 | 选择 | Latest/Relevance/Rating/Curated/Random/Duration |

#### 数值范围
| 条件 | 单位 |
|------|------|
| BPM | 节拍/分钟 |
| NPS | 每秒音符数 |
| 时长 | 秒 |
| SS 星级 | ScoreSaber 星级 |
| BL 星级 | BeatLeader 星级 |

#### Mod 支持
- Chroma
- Noodle Extensions
- Mapping Extensions
- Cinema
- Vivify
- 自定义 Mod（包含/排除）

#### 本地缓存专属条件
| 条件 | 说明 |
|------|------|
| SS/BL 排位 | 已排位歌曲 |
| SS/BL 待评级 | 等待评级歌曲 |
| 游玩/下载次数 | 统计数据 |
| 点赞/踩数/比例 | 社区评价 |
| Sage 分数 | 谱面质量评分 |
| 标签 | 包含/排除特定标签 |
| 上传时间 | 时间范围筛选 |
| 难度参数 | NJS、炸弹数、偏移、事件数等 |

### 筛选预设

筛选条件可以保存为预设文件（JSON 格式），方便重复使用：

```json
{
  "Name": "高难度排位歌曲",
  "Description": "NPS 8+ 的 ScoreSaber 排位歌曲",
  "Groups": [
    {
      "Name": "主条件",
      "Conditions": [
        { "Type": "NpsRange", "Value": { "Min": 8.0 } },
        { "Type": "Ranked", "Value": true }
      ]
    }
  ]
}
```

---

## 配置文件

程序配置保存在 `BSIMM.ini`：

```ini
[Settings]
HashCache=true             ; 扫描时预计算缓存未收录谱的哈希
LastFolder=true            ; 记住上次打开的文件夹
DownProxy=false            ; 下载代理设置
LocalCache=false           ; 本地缓存模式
UseSystemProxy=true        ; 使用系统代理
UseBuiltInFilterEngine=true ; 本地缓存筛选引擎（内置引擎 / BeatSpiderSharp）
RememberSyncTargets=false  ; 同步目录时记住所选目标版本
SyncTargetVersions=        ; 记住的目标版本（逗号分隔）
SkipVersion=               ; 跳过的更新版本号
LastUpdateCheck=           ; 上次检查更新时间
```

---

## 开发指南

### 构建项目

```bash
# 克隆仓库（含 BeatSpiderSharp 子模块）
git clone --recursive https://github.com/cyjyyd/Beat-Saber-Independent-Maps-Manager.git
cd Beat-Saber-Independent-Maps-Manager

# 若已克隆，先初始化子模块
git submodule update --init

# 构建
dotnet build BeatSaberIndependentMapsManager.sln

# 发布 (Release)
dotnet build BeatSaberIndependentMapsManager.sln -c Release

# 运行 Avalonia 版
dotnet run --project BSIMM.Avalonia
```

### 运行测试

```bash
dotnet test tests/BeatSaberIndependentMapsManager.Tests/BeatSaberIndependentMapsManager.Tests.csproj
```

### 依赖项

| 包 | 用途 |
|-----|------|
| Newtonsoft.Json | JSON 序列化/反序列化 |
| NAudio | 音频播放（Ogg Vorbis 支持） |
| CommunityToolkit.Mvvm | MVVM 基础设施（ObservableProperty 等） |
| Avalonia 12 | 跨平台界面（BSIMM.Avalonia） |
| Everything64.dll | Everything SDK（可选，增强文件搜索） |

---

## 依赖说明

### Beat Saber Mods
- **SongCore** (必需): 自定义歌曲加载核心 Mod
- **PlaylistManager** (可选): 歌单管理 Mod，用于游戏中显示 `.bplist` 歌单

### 增强扩展
- **Everything** (推荐): Voidtools 出品的文件搜索工具
  - 启用后可自动检测磁盘中的所有 Beat Saber 安装
  - 支持快速扫描散落歌曲

---

## 常见问题

### Q: 程序提示"未检测到Beat Saber实例目录"？
A: 请确保：
1. 已安装正版 Beat Saber（Steam 或 Oculus 版本）
2. 已正确安装 SongCore Mod
3. 尝试安装 Everything 并保持运行

### Q: 导出的歌单在游戏中不显示？
A: 请确保：
1. 已安装 PlaylistManager Mod
2. 歌单文件放在正确的 `Playlists` 目录下
3. 歌单文件格式正确（`.bplist`）

### Q: 筛选结果为空？
A: 可能原因：
1. 本地缓存未下载或已过期
2. 筛选条件过于严格
3. 网络连接问题（在线搜索模式）

---

## 许可证

本项目采用 MIT 许可证开源。详见 [LICENSE](LICENSE) 文件。

---

## 致谢

- [BeatSaver](https://beatsaver.com/) - Beat Saber 自定义歌曲平台
- [BSC-ScrapeData](https://github.com/qe201020335/BSC-ScrapeData) - BeatSaver 缓存数据源
- [Everything](https://www.voidtools.com/) - 文件搜索工具
- [NAudio](https://github.com/naudio/NAudio) - .NET 音频库
- [Avalonia](https://avaloniaui.net/) - 跨平台 .NET UI 框架
- [BeatSpiderSharp](https://github.com/cyjyyd/BeatSpiderSharp) - 可选筛选引擎

---

## 贡献

欢迎提交 Issue 和 Pull Request！

1. Fork 本仓库
2. 创建功能分支 (`git checkout -b feature/AmazingFeature`)
3. 提交更改 (`git commit -m 'Add some AmazingFeature'`)
4. 推送到分支 (`git push origin feature/AmazingFeature`)
5. 创建 Pull Request

---

**作者**: @万毒不侵

**项目主页**: [GitHub](https://github.com/cyjyyd/Beat-Saber-Independent-Maps-Manager)