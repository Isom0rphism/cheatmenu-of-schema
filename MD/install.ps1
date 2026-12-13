# LimtoCheatMenu + MdPanel bundle installer
# 用法：
#   powershell -ExecutionPolicy Bypass -File .\install.ps1
# 或：
#   powershell -ExecutionPolicy Bypass -File .\install.ps1 -GameDir "D:\Steam\steamapps\common\Limbus Company"
param(
    [string]$GameDir = ""
)

$ErrorActionPreference = 'Stop'
$pkg = $PSScriptRoot
$port = 5180
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$backup = Join-Path $GameDir "backup-bundle-$stamp"

function Write-Step($t) { Write-Host "`n== $t" -ForegroundColor Cyan }
function Ok($t) { Write-Host "  [OK] $t" -ForegroundColor Green }
function Warn($t) { Write-Host "  [WARN] $t" -ForegroundColor Yellow }
function Bad($t) { Write-Host "  [FAIL] $t" -ForegroundColor Red }

function Find-GameDir {
    if ($GameDir -and (Test-Path (Join-Path $GameDir 'LimbusCompany.exe'))) { return (Resolve-Path $GameDir).Path }
    if (Test-Path (Join-Path $PSScriptRoot 'LimbusCompany.exe')) { return $PSScriptRoot }
    try {
        $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -Name SteamPath -ErrorAction Stop).SteamPath
        $libs = @($steam)
        $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
        if (Test-Path $vdf) {
            foreach ($m in [regex]::Matches((Get-Content $vdf -Raw), '"path"\s+"([^"]+)"')) {
                $libs += $m.Groups[1].Value -replace '\\\\', '\'
            }
        }
        foreach ($lib in $libs) {
            $c = Join-Path $lib 'steamapps\common\Limbus Company'
            if (Test-Path (Join-Path $c 'LimbusCompany.exe')) { return $c }
        }
    } catch { }
    foreach ($c in @(
        'D:\Steam\steamapps\common\Limbus Company',
        'C:\Program Files (x86)\Steam\steamapps\common\Limbus Company',
        'D:\SteamLibrary\steamapps\common\Limbus Company'
    )) { if (Test-Path (Join-Path $c 'LimbusCompany.exe')) { return $c } }
    return $null
}

function Backup($path) {
    if (-not (Test-Path $path)) { return }
    $rel = $path.Substring($GameDir.Length).TrimStart('\')
    $dst = Join-Path $backup $rel
    New-Item -ItemType Directory -Force -Path (Split-Path $dst -Parent) | Out-Null
    Copy-Item $path $dst -Force
}

function Copy-Pkg($rel) {
    $src = Join-Path $pkg $rel
    $dst = Join-Path $GameDir $rel
    if (-not (Test-Path $src)) { Bad "包内缺少 $rel"; return }
    New-Item -ItemType Directory -Force -Path (Split-Path $dst -Parent) | Out-Null
    Backup $dst
    Copy-Item $src $dst -Force
    Ok "$rel"
}

function Set-Ini($path, $section, $key, $value) {
    if (-not (Test-Path $path)) {
        $tpl = Join-Path $pkg "BepInEx\config\$(Split-Path $path -Leaf)"
        if (Test-Path $tpl) { Copy-Item $tpl $path -Force; return }
        New-Item -ItemType Directory -Force -Path (Split-Path $path -Parent) | Out-Null
        Set-Content $path -Encoding UTF8 -Value @("[$section]", "$key = $value", "")
        return
    }
    $lines = @(Get-Content $path -Encoding UTF8)
    $sec = -1; $done = $false
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match '^\s*\[(.+?)\]\s*$' -and $matches[1] -eq $section) { $sec = $i }
        if ($sec -ge 0 -and $lines[$i] -match "^\s*$([regex]::Escape($key))\s*=") {
            $lines[$i] = "$key = $value"; $done = $true
        }
    }
    if (-not $done) {
        if ($sec -ge 0) { $lines = @($lines[0..$sec]) + @("$key = $value") + @($lines[($sec+1)..($lines.Count-1)]) }
        else { $lines += @('', "[$section]", "$key = $value") }
    }
    Set-Content $path -Encoding UTF8 -Value $lines
}

Write-Host "=============================================="
Write-Host " LimtoCheatMenu + 镜牢控制台 安装"
Write-Host "=============================================="
$game = Find-GameDir
if (-not $game) { Bad "找不到游戏，请加 -GameDir `"游戏根目录`""; exit 1 }
$GameDir = $game
Write-Host "  游戏目录: $game"

if (-not (Test-Path (Join-Path $game 'BepInEx'))) { Bad "没有 BepInEx"; exit 1 }
if (-not (Test-Path (Join-Path $game 'PortableLethe\server'))) { Bad "没有 PortableLethe\server"; exit 1 }

Write-Step "1) 安装客户端插件"
Copy-Pkg 'BepInEx\plugins\LimtoCheatMenu\LimtoCheatMenu.dll'
Copy-Pkg 'BepInEx\plugins\LimtoGiftFix.dll'
Copy-Pkg 'BepInEx\plugins\MdPanel.dll'
Copy-Pkg 'BepInEx\plugins\MdGiftGate.dll'
Copy-Pkg 'BepInEx\plugins\MdGiftIcon.dll'
Copy-Pkg 'BepInEx\plugins\MdThemeNames.dll'
Copy-Pkg 'BepInEx\plugins\MdNotice.dll'

Write-Step "2) 安装服务端插件"
$serverFiles = @(
    'PortableLethe\server\plugins\limto-schemacraft\plugin.json',
    'PortableLethe\server\plugins\limto-schemacraft\OpenLethe.LimtoSchemaCraft.dll',
    'PortableLethe\server\plugins\limto-schemacraft\LimtoSchemaCraft.Core.dll',
    'PortableLethe\server\plugins\mdpanel-adapter\plugin.json',
    'PortableLethe\server\plugins\mdpanel-adapter\MdPanelAdapter.dll'
)
foreach ($f in $serverFiles) { Copy-Pkg $f }

Write-Step "3) 安装镜牢事件/商店静态表"
$staticSrc = Join-Path $pkg 'PortableLethe\static\StaticData\static-data'
$staticDst = Join-Path $game 'PortableLethe\static\StaticData\static-data'
if (Test-Path $staticSrc) {
    $staticDirs = @(
        'abnormality-event','battle-mirrordungeon','mirrordungeon',
        'mirrordungeon-acquire-cost-in-battle','mirrordungeon-battle-reward-case-group',
        'mirrordungeon-constraint','mirrordungeon-egogift-droppool',
        'mirrordungeon-encounterinfo','mirrordungeon-generatenodepool',
        'mirrordungeon-global-encounterinfo','mirrordungeon-start-buffs',
        'mirrordungeon-theme-floor','mirror-dungeon-common-data',
        'mirror-dungeon-egogift-observation-data','mirror-dungeon-rental-formation',
        'event','dungeonEvent','ego-gift-mirrordungeon'
    )
    $copied = 0
    foreach ($dir in $staticDirs) {
        $srcDir = Join-Path $staticSrc $dir
        if (-not (Test-Path $srcDir)) { continue }
        Get-ChildItem $srcDir -Recurse -File | ForEach-Object {
            $rel = $_.FullName.Substring($staticSrc.Length).TrimStart('\')
            $target = Join-Path $staticDst $rel
            New-Item -ItemType Directory -Force -Path (Split-Path $target -Parent) | Out-Null
            Backup $target
            Copy-Item $_.FullName $target -Force
            $copied++
        }
    }
    Ok "镜牢静态表 $copied 个文件（事件/商店/主题/战斗）"
} else {
    Warn "包内没有镜牢静态表，跳过"
}

Write-Step "4) 修正端口配置"
$cheatCfg = Join-Path $game 'BepInEx\config\limto.cheatmenu.cfg'
$mdCfg = Join-Path $game 'BepInEx\config\rog.mdpanel.cfg'
Backup $cheatCfg
Backup $mdCfg
Set-Ini $cheatCfg 'General' 'ServerUrl' "http://127.0.0.1:$port"
Set-Ini $mdCfg 'General' 'ServerRoot' "http://127.0.0.1:$port"
Set-Ini $mdCfg 'General' 'ToggleKey' 'BackQuote'
Ok "作弊菜单 / 镜牢控制台均指向 http://127.0.0.1:$port"
if (Test-Path $cheatCfg) { Ok "limto.cheatmenu.cfg: " + (Select-String -Path $cheatCfg -Pattern '^ServerUrl' | Select-Object -First 1).Line }
if (Test-Path $mdCfg) { Ok "rog.mdpanel.cfg: " + (Select-String -Path $mdCfg -Pattern '^ServerRoot' | Select-Object -First 1).Line }

Write-Step "5) 检查"
if (Test-Path (Join-Path $game 'BepInEx\plugins\MdPanel.dll')) { Ok 'MdPanel.dll 已安装' } else { Bad 'MdPanel.dll 缺失' }
if (Test-Path (Join-Path $game 'PortableLethe\server\plugins\limto-schemacraft\OpenLethe.LimtoSchemaCraft.dll')) { Ok '服务端 _probe 插件已安装' } else { Bad '服务端插件缺失' }

Write-Host "`n=============================================="
Write-Host " 安装完成。请完全退出游戏后重新启动。"
Write-Host " - 作弊菜单: F8"
Write-Host " - 镜牢控制台: 默认隐藏，按反引号键  / ~"
Write-Host " - 备份目录: $backup"
Write-Host " - 若失败，发 BepInEx\LogOutput.log + PortableLethe\logs\server.log"
Write-Host "=============================================="
