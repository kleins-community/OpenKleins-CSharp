# OpenKleins-CSharp

适用于环行旅舍的本地服务端、运行时补丁和安装器，目前仅支持 Steam 版本

> [!NOTE]
> 本项目受 [AkiharaHoshina](https://github.com/AkiharaHoshina) 的 OpenKleins 启发制作
>
> 不使用 AGPL-3.0 许可证是因为我个人讨厌这个许可证，当然若是有人拿我这个项目去营利，我就改成 ARR :(

## 为什么创建这个项目?

原项目对我个人来说有些难以分析，且我不是很喜欢对游戏的侵入式修改，因此开发了这个项目

### 与原项目相比具有的优势

- 本项目只安装 BepInEx 与插件，不修改游戏本体文件
- 项目使用 .NET 10 + NativeAOT, 不依赖 Python
- 项目架构较为清晰，划分为 Patcher, Client, Server, Model, Launcher, Tests
- 运行时 Lua 补丁由公共库和补丁基类统一管理生命周期

### 仍然存在的问题

- 只测试过 Steam 版本，我没有官服客户端，无法测试是否兼容
- 项目本身依赖的 BepInEX 不兼容 Android 和 MacOS
- 商店，舍友招募，物资，贸区，餐区，往期活动和每日签到暂未实现

## 架构图

```mermaid
flowchart TB
    subgraph Shared["Shared"]
        Model["OpenKleins.Model"]
    end

    subgraph GameProcess["Game Process"]
        Kleins["Kleins<br/>Original Game"]
        Patcher["OpenKleins.Patcher"]
        Client["OpenKleins.Client"]
        Patcher <-->|"hooks / game signals"| Kleins
        Patcher <-->|"commands / callbacks"| Client
    end

    subgraph ServerProcess["Server Process"]
        Server["OpenKleins.Server"]
    end

    Launcher["OpenKleins.Launcher"]

    Client -->|"uses"| Model
    Server -->|"uses"| Model
    Client <-->|"MessagePack / LiteNetLib"| Server
    Launcher -->|"installs"| Patcher
    Launcher -->|"starts"| Server
```

## 构建

```powershell
$env:OPENKLEINS_REFERENCE_GAME = '<Windows 客户端目录，包含 BepInEx\interop>'
$env:MELON_LOADER_REFERENCE = '<包含 MelonLoader.dll 的目录>'
$env:OPENKLEINS_ANDROID_INTEROP = '<Android Il2Cpp interop 目录>'

dotnet publish OpenKleins.Server\OpenKleins.Server.csproj -c Release -r win-x64
dotnet build OpenKleins.Patcher.Melon\OpenKleins.Patcher.Melon.csproj -c Release
dotnet build OpenKleins.Patcher\OpenKleins.Patcher.csproj -c Release
```

## 安装

运行启动器，按提示选择游戏目录，启动器会完成：

- 安装或更新 BepInEx
- 安装或更新插件和客户端
- 检查游戏目录
- 启动本地服务端

## 许可证

本项目采用 GPL-3.0 许可证授权

游戏内容、第三方组件和原项目归属说明见 [NOTICE.md](NOTICE.md)

第三方版权、许可证和上游链接见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)
