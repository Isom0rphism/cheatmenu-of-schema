# 停止 TLS 抓包并还原系统代理（可选删除根证书）
param(
    [switch]$RemoveCert
)

$ErrorActionPreference = 'Continue'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $here
$stateFile = Join-Path $root 'logs\.capture-tls-state.json'
$confdir = 'C:\Users\Administrator\.mitmproxy'
$certFile = Join-Path $confdir 'mitmproxy-ca-cert.cer'

Write-Host "===== 停止 TLS 抓包 =====" -ForegroundColor Cyan

# 1) 停 mitmdump
Get-CimInstance Win32_Process | Where-Object { $_.Name -match 'mitmdump' } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force -EA SilentlyContinue; Write-Host "  已停止 mitmdump PID $($_.ProcessId)" }

# 2) 停游戏
Get-CimInstance Win32_Process | Where-Object { $_.Name -match 'LimbusCompany' } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force -EA SilentlyContinue; Write-Host "  已停止游戏 PID $($_.ProcessId)" }

# 3) 还原系统代理
$regPath = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Internet Settings'
if (Test-Path $stateFile) {
    $st = Get-Content -LiteralPath $stateFile -Raw -Encoding UTF8 | ConvertFrom-Json
    Set-ItemProperty -Path $regPath -Name ProxyEnable -Value ([int]$st.ProxyEnable)
    Set-ItemProperty -Path $regPath -Name ProxyServer -Value ([string]$st.ProxyServer)
    Set-ItemProperty -Path $regPath -Name ProxyOverride -Value ([string]$st.ProxyOverride)
    Write-Host "  系统代理已还原: Enable=$($st.ProxyEnable) Server=$($st.ProxyServer)" -ForegroundColor Green
    Remove-Item -LiteralPath $stateFile -Force
} else {
    Write-Host "  未找到状态文件，跳过代理还原" -ForegroundColor Yellow
}

try {
    $sig = @'
[DllImport("wininet.dll", SetLastError=true)]
public static extern bool InternetSetOption(IntPtr hInternet, int dwOption, IntPtr lpBuffer, int dwBufferLength);
'@
    $t = Add-Type -MemberDefinition $sig -Name WinInet2 -Namespace Cap -PassThru
    [void]$t::InternetSetOption([IntPtr]::Zero, 39, [IntPtr]::Zero, 0)
    [void]$t::InternetSetOption([IntPtr]::Zero, 37, [IntPtr]::Zero, 0)
} catch { }

# 4) 可选删除根证书
if ($RemoveCert -and (Test-Path $certFile)) {
    $thumb = (Get-PfxCertificate -FilePath $certFile).Thumbprint
    $removed = 0
    foreach ($store in @('Root')) {
        Get-ChildItem "Cert:\LocalMachine\$store","Cert:\CurrentUser\$store" -EA SilentlyContinue |
            Where-Object { $_.Thumbprint -eq $thumb } |
            ForEach-Object { Remove-Item $_.PSPath -Force -EA SilentlyContinue; $removed++ }
    }
    Write-Host "  已删除根证书（$removed 处，thumbprint=$thumb）" -ForegroundColor Green
}

# 5) 汇总
$outDir = Join-Path $root 'server\LC.Schemacraft.Host\bin\Release\net8.0\logs\mitm'
if (Test-Path $outDir) {
    $files = Get-ChildItem -LiteralPath $outDir -File -Filter '*.log' | Where-Object { $_.Name -notmatch 'mitm-(console|err)' }
    Write-Host ""
    Write-Host "  抓包产物: $($files.Count) 个 flow 文件" -ForegroundColor Green
    Write-Host "  目录: $outDir"
}
Write-Host ""
