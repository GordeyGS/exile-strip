# Собирает dist\ExileStrip.exe компилятором C#, который есть в любой Windows 10/11 (.NET Framework 4.x).
# Запуск: powershell -ExecutionPolicy Bypass -File build.ps1
param([string]$Out = (Join-Path $PSScriptRoot 'dist'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force $Out | Out-Null

# --- Значок: золотой ромб с тёмной серединой (тот же, что рисует программа в трее) ---
function C($hex) { [System.Drawing.ColorTranslator]::FromHtml($hex) }
function New-LogoPng([int]$size) {
  $bmp = New-Object System.Drawing.Bitmap $size, $size
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.SmoothingMode = 'AntiAlias'
  $c = $size / 2; $r = $size * 0.48
  $dia = { param($rr) [System.Drawing.PointF[]]@(
    (New-Object System.Drawing.PointF($c, ($c - $rr))), (New-Object System.Drawing.PointF(($c + $rr), $c)),
    (New-Object System.Drawing.PointF($c, ($c + $rr))), (New-Object System.Drawing.PointF(($c - $rr), $c))) }
  $all = New-Object System.Drawing.RectangleF(0, 0, $size, $size)
  $b = New-Object System.Drawing.Drawing2D.LinearGradientBrush($all, (C '#f6dc9c'), (C '#8a6428'), 90.0); $g.FillPolygon($b, (& $dia $r)); $b.Dispose()
  $b = New-Object System.Drawing.SolidBrush((C '#140d07')); $g.FillPolygon($b, (& $dia ($r * 0.66))); $b.Dispose()
  $b = New-Object System.Drawing.Drawing2D.LinearGradientBrush($all, (C '#fff0c8'), (C '#c8a050'), 90.0); $g.FillPolygon($b, (& $dia ($r * 0.3))); $b.Dispose()
  $p = New-Object System.Drawing.Pen((C '#2a1f12'), [math]::Max(1, $size / 32)); $g.DrawPolygon($p, (& $dia $r)); $p.Dispose()
  $g.Dispose()
  $ms = New-Object IO.MemoryStream
  $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
  , $ms.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = @(foreach ($s in $sizes) { , (New-LogoPng $s) })
$ico = Join-Path $Out 'exile-strip.ico'
$fs = [IO.File]::Create($ico); $bw = New-Object IO.BinaryWriter $fs
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
  $s = $sizes[$i]; $d = [byte]$(if ($s -ge 256) { 0 } else { $s })
  $bw.Write($d); $bw.Write($d); $bw.Write([byte]0); $bw.Write([byte]0)
  $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$images[$i].Length); $bw.Write([uint32]$offset)
  $offset += $images[$i].Length
}
foreach ($img in $images) { $bw.Write($img) }
$bw.Close()

# --- Компиляция ---
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { $csc = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe" }
$src = Join-Path $PSScriptRoot 'src'
$fw = Split-Path $csc
$wm = "$env:WINDIR\System32\WinMetadata"   # описания API Windows (медиа-сессии) есть в любой Windows 10/11
& $csc /nologo /target:winexe /optimize+ /codepage:65001 /platform:anycpu `
  "/out:$(Join-Path $Out 'ExileStrip.exe')" "/win32icon:$ico" "/win32manifest:$(Join-Path $src 'app.manifest')" `
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Management.dll /r:System.Web.Extensions.dll `
  /r:Microsoft.CSharp.dll /r:System.Core.dll "/r:$fw\System.Runtime.dll" `
  "/r:$wm\Windows.Foundation.winmd" "/r:$wm\Windows.Media.winmd" "/r:$wm\Windows.Storage.winmd" `
  (Join-Path $src '*.cs')
if ($LASTEXITCODE -ne 0) { throw "csc завершился с кодом $LASTEXITCODE" }
Get-Item (Join-Path $Out 'ExileStrip.exe') | Select-Object Name, Length, LastWriteTime
