# OpenKleins-CSharp

适用于环行旅舍的本地服务端、运行时补丁和安装器

## 为什么创建这个项目?

本项目受 [AkiharaHoshina](https://github.com/AkiharaHoshina) 的 OpenKleins 启发制作，
原项目对我来说有些难以分析，且我不是很喜欢侵入式修改，因此开发了这个项目

### 与原项目相比具有的特点

- 不替换游戏二进制文件，资源包或 Lua 文件
- 支持 Linux 和 Android (实验性)
- 运行时 Lua 补丁由公共库和补丁基类统一管理生命周期
- 统一发布服务端和客户端补丁

### 仍然存在的问题

- 只在 Windows 上测试过 Steam 版本，暂未测试官服客户端
- Linux 是实验性的，需要 Proton 以运行游戏
- Android 需要完整游戏资源包，仅安装 APK 通常不足以运行
- 商店，舍友招募，物资，贸区，餐区，往期活动和每日签到暂未实现

## 架构图

```mermaid
flowchart TB
    subgraph Patcher["OpenKleins.Patcher"]
        BepInEx["BepInEx<br/>(Windows)"]
        Melon["MelonLoader<br/>(Android)"]
        Runtime["PatcherRuntime"]
        

        BepInEx --> Runtime
        Melon --> Runtime
    end

    Game["Kleins<br/>Original Game"]
    Runtime <-->|"Harmony / Lua"| Game

    Client["OpenKleins.Client"]
    Runtime <-->|"commands / callbacks"| Client

    Server["OpenKleins.Server"]
    Model["OpenKleins.Model"]

    Melon -->|"create"| Server
    Client -->|"connect"| Server
    Client -->|"use"| Model
    Server -->|"use"| Model
```

## 构建

```powershell
$env:OPENKLEINS_REFERENCE_GAME = '<Windows 客户端目录，包含 BepInEx\interop>'
$env:MELON_LOADER_REFERENCE = '<包含 MelonLoader.dll 的目录>'
$env:OPENKLEINS_ANDROID_INTEROP = '<Android Il2Cpp interop 目录>'

dotnet publish OpenKleins.Server\OpenKleins.Server.csproj -c Release -f net10.0 -r win-x64
dotnet publish OpenKleins.Launcher\OpenKleins.Launcher.csproj -c Release -f net10.0-windows -r win-x64
dotnet build OpenKleins.Patcher.Melon\OpenKleins.Patcher.Melon.csproj -c Release
dotnet build OpenKleins.Patcher\OpenKleins.Patcher.csproj -c Release
```

## 安装与卸载

- [安装说明](https://github.com/kleins-community/OpenKleins-CSharp/wiki/Installation)
- [卸载说明](https://github.com/kleins-community/OpenKleins-CSharp/wiki/Uninstallation)

## 许可证

本项目采用 GPL-3.0 许可证授权

游戏内容和原项目归属说明见 [NOTICE.md](NOTICE.md)

第三方组件见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)
