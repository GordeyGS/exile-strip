# Чёрная панель под окном Path of Exile: слева часы, секундомер и кнопки, справа трекер WealthyExile.
# Сама встаёт под окно игры и следует за ним. Закрыть: кнопка «Закрыть» или Esc.

$logFile = Join-Path $env:LOCALAPPDATA 'ExileStrip\strip.log'
New-Item -ItemType Directory -Force (Split-Path $logFile) | Out-Null
Add-Content $logFile "$(Get-Date -Format s) start (pid $PID)"
trap { Add-Content $logFile "$(Get-Date -Format s) ERROR: $_`n$($_.ScriptStackTrace)"; break }

# --- Только одна полоса: новый запуск закрывает старый ---
# Две полосы сразу перетягивают окно WealthyExile друг к другу, и оно мигает.
$mutex = New-Object System.Threading.Mutex($false, 'Local\ExileStrip')
$owned = $false
try { $owned = $mutex.WaitOne(0) } catch [System.Threading.AbandonedMutexException] { $owned = $true }
if (-not $owned) {
  Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" -ErrorAction SilentlyContinue |
    Where-Object { $_.CommandLine -like '*exile-strip.ps1*' -and $_.ProcessId -ne $PID } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
  try { $owned = $mutex.WaitOne(5000) } catch [System.Threading.AbandonedMutexException] { $owned = $true }
  if (-not $owned) { Add-Content $logFile "$(Get-Date -Format s) другая полоса не закрылась, выхожу"; exit }
}

# --- Язык: ru / en, хранится в settings.json рядом с логом ---
$settingsFile = Join-Path $env:LOCALAPPDATA 'ExileStrip\settings.json'
$script:lang = 'ru'
if (Test-Path $settingsFile) {
  try { $saved = Get-Content $settingsFile -Raw | ConvertFrom-Json; if ($saved.lang -in 'ru', 'en') { $script:lang = $saved.lang } } catch { }
}
$texts = @{
  ru = @{ time = 'ВРЕМЯ'; sw = 'СЕКУНДОМЕР'; start = 'Старт'; pause = 'Пауза'; reset = 'Сброс'; refresh = 'Обновить график'
          close = 'Закрыть'; opening = 'Открываю...'; syncing = 'Синхронизирую...'; limited = 'Лимит сайта, позже'
          nobtn = 'Кнопка не найдена'; noedge = 'Нет связи с Edge'; windowed = 'В игре включите Mode: Windowed' }
  en = @{ time = 'TIME'; sw = 'STOPWATCH'; start = 'Start'; pause = 'Pause'; reset = 'Reset'; refresh = 'Refresh chart'
          close = 'Close'; opening = 'Opening...'; syncing = 'Syncing...'; limited = 'Rate limited, try later'
          nobtn = 'Button not found'; noedge = 'No link to Edge'; windowed = 'Set game Mode to Windowed' }
}
function L([string]$key) { $texts[$script:lang][$key] }

Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class W {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
  [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int hh, uint f);
  [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int hh, bool repaint);
  [DllImport("user32.dll")] public static extern IntPtr SetParent(IntPtr h, IntPtr parent);
  [DllImport("user32.dll")] public static extern IntPtr GetParent(IntPtr h);
  [DllImport("user32.dll")] public static extern int SetWindowRgn(IntPtr h, IntPtr rgn, bool redraw);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);

  const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
  const int FRAME = 0x00C00000 | 0x00040000 | 0x00080000 | 0x00020000 | 0x00010000;

  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
  [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
  [DllImport("user32.dll")] public static extern bool AdjustWindowRectEx(ref RECT r, int style, bool menu, int ex);
  [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);

  // Вписывает КЛИЕНТСКУЮ область игры (то, что она рисует) ровно в прямоугольник x,y,w,hh.
  // Рамку и заголовок не снимаем: если их убрать снаружи, PoE считает размер окна вместе с рамкой
  // (например 1926x850 вместо 1920x799) и растягивает картинку — получается мыло.
  // Вместо этого окно ставится так, что заголовок и боковые рамки уходят за край экрана,
  // а нижнюю рамку закрывает полоса. true, если окно уже стоит ровно там.
  public static bool FitGame(IntPtr h, int x, int y, int w, int hh) {
    int s = GetWindowLong(h, GWL_STYLE);
    uint f = 0x0004 | 0x0010;
    if ((s & 0x00C00000) == 0) {
      // Рамку сняла старая версия полосы: возвращаем обычное оконное оформление.
      s = (s & ~unchecked((int)0x80000000)) | FRAME;
      SetWindowLong(h, GWL_STYLE, s);
      f |= 0x0020;
    }
    RECT c; GetClientRect(h, out c);
    POINT p = new POINT(); ClientToScreen(h, ref p);
    if ((f & 0x0020) == 0 && p.X == x && p.Y == y && c.R == w && c.B == hh) return true;
    RECT r = new RECT { L = x, T = y, R = x + w, B = y + hh };
    AdjustWindowRectEx(ref r, s, false, GetWindowLong(h, GWL_EXSTYLE));
    int round = 1; DwmSetWindowAttribute(h, 33, ref round, 4);   // Windows 11: без скруглённых углов
    SetWindowPos(h, IntPtr.Zero, r.L, r.T, r.R - r.L, r.B - r.T, f);
    return false;
  }

  // Делает окно Edge дочерним окном полосы. Заголовок, который Edge рисует сам,
  // уходит выше края контейнера (на cut пикселей) и обрезается.
  public static void Embed(IntPtr h, IntPtr parent, int w, int hh, int cut) {
    if (GetParent(h) != parent) {
      int s = GetWindowLong(h, GWL_STYLE);
      s = (s & ~(unchecked((int)0x80000000) | FRAME)) | 0x40000000;   // без WS_POPUP и рамки, с WS_CHILD
      SetWindowLong(h, GWL_STYLE, s);
      SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) & ~0x8); // не topmost
      SetWindowRgn(h, IntPtr.Zero, true);
      SetParent(h, parent);
      MoveWindow(h, 0, -cut, w, hh + cut, true);
      return;
    }
    RECT r; GetWindowRect(h, out r);
    if (r.R - r.L != w || r.B - r.T != hh + cut) MoveWindow(h, 0, -cut, w, hh + cut, true);
  }

  // Возвращает окно на рабочий стол и закрывает его.
  public static void Release(IntPtr h) {
    if (!IsWindow(h)) return;
    SetParent(h, IntPtr.Zero);
    PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero);
  }
}
"@
[W]::SetProcessDPIAware() | Out-Null
[System.Windows.Forms.Application]::EnableVisualStyles()

# --- Палитра в духе PoE: почти чёрный с бронзой, золото, пергамент ---
function C($hex) { [System.Drawing.ColorTranslator]::FromHtml($hex) }
$black     = C '#000000'
$bgTop     = C '#15100b'
$bgBottom  = C '#050403'
$bronze    = C '#5c4523'
$bronzeDk  = C '#2a1f12'
$gold      = C '#c8a050'
$goldLight = C '#f0d495'
$parchment = C '#a8946a'
$serif     = 'Palatino Linotype'

$form = New-Object System.Windows.Forms.Form
$form.Text = 'Exile Strip'
$form.FormBorderStyle = 'None'
$form.BackColor = $black
$form.StartPosition = 'Manual'
$form.KeyPreview = $true
$form.TopMost = $true
$form.GetType().GetProperty('DoubleBuffered', [Reflection.BindingFlags]'NonPublic,Instance').SetValue($form, $true, $null)
$form.Add_KeyDown({ if ($_.KeyCode -eq 'Escape') { $form.Close() } })

function New-Label($text, $size, $color, $style = 'Regular') {
  $l = New-Object System.Windows.Forms.Label
  $l.Text = $text
  $l.ForeColor = $color
  $l.BackColor = [System.Drawing.Color]::Transparent
  $l.Font = New-Object System.Drawing.Font($serif, $size, [System.Drawing.FontStyle]$style)
  $l.AutoSize = $false
  $l.TextAlign = 'MiddleCenter'
  $form.Controls.Add($l)
  $l
}

# Ромб-заклёпка, как на рамках в интерфейсе игры.
function Draw-Gem($g, $x, $y, $r, $fill, $edge) {
  $pts = [System.Drawing.PointF[]]@(
    (New-Object System.Drawing.PointF($x, ($y - $r))), (New-Object System.Drawing.PointF(($x + $r), $y)),
    (New-Object System.Drawing.PointF($x, ($y + $r))), (New-Object System.Drawing.PointF(($x - $r), $y)))
  $b = New-Object System.Drawing.SolidBrush($fill); $g.FillPolygon($b, $pts); $b.Dispose()
  $p = New-Object System.Drawing.Pen($edge, (T 1)); $g.DrawPolygon($p, $pts); $p.Dispose()
}

# Толщина линии и размер ромба растут вместе с колонкой (на 4K при 150% линии в 1,5 раза толще).
function T($v) { [single][math]::Max(1, [math]::Round($v * $script:k)) }

# Двойная рамка: тёмная бронза снаружи, золото внутри, ромбы по углам.
function Draw-Frame($g, [System.Drawing.Rectangle]$r) {
  $outer = New-Object System.Drawing.Pen($bronze, (T 2))
  $inner = New-Object System.Drawing.Pen((C '#7a5f30'), (T 1))
  $g.DrawRectangle($outer, $r)
  $in = S 4
  $g.DrawRectangle($inner, (New-Object System.Drawing.Rectangle(($r.X + $in), ($r.Y + $in), ($r.Width - 2 * $in), ($r.Height - 2 * $in))))
  $outer.Dispose(); $inner.Dispose()
  foreach ($pt in @(@($r.Left, $r.Top), @($r.Right, $r.Top), @($r.Left, $r.Bottom), @($r.Right, $r.Bottom))) {
    Draw-Gem $g $pt[0] $pt[1] (T 5) $bronzeDk $gold
  }
}

# Горизонтальный разделитель, угасающий к краям, с ромбом в центре.
function Draw-Divider($g, $x1, $x2, $y) {
  $th = [int](T 2)
  $rect = New-Object System.Drawing.Rectangle($x1, ($y - [int]($th / 2)), ($x2 - $x1), $th)
  $lg = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, $bronzeDk, $bronzeDk, 0.0)
  $blend = New-Object System.Drawing.Drawing2D.ColorBlend
  $blend.Colors = [System.Drawing.Color[]]@($bronzeDk, $gold, $bronzeDk)
  $blend.Positions = [single[]]@(0, 0.5, 1)
  $lg.InterpolationColors = $blend
  $g.FillRectangle($lg, $rect); $lg.Dispose()
  Draw-Gem $g (($x1 + $x2) / 2) $y (T 4) $bronzeDk $goldLight
}

$form.Add_Paint({
  $g = $_.Graphics
  $g.SmoothingMode = 'AntiAlias'
  $cs = $form.ClientSize
  if ($cs.Width -le 0 -or $cs.Height -le 0) { return }
  $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush((New-Object System.Drawing.Rectangle(0, 0, $cs.Width, $cs.Height)), $bgTop, $bgBottom, 90.0)
  $g.FillRectangle($bg, 0, 0, $cs.Width, $cs.Height); $bg.Dispose()
  # Золотая кайма по верху, на стыке с игрой.
  Draw-Divider $g 0 $cs.Width 1
  # Рамка левой колонки и разделитель между её секциями.
  Draw-Frame $g (New-Object System.Drawing.Rectangle((S 10), (S 12), ($script:colW - (S 22)), ($cs.Height - (S 24))))
  Draw-Divider $g (S 30) ($script:colW - (S 32)) (S 104)
  $sep = New-Object System.Drawing.Pen($bronze, (T 1)); $g.DrawLine($sep, (S 176), (S 26), (S 176), (S 92)); $sep.Dispose()
  # Рамка вокруг трекера.
  $hb = $wealthHost.Bounds; $o = S 6
  Draw-Frame $g (New-Object System.Drawing.Rectangle(($hb.X - $o), ($hb.Y - $o), ($hb.Width + 2 * $o - 1), ($hb.Height + 2 * $o - 1)))
})

# Кнопка в стиле игры: тёмный градиент, бронзовая рамка, светлеет под мышью.
function New-Btn($text, $w, $onClick) {
  $b = New-Object System.Windows.Forms.Label
  $b.Text = $text
  $b.Size = New-Object System.Drawing.Size($w, 36)
  $b.Font = New-Object System.Drawing.Font($serif, 11, [System.Drawing.FontStyle]::Bold)
  $b.ForeColor = $goldLight
  $b.BackColor = $black
  $b.Cursor = 'Hand'
  $b.Tag = $false
  $b.Add_MouseEnter({ $this.Tag = $true; $this.Invalidate() })
  $b.Add_MouseLeave({ $this.Tag = $false; $this.Invalidate() })
  $b.Add_Paint({
    $g = $_.Graphics
    $g.SmoothingMode = 'AntiAlias'
    $r = $this.ClientRectangle
    $hot = [bool]$this.Tag
    $c1 = if ($hot) { C '#4a3418' } else { C '#2c1f10' }
    $c2 = if ($hot) { C '#1e140a' } else { C '#0d0906' }
    $fill = New-Object System.Drawing.Drawing2D.LinearGradientBrush($r, $c1, $c2, 90.0)
    $g.FillRectangle($fill, $r); $fill.Dispose()
    $lw = T 1; $half = [int][math]::Floor($lw / 2)
    $edge = New-Object System.Drawing.Pen($(if ($hot) { $gold } else { $bronze }), $lw)
    $g.DrawRectangle($edge, $half, $half, ($r.Width - 1 - 2 * $half), ($r.Height - 1 - 2 * $half)); $edge.Dispose()
    $hi = New-Object System.Drawing.Pen((C '#6b5228'), $lw)
    $g.DrawLine($hi, (S 2), (S 2), ($r.Width - (S 3)), (S 2)); $hi.Dispose()
    Draw-Gem $g (S 6) ($r.Height / 2) (T 3) $bronzeDk $(if ($hot) { $goldLight } else { $gold })
    Draw-Gem $g ($r.Width - (S 7)) ($r.Height / 2) (T 3) $bronzeDk $(if ($hot) { $goldLight } else { $gold })
    $tc = if ($hot) { C '#fff0c8' } else { $this.ForeColor }
    [System.Windows.Forms.TextRenderer]::DrawText($g, $this.Text, $this.Font, $r, $tc, [System.Windows.Forms.TextFormatFlags]'HorizontalCenter, VerticalCenter')
  })
  $b.Add_Click($onClick)
  $form.Controls.Add($b)
  $b
}

# --- Левая колонка ---
# Раскладка задана для 96 DPI и полосы высотой 281 px; на других экранах всё умножается на $script:k.
$baseColW = 360
$baseH    = 280
$script:k = 1.0
$script:colW = $baseColW
function S($v) { [int][math]::Round($v * $script:k) }

$clockTitle = New-Label (L time) 9 $parchment
$clock      = New-Label '00:00' 26 $gold
$swTitle    = New-Label (L sw) 9 $parchment
$swLabel    = New-Label '00:00:00' 26 $gold
$hint       = New-Label (L windowed) 8 (C '#d06048')
$hint.Visible = $false

$sw = New-Object System.Diagnostics.Stopwatch
$btnStart = New-Btn (L start) 150 { if ($sw.IsRunning) { $sw.Stop() } else { $sw.Start() }; Set-Texts }
$btnReset = New-Btn (L reset) 150 { $sw.Reset(); Set-Texts; $swLabel.Text = '00:00:00' }

# --- Правая часть: WealthyExile в отдельном Edge со своим профилем, встроенный в полосу ---
$wealthHost = New-Object System.Windows.Forms.Panel
$wealthHost.BackColor = $black
$form.Controls.Add($wealthHost)

# Edge: обычные места установки на Windows 10/11, иначе путь из реестра.
$edgeExe = @(
  "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe",
  "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe",
  "$env:LOCALAPPDATA\Microsoft\Edge\Application\msedge.exe"
) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if (-not $edgeExe) {
  foreach ($key in 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe', 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe') {
    $v = (Get-ItemProperty $key -ErrorAction SilentlyContinue).'(default)'
    if ($v -and (Test-Path $v)) { $edgeExe = $v; break }
  }
}
$edgeData  = Join-Path $env:LOCALAPPDATA 'ExileStrip\edge'
$wealthUrl = 'https://wealthyexile.com/stash'
$cdpPort   = 9333      # порт отладки Edge, только localhost: через него полоса жмёт кнопки на странице
$titleCut  = 30        # высота заголовка, который рисует Edge, при 100%; растёт с масштабом Windows
$script:wealthHwnd = [IntPtr]::Zero

function Start-Wealth {
  if (-not $edgeExe) { Add-Content $logFile "$(Get-Date -Format s) Microsoft Edge не найден"; return }
  $edgeArgs = @("--user-data-dir=`"$edgeData`"", "--app=$wealthUrl", '--no-first-run', "--remote-debugging-port=$cdpPort")
  Start-Process $edgeExe -ArgumentList $edgeArgs | Out-Null
}

# Окно Edge: уже встроенное, или ещё отдельное (только что открытое или оставшееся от прошлого запуска).
function Get-WealthWindow {
  if ($script:wealthHwnd -ne [IntPtr]::Zero -and [W]::IsWindow($script:wealthHwnd)) { return $script:wealthHwnd }
  $script:wealthHwnd = [IntPtr]::Zero
  $own = Get-CimInstance Win32_Process -Filter "Name='msedge.exe'" -ErrorAction SilentlyContinue |
    Where-Object { $_.CommandLine -like '*ExileStrip*' -and $_.CommandLine -notlike '*--type=*' } | Select-Object -First 1
  if ($own) {
    $p = Get-Process -Id $own.ProcessId -ErrorAction SilentlyContinue
    if ($p -and $p.MainWindowHandle -ne 0) { $script:wealthHwnd = [IntPtr]$p.MainWindowHandle }
  }
  $script:wealthHwnd
}

function Set-WealthPlace {
  $h = Get-WealthWindow
  if ($h -ne [IntPtr]::Zero) {
    $cut = [int][math]::Round($titleCut * $script:dpi)
    [W]::Embed($h, $wealthHost.Handle, $wealthHost.ClientSize.Width, $wealthHost.ClientSize.Height, $cut)
  }
}

# Выполняет JavaScript на открытой странице WealthyExile через порт отладки Edge.
function Invoke-WealthJs([string]$js) {
  $tabs = Invoke-RestMethod "http://127.0.0.1:$cdpPort/json" -TimeoutSec 2
  $tab = $tabs | Where-Object { $_.type -eq 'page' -and $_.url -like '*wealthyexile.com*' } | Select-Object -First 1
  if (-not $tab) { throw 'вкладка WealthyExile не найдена' }
  $ws = New-Object System.Net.WebSockets.ClientWebSocket
  $ct = [Threading.CancellationToken]::None
  try {
    if (-not $ws.ConnectAsync([Uri]$tab.webSocketDebuggerUrl, $ct).Wait(3000)) { throw 'нет соединения с Edge' }
    $msg = @{ id = 1; method = 'Runtime.evaluate'; params = @{ expression = $js; returnByValue = $true } } | ConvertTo-Json -Depth 5 -Compress
    $bytes = [Text.Encoding]::UTF8.GetBytes($msg)
    $ws.SendAsync((New-Object ArraySegment[byte] -ArgumentList (,$bytes)), 'Text', $true, $ct).Wait(3000) | Out-Null
    $buf = New-Object byte[] 65536
    $sb = New-Object Text.StringBuilder
    do {
      $task = $ws.ReceiveAsync((New-Object ArraySegment[byte] -ArgumentList (,$buf)), $ct)
      if (-not $task.Wait(5000)) { throw 'Edge не ответил' }
      [void]$sb.Append([Text.Encoding]::UTF8.GetString($buf, 0, $task.Result.Count))
    } while (-not $task.Result.EndOfMessage)
    $res = $sb.ToString() | ConvertFrom-Json
    $res.result.result.value
  } finally { $ws.Dispose() }
}

$syncJs = @'
(() => {
  const b = document.querySelector('button[aria-label="Sync stash"]');
  if (!b) return 'missing';
  if (b.disabled) return 'disabled';
  b.click();
  return 'clicked';
})()
'@

# Тема для страницы WealthyExile в тех же тонах, что и полоса (сайт на Mantine: перекрашиваем его переменные).
$wealthCss = @'
:root, :root[data-mantine-color-scheme="dark"] {
  --mantine-color-body: #0b0806 !important;
  --mantine-color-text: #d8c7a0 !important;
  --mantine-color-dimmed: #8f7d58 !important;
  --mantine-color-default: #16100b !important;
  --mantine-color-default-hover: #22180f !important;
  --mantine-color-default-border: #4a3920 !important;
  --mantine-color-dark-0: #e0cfa6 !important; --mantine-color-dark-1: #c2ad80 !important;
  --mantine-color-dark-2: #a08c63 !important; --mantine-color-dark-3: #7a6845 !important;
  --mantine-color-dark-4: #4a3920 !important; --mantine-color-dark-5: #2e2215 !important;
  --mantine-color-dark-6: #16100b !important; --mantine-color-dark-7: #0b0806 !important;
  --mantine-color-dark-8: #070504 !important; --mantine-color-dark-9: #030202 !important;
  --mantine-primary-color-filled: #7a5a24 !important;
  --mantine-primary-color-filled-hover: #94702e !important;
  --mantine-primary-color-light: rgba(200, 160, 80, .15) !important;
  --mantine-primary-color-light-hover: rgba(200, 160, 80, .25) !important;
  --mantine-primary-color-light-color: #e0b864 !important;
  --mantine-primary-color-contrast: #f6e7c1 !important;
  --mantine-color-blue-filled: #7a5a24 !important;
  --mantine-color-blue-filled-hover: #94702e !important;
  --mantine-color-blue-light: rgba(200, 160, 80, .15) !important;
  --mantine-color-blue-light-hover: rgba(200, 160, 80, .25) !important;
  --mantine-color-blue-light-color: #e0b864 !important;
  --mantine-color-blue-text: #e0b864 !important;
  --mantine-color-blue-outline: #c8a050 !important;
  --mantine-color-anchor: #c8a050 !important;
  --mantine-font-family: 'Palatino Linotype', 'Book Antiqua', serif !important;
  --mantine-font-family-headings: 'Palatino Linotype', 'Book Antiqua', serif !important;
}
body { background: radial-gradient(ellipse at top, #1c140b 0%, #0b0806 65%) fixed !important; }
.mantine-Card-root, .mantine-Paper-root {
  background: linear-gradient(180deg, #17100a, #0c0907) !important;
  border: 1px solid #4a3920 !important;
  box-shadow: inset 0 1px 0 #6b5228, 0 0 0 1px #000 !important;
}
.mantine-Button-root[data-variant="filled"] {
  background: linear-gradient(180deg, #5a3f1a, #2a1c0c) !important;
  border: 1px solid #8a6a32 !important;
  color: #f3dfaa !important;
}
.mantine-Button-root:hover, .mantine-ActionIcon-root:hover { filter: brightness(1.25); }
h1, h2, h3, h4, .mantine-Title-root { color: #e0b864 !important; font-variant: small-caps; letter-spacing: .03em; }
::-webkit-scrollbar { width: 10px; background: #0b0806; }
::-webkit-scrollbar-thumb { background: #4a3920; border: 2px solid #0b0806; }
'@
$themeJs = "(() => { if (document.getElementById('exile-strip-theme')) return 'ok'; const s = document.createElement('style'); s.id = 'exile-strip-theme'; s.textContent = $(ConvertTo-Json $wealthCss); document.head.appendChild(s); return 'added'; })()"

function Set-WealthTheme {
  if ($script:wealthHwnd -eq [IntPtr]::Zero) { return }
  try { Invoke-WealthJs $themeJs | Out-Null } catch { }
}

# Текст на кнопке на пару секунд, потом обратно.
$script:refreshResetAt = $null
function Show-RefreshState([string]$text) {
  $btnRefresh.Text = $text
  $script:refreshResetAt = (Get-Date).AddSeconds(3)
}

# Жмёт на сайте кнопку синхронизации стеша (стрелка рядом с «Synced ...»).
$btnRefresh = New-Btn (L refresh) 312 {
  if ((Get-WealthWindow) -eq [IntPtr]::Zero) { Start-Wealth; Show-RefreshState (L opening); return }
  try {
    switch (Invoke-WealthJs $syncJs) {
      'clicked'  { Show-RefreshState (L syncing) }
      'disabled' { Show-RefreshState (L limited) }
      default    { Show-RefreshState (L nobtn) }
    }
  } catch {
    Add-Content $logFile "$(Get-Date -Format s) sync: $_"
    Show-RefreshState (L noedge)
  }
}
$btnClose = New-Btn (L close) 240 { $form.Close() }

# Переключатель языка: показывает язык, на который переключит.
$btnLang = New-Btn 'EN' 64 {
  $script:lang = if ($script:lang -eq 'ru') { 'en' } else { 'ru' }
  try { @{ lang = $script:lang } | ConvertTo-Json | Set-Content $settingsFile -Encoding UTF8 } catch { }
  Set-Texts
}

function Set-Texts {
  $clockTitle.Text = L time
  $swTitle.Text    = L sw
  $hint.Text       = L windowed
  $btnStart.Text   = if ($sw.IsRunning) { L pause } else { L start }
  $btnReset.Text   = L reset
  if (-not $script:refreshResetAt) { $btnRefresh.Text = L refresh }
  $btnClose.Text   = L close
  $btnLang.Text    = if ($script:lang -eq 'ru') { 'EN' } else { 'RU' }
  foreach ($b in $btnStart, $btnReset, $btnRefresh, $btnClose, $btnLang) { $b.Invalidate() }
}

# Каждый элемент колонки: прямоугольник в базовых пикселях, размер шрифта и начертание.
$layout = @(
  @{ c = $clockTitle; r = 24, 24, 146, 18;  f = 9;  s = 'Regular' }
  @{ c = $clock;      r = 24, 42, 146, 50;  f = 26; s = 'Regular' }
  @{ c = $swTitle;    r = 182, 24, 154, 18; f = 9;  s = 'Regular' }
  @{ c = $swLabel;    r = 182, 42, 154, 50; f = 26; s = 'Regular' }
  @{ c = $btnStart;   r = 24, 120, 150, 36; f = 11; s = 'Bold' }
  @{ c = $btnReset;   r = 186, 120, 150, 36; f = 11; s = 'Bold' }
  @{ c = $btnRefresh; r = 24, 166, 312, 36; f = 11; s = 'Bold' }
  @{ c = $btnClose;   r = 24, 212, 240, 36; f = 11; s = 'Bold' }
  @{ c = $btnLang;    r = 272, 212, 64, 36; f = 11; s = 'Bold' }
  @{ c = $hint;       r = 24, 250, 312, 16; f = 8;  s = 'Bold' }
)
$script:dpi = 1.0
$script:fontK = $null

function Set-Layout {
  $w = $form.ClientSize.Width
  $h = $form.ClientSize.Height
  # Масштаб: по DPI экрана, но не больше, чем позволяет высота полосы.
  $script:k = [math]::Max(0.6, [math]::Min($script:dpi, $h / $baseH))
  $script:colW = S $baseColW
  # Шрифты в пунктах Windows и так увеличивает по DPI, поэтому для них делим на DPI.
  $fk = $script:k / $script:dpi
  foreach ($it in $layout) {
    $r = $it.r
    $it.c.SetBounds((S $r[0]), (S $r[1]), (S $r[2]), (S $r[3]))
    if ($script:fontK -ne $fk) { $it.c.Font = New-Object System.Drawing.Font($serif, [single]($it.f * $fk), [System.Drawing.FontStyle]$it.s) }
  }
  $script:fontK = $fk
  $wealthHost.SetBounds($script:colW + (S 6), (S 18), $w - $script:colW - (S 24), $h - (S 36))
}

# Высота полосы: базовая, умноженная на DPI, но не больше 40% экрана.
# Игре оставляем не меньше 800 px: ниже PoE рисует интерфейс на 800 и сжимает, и картинка мылится
# (замерено: при 799 px заметно мыльнее, чем при 800).
$minGameH = 800
function Get-StripHeight($screen) {
  $h = [int][math]::Min([math]::Round($baseH * $script:dpi), [math]::Floor($screen.Height * 0.4))
  $room = $screen.Height - $minGameH
  if ($room -ge 150) { $h = [math]::Min($h, $room) }   # на совсем низких экранах (меньше 950 px) так не выйдет
  $h
}

# Игра занимает весь экран над полосой: ширина экрана x (высота экрана - полоса).
# Окно, которое после нескольких попыток не меняет размер (полноэкранный режим), не дёргаем.
$script:gameHwnd = [IntPtr]::Zero
$script:fitTries = 0
$script:gameStuck = $false
function Set-GameFit($screen, $stripH) {
  $poe = Get-Process -Name 'PathOfExile*' -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
  if (-not $poe) { $script:gameHwnd = [IntPtr]::Zero; $script:gameStuck = $false; return }
  $h = [IntPtr]$poe.MainWindowHandle
  if ($h -ne $script:gameHwnd) { $script:gameHwnd = $h; $script:fitTries = 0; $script:gameStuck = $false }
  if ([W]::IsIconic($h)) { return }
  $ok = [W]::FitGame($h, $screen.Left, $screen.Top, $screen.Width, ($screen.Height - $stripH))
  if ($ok) { $script:fitTries = 0; $script:gameStuck = $false; return }
  $script:fitTries++
  # Игра в режиме Fullscreen / Windowed Fullscreen сама возвращает размер: после 4 попыток подсказываем.
  if ($script:fitTries -ge 4) { $script:gameStuck = $true }
}

# Ставит игру сверху, а панель под ней, до самого низа экрана.
function Set-Place {
  $screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
  $stripH = Get-StripHeight $screen
  # Если игра не поддаётся, пробуем раз в 10 секунд: вдруг режим переключили на Windowed.
  if (-not $script:gameStuck -or ($script:n % 40 -eq 0)) { Set-GameFit $screen $stripH }
  $hint.Visible = $script:gameStuck
  # Панель задач тоже «поверх всех» и всплывает при клике по ней: возвращаем полосу наверх, не забирая фокус.
  [W]::SetWindowPos($form.Handle, [IntPtr](-1), 0, 0, 0, 0, 0x0001 -bor 0x0002 -bor 0x0010) | Out-Null
  $top = $screen.Bottom - $stripH
  $want = New-Object System.Drawing.Rectangle($screen.Left, $top, $screen.Width, ($screen.Bottom - $top))
  if ($form.Bounds -ne $want) {
    $form.Bounds = $want
    Set-Layout
    $form.Invalidate($true)
  }
  Set-WealthPlace
}

$tick = New-Object System.Windows.Forms.Timer
$tick.Interval = 250
$n = 0
$tick.Add_Tick({
  $clock.Text = (Get-Date).ToString('HH:mm')
  $e = $sw.Elapsed
  $swLabel.Text = '{0:00}:{1:00}:{2:00}' -f [int][math]::Floor($e.TotalHours), $e.Minutes, $e.Seconds
  if ($script:refreshResetAt -and (Get-Date) -gt $script:refreshResetAt) { $btnRefresh.Text = L refresh; $btnRefresh.Invalidate(); $script:refreshResetAt = $null }
  $script:n++
  if ($script:n % 8 -eq 0) { Set-Place }
  if ($script:n % 12 -eq 6) { Set-WealthTheme }   # после перезагрузки страницы тема ставится заново
})

$form.Add_Shown({
  $gfx = $form.CreateGraphics(); $script:dpi = $gfx.DpiX / 96; $gfx.Dispose()
  Set-Place
  # После запуска с ярлыка активен проводник, и панель задач держится поверх полосы: забираем активность себе.
  $form.Activate()
  if ((Get-WealthWindow) -eq [IntPtr]::Zero) { Start-Wealth }
  $clock.Text = (Get-Date).ToString('HH:mm')
  $tick.Start()
})
$form.Add_FormClosing({ [W]::Release($script:wealthHwnd) })
[System.Windows.Forms.Application]::Run($form)
