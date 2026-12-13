# 安装 / 回滚

> 图文版见 `docs/安装教程.pdf`。

## 一键安装

1. 完全退出游戏；
2. 在解压目录运行：

```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

找不到游戏时：

```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1 `
  -GameDir "D:\Steam\steamapps\common\Limbus Company"
```

脚本会：

- 备份旧文件到 `backup-bundle-<时间>/`；
- 安装 LimtoCheatMenu / LimtoGiftFix；
- 安装 MdPanel + MdGiftGate + MdGiftIcon + MdNotice；
- 安装服务端 `limto-schemacraft` 与 `mdpanel-adapter`；
- 把 `ServerUrl` / `ServerRoot` 修正为 `http://127.0.0.1:5180`。

## 手动安装

覆盖到游戏根目录：

```
BepInEx\plugins\LimtoCheatMenu\LimtoCheatMenu.dll
BepInEx\plugins\LimtoGiftFix.dll
BepInEx\plugins\MdPanel.dll
BepInEx\plugins\MdGiftGate.dll
BepInEx\plugins\MdGiftIcon.dll
BepInEx\plugins\MdNotice.dll

PortableLethe\server\plugins\limto-schemacraft\
PortableLethe\server\plugins\mdpanel-adapter\
```

配置：

```ini
# BepInEx\config\limto.cheatmenu.cfg
[General]
ServerUrl = http://127.0.0.1:5180
```

```ini
# BepInEx\config\rog.mdpanel.cfg
[General]
ShowOnStart = false
ToggleKey = BackQuote
ServerRoot = http://127.0.0.1:5180
```

## 验证

重启游戏后，`BepInEx\LogOutput.log` 应出现：

```text
Loading [Schemacraft Cheat Menu 1.1.2]
作弊菜单已加载；服务端 = http://127.0.0.1:5180
Loading [镜牢控制台 1.0.1]
```

- 作弊菜单：F8
- 镜牢控制台：默认隐藏，按 `` ` / ~ ``（BackQuote）

## 回滚

删除本包新增的插件，或用 `backup-bundle-<时间>` 里的文件覆盖回去。
