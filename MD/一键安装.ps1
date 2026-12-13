# 一键安装：自动寻找 Limbus Company，调用同目录 install.ps1
# 用法（推荐）：
#   右键“使用 PowerShell 运行”
# 或：
#   powershell -ExecutionPolicy Bypass -File .\一键安装.ps1

param(
    [string]$GameDir = ""
)

$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$installer = Join-Path $here 'install.ps1'

function Fail($msg) {
    Write-Host ""
    Write-Host "  [失败] $msg" -ForegroundColor Red
    Write-Host ""
    Read-Host "按 Enter 退出"
    exit 1
}

Write-Host "=============================================="
Write-Host "  Schemacraft 作弊菜单 + MdPanel + 镜牢修复"
Write-Host "  一键安装"
Write-Host "=============================================="
Write-Host ""

if (-not (Test-Path $installer)) { Fail "包内缺少 install.ps1" }

# 未传 GameDir 时，先尝试常见路径；install.ps1 也会再自动搜索 Steam。
if (-not $GameDir) {
    $candidates = @(
        'D:\Steam\steamapps\common\Limbus Company',
        'C:\Program Files (x86)\Steam\steamapps\common\Limbus Company',
        'D:\SteamLibrary\steamapps\common\Limbus Company'
    )
    foreach ($c in $candidates) {
        if (Test-Path (Join-Path $c 'LimbusCompany.exe')) { $GameDir = $c; break }
    }
}

if ($GameDir) {
    Write-Host "  游戏目录: $GameDir" -ForegroundColor Green
    & $installer -GameDir $GameDir
} else {
    Write-Host "  未在常见路径找到游戏，交给安装器自动搜索 Steam..." -ForegroundColor Yellow
    & $installer
}

Write-Host ""
Write-Host "==============================================" -ForegroundColor Green
Write-Host "  安装流程结束。请完全退出游戏后重新启动。" -ForegroundColor Green
Write-Host "  - 作弊菜单: F8"
Write-Host "  - 镜牢控制台: 默认隐藏，按反引号键  / ~"
Write-Host "==============================================" -ForegroundColor Green
Read-Host "按 Enter 退出"
