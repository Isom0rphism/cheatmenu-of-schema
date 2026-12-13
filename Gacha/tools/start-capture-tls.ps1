# 用 mitmproxy 做 TLS 抓包：抓游戏真实请求与响应
#
# 口径（本项目统一）：
#   本地服   = 我们自己写的 LC.Schemacraft.Host（抓包时不参与）
#   私服     = Lethe 团队版本（D:\LetheLauncher-Distribution-7）
#   官服     = Project Moon 官方正版（D:\Steam\steamapps\common\Limbus Company）
#
# 两个抓包目标（-Target）：
#   official  官服（A-3 用）——抓 Project Moon 官方服务器的真实玩法契约
#   private   私服（A-2 曾用）——抓 Lethe 服务端响应
#
# 原理：不改任何配置，让游戏/浏览器照常直连，mitmproxy 在中间解密记录。
#       因此登录流程完全真实，不会破坏任何跨站耦合。
#
# 用法：
#   .\start-capture-tls.ps1                 抓官服（默认）
#   .\start-capture-tls.ps1 -Target private 抓私服
#   .\stop-capture-tls.ps1                  停止并还原（含可选删证书）

param(
    [int]$Port = 8888,
    [switch]$SkipCert,
    [ValidateSet('official', 'private')]
    [string]$Target = 'official'
)

$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $here
$scripts = "C:\Users\Administrator\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\python\Scripts"
$mitmdump = Join-Path $scripts 'mitmdump.exe'
$confdir = 'C:\Users\Administrator\.mitmproxy'
$certFile = Join-Path $confdir 'mitmproxy-ca-cert.cer'
$outDir = Join-Path $root 'server\LC.Schemacraft.Host\bin\Release\net8.0\logs\mitm'
$addon = Join-Path $here 'mitm_capture.py'
$stateFile = Join-Path $root 'logs\.capture-tls-state.json'

$officialDir = 'D:\Steam\steamapps\common\Limbus Company'
$officialExe = Join-Path $officialDir 'LimbusCompany.exe'
$privateDir = 'D:\LetheLauncher-Distribution-7'
$privateExe = Join-Path $privateDir 'LimbusCompany.exe'

if ($Target -eq 'official') {
    Write-Host "===== TLS 抓包模式（目标：官服）=====" -ForegroundColor Magenta
} else {
    Write-Host "===== TLS 抓包模式（目标：私服）=====" -ForegroundColor Magenta
}

if (-not (Test-Path $mitmdump)) {
    Write-Host "找不到 mitmdump.exe: $mitmdump" -ForegroundColor Red
    Write-Host "请先运行: python -m pip install mitmproxy" -ForegroundColor Yellow
    exit 1
}

# ---------- 1) 停止本地服与游戏 ----------
Get-CimInstance Win32_Process |
    Where-Object { $_.Name -eq 'dotnet.exe' -and $_.CommandLine -match 'LC\.Schemacraft\.Host' } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force -EA SilentlyContinue; Write-Host "  已停止本地服 PID $($_.ProcessId)" }
Get-CimInstance Win32_Process | Where-Object { $_.Name -match 'LimbusCompany' } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force -EA SilentlyContinue; Write-Host "  已停止游戏 PID $($_.ProcessId)" }
Start-Sleep -Milliseconds 800

# ---------- 2) 校验抓包目标 ----------
if ($Target -eq 'official') {
    # 官服客户端必须干净：任何注入都会让流量改道，抓到的东西就不是官服了
    if (-not (Test-Path $officialExe)) {
        Write-Host "  [失败] 找不到官服客户端：$officialExe" -ForegroundColor Red
        exit 1
    }
    Write-Host "  官服客户端: $officialExe" -ForegroundColor Green

    $dirty = @()
    foreach ($n in @('BepInEx', 'winhttp.dll', 'doorstop_config.ini', '.doorstop_version')) {
        if (Test-Path (Join-Path $officialDir $n)) { $dirty += $n }
    }
    if ($dirty.Count -gt 0) {
        Write-Host ("  [失败] 官服客户端被注入：" + ($dirty -join ', ')) -ForegroundColor Red
        Write-Host "         这样抓到的不是官服流量，请先清理" -ForegroundColor Yellow
        exit 1
    }
    Write-Host "  官服客户端干净（无 BepInEx / Lethe / doorstop）" -ForegroundColor Green

    # 私服客户端不能同时开，否则流量会混
    $privRunning = Get-CimInstance Win32_Process -EA SilentlyContinue |
        Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith($privateDir, 'OrdinalIgnoreCase') }
    if ($privRunning) {
        Write-Host "  [失败] 私服客户端在运行，请先关闭（否则流量会混）" -ForegroundColor Red
        exit 1
    }
    Write-Host "  私服客户端未运行" -ForegroundColor Green
} else {
    # 私服：确认 ServerRoot 指向私服服务端
    $cfg = Join-Path $privateDir 'BepInEx\config\Lethe.cfg'
    if (Test-Path $cfg) {
        $line = (Select-String -LiteralPath $cfg -Pattern '^ServerRoot').Line
        Write-Host "  私服 $line"
        if ($line -notmatch 'api\.lethelc\.site') {
            Write-Host "  [警告] 私服 ServerRoot 未指向私服服务端，抓包目标可能不对" -ForegroundColor Yellow
            Write-Host "         用 .\tools\a2-env.ps1 -Restore 可还原" -ForegroundColor Gray
        }
    }
    if (-not (Test-Path $privateExe)) {
        Write-Host "  [失败] 找不到私服客户端：$privateExe" -ForegroundColor Red
        exit 1
    }
}

# ---------- 3) 准备输出目录 ----------
if (Test-Path $outDir) { Remove-Item $outDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

# ---------- 4) 安装根证书 ----------
if (-not $SkipCert) {
    if (-not (Test-Path $certFile)) {
        Write-Host "  生成根证书..." -ForegroundColor Gray
        $p0 = Start-Process -FilePath $mitmdump -ArgumentList @('--listen-port', '8899', '--set', "confdir=$confdir") -PassThru -WindowStyle Hidden
        Start-Sleep -Seconds 5
        Stop-Process -Id $p0.Id -Force -EA SilentlyContinue
    }
    if (Test-Path $certFile) {
        $thumb = (Get-PfxCertificate -FilePath $certFile).Thumbprint
        $inRoot = Get-ChildItem Cert:\LocalMachine\Root, Cert:\CurrentUser\Root -EA SilentlyContinue |
                  Where-Object { $_.Thumbprint -eq $thumb }
        if ($inRoot) {
            Write-Host "  根证书已在受信任存储（$thumb）" -ForegroundColor Green
        } else {
            Write-Host "  正在导入根证书到【受信任的根证书颁发机构】..." -ForegroundColor Yellow
            $r = Start-Process -FilePath 'certutil.exe' -ArgumentList @('-addstore', '-f', 'Root', $certFile) -Wait -PassThru -WindowStyle Hidden
            if ($r.ExitCode -eq 0) {
                Write-Host "  [OK] 根证书已导入（需要管理员权限，已完成）" -ForegroundColor Green
            } else {
                Write-Host "  [失败] certutil 退出码 $($r.ExitCode)，请以管理员身份重试" -ForegroundColor Red
            }
        }
    } else {
        Write-Host "  [失败] 未能生成根证书" -ForegroundColor Red
    }
}

# ---------- 5) 记录原系统代理并改为 mitmproxy ----------
$regPath = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Internet Settings'
$prev = Get-ItemProperty -Path $regPath
$state = @{
    ProxyEnable = [int]$prev.ProxyEnable
    ProxyServer = [string]$prev.ProxyServer
    ProxyOverride = [string]$prev.ProxyOverride
    Port = $Port
    Target = $Target
    StartedAt = (Get-Date).ToString('s')
}
New-Item -ItemType Directory -Force -Path (Split-Path $stateFile -Parent) | Out-Null
$state | ConvertTo-Json | Set-Content -LiteralPath $stateFile -Encoding UTF8

Set-ItemProperty -Path $regPath -Name ProxyEnable -Value 1
Set-ItemProperty -Path $regPath -Name ProxyServer -Value "127.0.0.1:$Port"
Set-ItemProperty -Path $regPath -Name ProxyOverride -Value ''
Write-Host "  系统代理 → 127.0.0.1:$Port（原值已记录）" -ForegroundColor Green

try {
    $sig = @'
[DllImport("wininet.dll", SetLastError=true)]
public static extern bool InternetSetOption(IntPtr hInternet, int dwOption, IntPtr lpBuffer, int dwBufferLength);
'@
    $t = Add-Type -MemberDefinition $sig -Name WinInet -Namespace Cap -PassThru
    [void]$t::InternetSetOption([IntPtr]::Zero, 39, [IntPtr]::Zero, 0)
    [void]$t::InternetSetOption([IntPtr]::Zero, 37, [IntPtr]::Zero, 0)
    Write-Host "  已通知系统刷新代理设置" -ForegroundColor Gray
} catch {
    Write-Host "  （未能通知 WinINET，可能需要重启游戏/浏览器才生效）" -ForegroundColor Yellow
}

# ---------- 6) 启动 mitmdump ----------
$env:MITM_OUT = $outDir

# 探测上游代理：mitmproxy 若直连外网，会绕开用户的分流规则，
# 导致大资源下载失败（游戏报"网络不稳定"）。有代理就串联。
$upstreamProxy = $null
foreach ($cand in @(7890, 7891, 7897, 1080, 10809, 2080)) {
    if (Get-NetTCPConnection -LocalPort $cand -State Listen -EA SilentlyContinue) {
        $upstreamProxy = "http://127.0.0.1:$cand"
        break
    }
}

$args = @(
    '--listen-port', "$Port",
    '--set', "confdir=$confdir",
    '--set', 'connection_strategy=lazy',
    '--set', 'stream_large_bodies=1m',
    '-s', $addon,
    '-w', (Join-Path $outDir 'flows.mitm')
)
if ($upstreamProxy) {
    $args += @('--mode', "upstream:$upstreamProxy")
    Write-Host "  上游代理: $upstreamProxy（出站交回本机代理，与平时分流一致）" -ForegroundColor Green
} else {
    Write-Host "  [警告] 未探测到本机代理，mitmproxy 将直连外网" -ForegroundColor Yellow
    Write-Host "         若游戏报「网络不稳定」，请先开代理再重跑本脚本" -ForegroundColor Yellow
}

$logFile = Join-Path $outDir 'mitm-console.log'
$proc = Start-Process -FilePath $mitmdump -ArgumentList $args -PassThru -WindowStyle Hidden `
    -RedirectStandardOutput $logFile -RedirectStandardError (Join-Path $outDir 'mitm-err.log')
Start-Sleep -Seconds 3

$ok = $false
for ($i = 0; $i -lt 10; $i++) {
    if (Get-NetTCPConnection -LocalPort $Port -State Listen -EA SilentlyContinue) { $ok = $true; break }
    Start-Sleep -Milliseconds 500
}
if (-not $ok) {
    Write-Host "  [失败] mitmdump 未监听 $Port，见 $logFile" -ForegroundColor Red
    exit 1
}
Write-Host "  [OK] mitmdump 已启动（PID $($proc.Id)，端口 $Port）" -ForegroundColor Green

Write-Host ""
Write-Host "============================================================" -ForegroundColor Cyan
if ($Target -eq 'official') {
    Write-Host " 现在【双击】启动官服客户端：" -ForegroundColor Yellow
    Write-Host "   $officialExe" -ForegroundColor White
    Write-Host ""
    Write-Host " ⚠ 不要启动私服客户端（$privateExe）" -ForegroundColor Gray
    Write-Host ""
    Write-Host " 操作顺序（照 A3-抓包SOP.md 第 4 节）：" -ForegroundColor Yellow
    Write-Host "   1. 登录 → 主界面"
    Write-Host "   2. 找到 Schemacraft 的 Entry 入口 → 进入"
    Write-Host "   3. 队伍配置：先点【随机队伍】，再改【手动构建】调整 1-2 个角色"
    Write-Host "   4. 进入地图 → 掷骰 → BATTLE 节点打完 → 领奖"
    Write-Host "   5. EVENT 节点走完 → 遭遇节点打完 → BOSS 打完"
    Write-Host "   6. 走完这一局 → 结算 → 退出游戏"
} else {
    Write-Host " 现在【双击】启动私服客户端：" -ForegroundColor Yellow
    Write-Host "   $privateExe" -ForegroundColor White
    Write-Host ""
    Write-Host " 按正常流程：登录 → 主界面 → 驾驶席 → Schemacraft → 退出"
}
Write-Host ""
Write-Host " 抓包产物：" -ForegroundColor Yellow
Write-Host "   $outDir" -ForegroundColor Gray
Write-Host ""
Write-Host " 完成后执行：" -ForegroundColor Yellow
Write-Host "   .\tools\stop-capture-tls.ps1" -ForegroundColor White
Write-Host "   然后判定：" -ForegroundColor Yellow
if ($Target -eq 'official') {
    Write-Host "   python tools\a3-smoke-check.py --keyword Mirror" -ForegroundColor White
    Write-Host "   （正式抓整局后可去掉 --keyword）" -ForegroundColor Gray
} else {
    Write-Host "  （A-2 时代流程，略）" -ForegroundColor Gray
}
Write-Host "============================================================" -ForegroundColor Cyan
