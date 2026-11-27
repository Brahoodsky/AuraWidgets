param([switch]$NoLaunch)

$ErrorActionPreference = 'Stop'

$srcDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$installDir = Join-Path $env:LOCALAPPDATA 'AuraWidgets'
$exePath = Join-Path $installDir 'AuraWidgets.exe'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (-not (Test-Path $csc)) {
    throw "csc.exe bulunamadı: $csc"
}

Get-Process -Name 'AuraWidgets' -ErrorAction SilentlyContinue | ForEach-Object {
    Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue
}
Start-Sleep -Milliseconds 350

if (-not (Test-Path $installDir)) {
    New-Item -ItemType Directory -Path $installDir -Force | Out-Null
}

$fx = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$wpf = Join-Path $fx 'WPF'
$winmd = 'C:\Windows\System32\WinMetadata'

$refs = @(
    (Join-Path $wpf 'PresentationFramework.dll'),
    (Join-Path $wpf 'PresentationCore.dll'),
    (Join-Path $wpf 'WindowsBase.dll'),
    (Join-Path $fx 'System.Xaml.dll'),
    (Join-Path $fx 'System.Net.Http.dll'),
    (Join-Path $fx 'System.Web.Extensions.dll'),
    (Join-Path $fx 'System.Drawing.dll'),
    (Join-Path $fx 'System.Windows.Forms.dll'),
    (Join-Path $fx 'System.Runtime.dll'),
    (Join-Path $fx 'System.Threading.Tasks.dll'),
    (Join-Path $winmd 'Windows.Media.winmd'),
    (Join-Path $winmd 'Windows.Foundation.winmd'),
    (Join-Path $winmd 'Windows.Storage.winmd'),
    (Join-Path $winmd 'Windows.Graphics.winmd'),
    (Join-Path $winmd 'Windows.Globalization.winmd')
)

$csFiles = @(
    (Join-Path $srcDir 'Models.cs'),
    (Join-Path $srcDir 'ThemeManager.cs'),
    (Join-Path $srcDir 'NativeDesktop.cs'),
    (Join-Path $srcDir 'Services.cs'),
    (Join-Path $srcDir 'WidgetBase.cs'),
    (Join-Path $srcDir 'ToolsAndShare.cs'),
    (Join-Path $srcDir 'Assistant.cs'),
    (Join-Path $srcDir 'DynamicIslandWindow.cs'),
    (Join-Path $srcDir 'Program.cs')
)

$args = @(
    '/nologo',
    '/target:winexe',
    '/platform:x64',
    '/optimize+',
    '/codepage:65001',
    '/utf8output',
    "/out:$exePath"
)
foreach ($r in $refs) {
    $args += "/r:$r"
}
$args += $csFiles

Write-Host "Derleniyor: $exePath"
& $csc @args
if ($LASTEXITCODE -ne 0) {
    throw "Derleme başarısız oldu (ExitCode: $LASTEXITCODE)"
}

# Windows ile otomatik başlatma kaydı (HKCU)
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
Set-ItemProperty -Path $runKey -Name 'AuraWidgets' -Value "`"$exePath`""

# Başlat Menüsü kısayolu
$startMenuDir = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'
$lnkPath = Join-Path $startMenuDir 'AuraWidgets.lnk'
$wsh = New-Object -ComObject WScript.Shell
$shortcut = $wsh.CreateShortcut($lnkPath)
$shortcut.TargetPath = $exePath
$shortcut.WorkingDirectory = $installDir
$shortcut.Description = 'AuraWidgets - Estetik ve Kullanışlı Masaüstü Widgetleri'
$shortcut.Save()

if (-not $NoLaunch) {
    Write-Host "Başlatılıyor: $exePath"
    Start-Process -FilePath 'explorer.exe' -ArgumentList "`"$exePath`""
    Start-Sleep -Seconds 3

    $proc = Get-Process -Name 'AuraWidgets' -ErrorAction SilentlyContinue
    if ($proc) {
        Write-Host "AuraWidgets çalışıyor (PID: $($proc.Id), RAM: $([math]::Round($proc.WorkingSet64 / 1MB, 1)) MB)"
    } else {
        throw "AuraWidgets başlatılamadı!"
    }
} else {
    Write-Host "Derleme ve kurulum tamamlandı (-NoLaunch): $exePath"
}
