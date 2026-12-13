# 安装

## 1. 前置

- 已安装 **PortableLethe**：  
  <https://github.com/HZBHZB1234/PortableLethe>
- 游戏 BepInEx 6 已可用
- 服务端端口 `5180`

## 2. 用 Release 包安装

```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

或将以下目录复制到游戏根目录：

```text
BepInEx/plugins/LimtoCheatMenu/LimtoCheatMenu.dll
BepInEx/plugins/LimtoGiftFix.dll
PortableLethe/server/plugins/limto-schemacraft/
```

## 3. 配置

```text
BepInEx/config/limto.cheatmenu.cfg
```

```ini
[General]
ServerUrl = http://127.0.0.1:5180
Hotkey = F8
AutoShow = false
```

## 4. 启动顺序

1. 启动 PortableLethe；
2. 启动游戏；
3. 进入 Schemacraft；
4. 按 F8。

## 5. 更新

替换以下文件后重启：

```text
BepInEx/plugins/LimtoCheatMenu/LimtoCheatMenu.dll
BepInEx/plugins/LimtoGiftFix.dll
PortableLethe/server/plugins/limto-schemacraft/*
```

不要删除 `PortableLethe/server/data/limto/` 下的调试状态。

## 4. MD / MdPanel 与 Gacha

- MD / MdPanel 内容在仓库 `MD/`，使用 `MD/install-md.ps1` 单独安装。
- Gacha 修复源码/工具在仓库 `Gacha/`；不是本 cheat-only Release 的一部分。
