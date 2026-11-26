# Установщик Exile Strip / Exile Strip installer.
#   Установка:  install.cmd (двойной клик) или powershell -ExecutionPolicy Bypass -File install.ps1
#   Удаление:   uninstall.cmd в папке программы, или install.ps1 -Uninstall
# Файлы берутся из папки рядом с установщиком, а если их там нет, скачиваются с GitHub.

param(
  [string]$Dest = (Join-Path $env:LOCALAPPDATA 'Programs\ExileStrip'),
  [ValidateSet('', 'ru', 'en')][string]$Lang = '',
  [switch]$Uninstall,
  [switch]$NoShortcuts,
  [switch]$NoLaunch,
  [switch]$Quiet
)

$ErrorActionPreference = 'Stop'
$repoRaw  = 'https://raw.githubusercontent.com/GordeyGS/exile-strip/main'
$appFiles = 'exile-strip.ps1', 'exile-strip.vbs', 'install.ps1', 'README.md'
$dataDir  = Join-Path $env:LOCALAPPDATA 'ExileStrip'          # настройки, лог и профиль Edge
$settings = Join-Path $dataDir 'settings.json'
$desktopLnk = Join-Path ([Environment]::GetFolderPath('Desktop')) 'Exile Strip.lnk'
$menuLnk    = Join-Path ([Environment]::GetFolderPath('Programs')) 'Exile Strip.lnk'

$msg = @{
  ru = @{
    title = 'Установка Exile Strip'; win = 'Нужна Windows 10 или новее.'; edge = 'Внимание: Microsoft Edge не найден. Трекер WealthyExile работать не будет.'
    stop = 'Закрываю запущенную полосу...'; copy = 'Копирую файлы в'; download = 'Скачиваю с GitHub:'; settings = 'Язык сохранён.'
    shortcuts = 'Ярлыки: рабочий стол и меню «Пуск».'; done = 'Готово! Exile Strip установлен в'
    tip = 'В игре включите Options > Graphics > Mode: Windowed. Размер окна полоса выставит сама.'
    launch = 'Запустить сейчас? (Y/n)'; uninst = 'Удаляю Exile Strip...'; keep = 'Удалить и вход в WealthyExile, и настройки? (y/N)'
    removed = 'Exile Strip удалён.'; fail = 'Ошибка:'; press = 'Нажмите Enter, чтобы закрыть окно'
  }
  en = @{
    title = 'Exile Strip setup'; win = 'Windows 10 or newer is required.'; edge = 'Warning: Microsoft Edge not found. The WealthyExile tracker will not work.'
    stop = 'Closing the running strip...'; copy = 'Copying files to'; download = 'Downloading from GitHub:'; settings = 'Language saved.'
    shortcuts = 'Shortcuts: Desktop and Start menu.'; done = 'Done! Exile Strip is installed in'
    tip = 'In the game set Options > Graphics > Mode: Windowed. The strip sizes the window itself.'
    launch = 'Launch now? (Y/n)'; uninst = 'Removing Exile Strip...'; keep = 'Also remove the WealthyExile login and settings? (y/N)'
    removed = 'Exile Strip removed.'; fail = 'Error:'; press = 'Press Enter to close this window'
  }
}

function Ask([string]$prompt, [string]$default) {
  if ($Quiet) { return $default }
  try { $a = Read-Host $prompt } catch { return $default }
  if ([string]::IsNullOrWhiteSpace($a)) { $default } else { $a.Trim() }
}

# Язык: параметр, затем сохранённый, затем вопрос (по умолчанию по языку Windows).
if (-not $Lang -and (Test-Path $settings)) {
  try { $Lang = (Get-Content $settings -Raw | ConvertFrom-Json).lang } catch { }
}
if ($Lang -notin 'ru', 'en') {
  $guess = if ((Get-Culture).TwoLetterISOLanguageName -in 'ru', 'uk', 'be', 'kk') { '1' } else { '2' }
  $Lang = if ((Ask 'Язык / Language: 1 - Русский, 2 - English' $guess) -eq '2') { 'en' } else { 'ru' }
}
$t = $msg[$Lang]

function Stop-Strip {
  $procs = Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" -ErrorAction SilentlyContinue |
    Where-Object { $_.CommandLine -like '*exile-strip.ps1*' -and $_.ProcessId -ne $PID }
  if ($procs) {
    Write-Host $t.stop
    foreach ($p in $procs) { Stop-Process -Id $p.ProcessId -Force -ErrorAction SilentlyContinue }
  }
  # Окно WealthyExile (свой профиль Edge) тоже закрываем, чтобы новая полоса открыла его заново.
  Get-CimInstance Win32_Process -Filter "Name='msedge.exe'" -ErrorAction SilentlyContinue |
    Where-Object { $_.CommandLine -like '*ExileStrip*' -and $_.CommandLine -notlike '*--type=*' } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
  Start-Sleep -Milliseconds 500
}

function New-Shortcut([string]$path, [string]$vbs) {
  New-Item -ItemType Directory -Force (Split-Path $path) | Out-Null
  $s = (New-Object -ComObject WScript.Shell).CreateShortcut($path)
  $s.TargetPath = Join-Path $env:WINDIR 'System32\wscript.exe'
  $s.Arguments = "`"$vbs`""
  $s.WorkingDirectory = Split-Path $vbs
  $s.IconLocation = (Join-Path $env:WINDIR 'System32\shell32.dll') + ',43'
  $s.Description = 'Exile Strip'
  $s.Save()
}

try {
  Write-Host ''
  Write-Host "  $($t.title)" -ForegroundColor Yellow
  Write-Host ''

  if ($Uninstall) {
    Write-Host $t.uninst
    Stop-Strip
    Remove-Item $desktopLnk, $menuLnk -Force -ErrorAction SilentlyContinue
    if ((Ask $t.keep 'n') -match '^[yYдД]') { Remove-Item $dataDir -Recurse -Force -ErrorAction SilentlyContinue }
    # Папку программы удаляем последней: установщик может лежать в ней же.
    if (Test-Path $Dest) { Remove-Item $Dest -Recurse -Force -ErrorAction SilentlyContinue }
    Write-Host $t.removed -ForegroundColor Green
  } else {
    if ([Environment]::OSVersion.Version.Major -lt 10) { throw $t.win }
    $edge = @("${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe", "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe",
              "$env:LOCALAPPDATA\Microsoft\Edge\Application\msedge.exe") | Where-Object { $_ -and (Test-Path $_) }
    if (-not $edge) { Write-Host $t.edge -ForegroundColor DarkYellow }

    Stop-Strip
    New-Item -ItemType Directory -Force $Dest | Out-Null
    $here = $PSScriptRoot
    $local = $here -and (Test-Path (Join-Path $here 'exile-strip.ps1'))
    if ($local -and ((Resolve-Path $here).Path -ne (Resolve-Path $Dest).Path)) {
      Write-Host "$($t.copy) $Dest"
      foreach ($f in $appFiles) { $src = Join-Path $here $f; if (Test-Path $src) { Copy-Item $src $Dest -Force } }
    } elseif (-not $local) {
      [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
      foreach ($f in $appFiles) {
        Write-Host "$($t.download) $f"
        Invoke-WebRequest "$repoRaw/$f" -OutFile (Join-Path $Dest $f) -UseBasicParsing
      }
    }
    Get-ChildItem $Dest -File | Unblock-File

    # Удаление одним кликом.
    Set-Content (Join-Path $Dest 'uninstall.cmd') -Encoding ASCII -Value @(
      '@echo off',
      'powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1" -Uninstall')

    New-Item -ItemType Directory -Force $dataDir | Out-Null
    @{ lang = $Lang } | ConvertTo-Json | Set-Content $settings -Encoding UTF8
    Write-Host $t.settings

    $vbs = Join-Path $Dest 'exile-strip.vbs'
    if (-not $NoShortcuts) {
      New-Shortcut $desktopLnk $vbs
      New-Shortcut $menuLnk $vbs
      Write-Host $t.shortcuts
    }

    Write-Host ''
    Write-Host "$($t.done) $Dest" -ForegroundColor Green
    Write-Host $t.tip
    Write-Host ''
    if (-not $NoLaunch -and (Ask $t.launch 'y') -notmatch '^[nNнН]') {
      Start-Process (Join-Path $env:WINDIR 'System32\wscript.exe') -ArgumentList "`"$vbs`""
    }
  }
} catch {
  Write-Host "$($t.fail) $_" -ForegroundColor Red
  if (-not $Quiet) { Read-Host $t.press | Out-Null }
  exit 1
}
if (-not $Quiet) { Read-Host $t.press | Out-Null }
