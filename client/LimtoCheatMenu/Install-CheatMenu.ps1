# 把 LimtoCheatMenu.dll 安装到**实际运行实例**的 BepInEx 插件目录
#
# 用法：
#   .\Install-CheatMenu.ps1
#   .\Install-CheatMenu.ps1 -GameDir "D:\Steam\steamapps\common\Limbus Company"
#   .\Install-CheatMenu.ps1 -Uninstall
#
# 本机存在多个游戏副本，按下面顺序自动探测（命中即用）：
#   1) D:\Steam\steamapps\common\Limbus Company      ← Steam + PortableLethe（真实运行）
#   2) D:\逆向工程习题解\lc-schemacraft\testinstance  ← 开发/实验实例
#   3) D:\LetheLauncher-Distribution-7                ← 旧副本
# 装错实例的表现是"插件没生效"，但日志里也找不到——务必确认目标目录。

param(
    [string]$GameDir = '',
    [switch]$Uninstall
)

$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $here 'bin\Release\LimtoCheatMenu.dll'

$candidates = @(
    'D:\Steam\steamapps\common\Limbus Company',
    'D:\逆向工程习题解\lc-schemacraft\testinstance',
    'D:\LetheLauncher-Distribution-7'
)

function Resolve-GameDir {
    param([string]$explicit)
    if ($explicit) { return $explicit }
    foreach ($c in $candidates) {
        if (Test-Path (Join-Path $c 'BepInEx\core')) { return $c }
    }
    return $candidates[0]
}

$GameDir = Resolve-GameDir $GameDir
$plugins = Join-Path $GameDir 'BepInEx\plugins\LimtoCheatMenu'
$cfg = Join-Path $GameDir 'BepInEx\config\limto.cheatmenu.cfg'

if ($Uninstall) {
    foreach ($c in $candidates) {
        $p = Join-Path $c 'BepInEx\plugins\LimtoCheatMenu'
        if (Test-Path $p) {
            Remove-Item $p -Recurse -Force
            Write-Host "已卸载：$p" -ForegroundColor Yellow
        }
    }
    exit 0
}

if (-not (Test-Path $src)) {
    Write-Host "找不到 $src" -ForegroundColor Red
    Write-Host "请先构建："
    Write-Host "  .\toolchain\dotnet-sdk\dotnet.exe build .\mod\M1-CheatMenu\CheatMenu.csproj -c Release"
    exit 1
}

New-Item -ItemType Directory -Force -Path $plugins | Out-Null
Copy-Item $src (Join-Path $plugins 'LimtoCheatMenu.dll') -Force

# 首次安装时给一份保守配置：指向 PortableLethe 的 5180，先常显便于确认
if (-not (Test-Path $cfg)) {
    New-Item -ItemType Directory -Force -Path (Split-Path $cfg) | Out-Null
    @"
[General]

## 私服地址（PortableLethe 的 ServerPort，默认 5180）
ServerUrl = http://127.0.0.1:5180

## 呼出/隐藏面板的热键
Hotkey = F8

## true = 面板常显（首次确认可设 true）
AutoShow = false
"@ | Set-Content -LiteralPath $cfg -Encoding UTF8
    Write-Host "  已生成默认配置：$cfg"
}

Write-Host ""
Write-Host "===== 作弊菜单已安装 =====" -ForegroundColor Cyan
Write-Host "  目标实例: $GameDir"
Write-Host "  插件    : $plugins\LimtoCheatMenu.dll"
Write-Host "  配置    : $cfg"
Write-Host ""
Write-Host "  使用：" -ForegroundColor Green
Write-Host "    1) 启动页选「私服」（会拉起 PortableLethe 服务端，端口见 launcher.json 的 ServerPort）"
Write-Host "    2) 进游戏，按 F8；若热键无效，把 cfg 的 AutoShow 改成 true"
Write-Host "    3) 面板顶部的 ServerUrl 必须与服务端端口一致（默认 5180）"
Write-Host ""
Write-Host "  验证服务端：浏览器打开 http://127.0.0.1:5180/_cheat"
