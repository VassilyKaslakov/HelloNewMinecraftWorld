# Hello New Minecraft World

自研 Minecraft 启动器（WPF / .NET 9），定位是「功能对标 PCL2、界面完全重做」。
不调用 PCL2 的二进制，只沿用公开的下载源与清单协议。

## 运行

```powershell
dotnet build -c Release
bin\Release\net9.0-windows\HelloNewMinecraftWorld.exe
```

需要 .NET 9 桌面运行时（本机 SDK 已带）。

## 当前功能

| 模块 | 状态 |
| --- | --- |
| 版本扫描（versions/*，识别 Forge/Fabric/NeoForge/Quilt/OptiFine） | 完成 |
| 启动参数构建（classpath / natives 解压 / 资源索引 / 离线 UUID / features 规则） | 完成，控制台自检覆盖 |
| Java 探测（Program Files、Adoptium、官方启动器内置 runtime、PCL 内置 runtime） | 完成 |
| 内存 / 玩家名 / 游戏目录 / 下载源设置，JSON 持久化 | 完成 |
| 启动日志（实时显示 + 落盘） | 完成 |
| 版本下载清单（BMCLAPI / 官方，搜索、复制 JSON 地址） | 完成 |
| 原版版本安装（JSON + 客户端 jar + 全量库 + assets，sha1 校验、并发、进度、取消） | 完成 |
| 加载器安装（Forge / Fabric / NeoForge：下载官方安装器 jar 并执行，实时日志） | 完成 |
| `inheritsFrom` 版本合并（Forge/Fabric 增量 json + 父版本库/参数/客户端 jar） | 完成 |
| 模组启用/禁用（`.jar` ↔ `.jar.disabled`） | 完成 |
| 整合包 zip 导入（PCL/HMCL `versions/`、CurseForge `minecraft/`、纯 mods 包） | 完成（CurseForge 远程 mod 下载未实现） |
| 个性化 / 皮肤（主题色、背景图、启动器名称，运行时生效） | 完成 |
| 正版登录（微软设备码 OAuth → XBL → XSTS → MC 档案） | 完成（需自备 Azure ClientID） |
| 其他设置（额外 JVM 参数、启动后最小化、游戏退出关闭） | 完成 |
| 存档 / 资源包 / 光影管理 | 未做 |

## 目录结构

```
HelloNewMinecraftWorld/
├─ Core/            # 与 UI 无关的核心逻辑
│  ├─ AppConfig.cs      # 配置读写（%APPDATA%\HelloNewMinecraftWorld\config.json）
│  ├─ AppState.cs       # 全局状态
│  ├─ VersionScanner.cs # 版本扫描
│  ├─ JavaFinder.cs     # Java 探测
│  ├─ LaunchService.cs  # LaunchPlan 参数构建 + 进程启动
│  ├─ InstallService.cs # 原版安装（下载 + sha1 校验）
│  ├─ DownloadService.cs# 版本清单 + 镜像地址
│  └─ ModScanner.cs     # 模组扫描与启停
├─ Views/           # 启动 / 下载 / 模组 / 设置
├─ Ui/Theme.xaml    # 自有配色与控件模板
└─ tools/SelfTest/  # 控制台自检：不启动游戏也能验证参数与安装
```

## 下载源

- 清单：`https://bmclapi2.bangbang93.com/mc/game/version_manifest_v2.json`（或官方 `piston-meta`）
- 库：`https://bmclapi2.bangbang93.com/libraries/`
- 资源：`https://bmclapi2.bangbang93.com/assets/`

镜像改写见 `Core/DownloadService.cs` 的 `Mirrors.RewriteUrl`：只替换域名前缀，不改协议与路径。

## 配置与日志位置

- 配置：`%APPDATA%\HelloNewMinecraftWorld\config.json`
- 日志：`%APPDATA%\HelloNewMinecraftWorld\logs\launch-*.log`

## 安装包

- `HNMW-Setup.exe`：自包含安装程序（会请求管理员权限）。选目录 → 释放文件 → 建快捷方式 → 写卸载注册表项。
- 卸载：Windows「设置 → 应用」搜 Hello New Minecraft World；或运行安装目录里的
  `HelloNewMinecraftWorld.exe --uninstall`。
- 会删除：程序文件、桌面/开始菜单快捷方式、注册表卸载项。保留 `%APPDATA%\HelloNewMinecraftWorld`（配置与日志）。
- 注册表位置：`HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\HelloNewMinecraftWorld`
