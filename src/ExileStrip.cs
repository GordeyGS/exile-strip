// Exile Strip: тёмная полоса под оконной Path of Exile — часы, секундомер и трекер WealthyExile.
// Один exe: при первом запуске ставит себя в %LOCALAPPDATA%\Programs\ExileStrip, живёт в трее,
// показывает полосу, когда запущена игра. Собирается встроенным в Windows csc (C# 5, .NET 4.x): см. build.ps1.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("Exile Strip")]
[assembly: System.Reflection.AssemblyProduct("Exile Strip")]
[assembly: System.Reflection.AssemblyDescription("Dark strip under windowed Path of Exile: clock, stopwatch, WealthyExile tracker")]
[assembly: System.Reflection.AssemblyVersion("2.2.1.0")]
[assembly: System.Reflection.AssemblyFileVersion("2.2.1.0")]

namespace ExileStrip
{
  // ---------------------------------------------------------------- Windows API
  static class Native
  {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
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
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] public static extern bool AdjustWindowRectEx(ref RECT r, int style, bool menu, int ex);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll")] public static extern bool ReleaseCapture();
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);

    const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
    const int FRAME = 0x00C00000 | 0x00040000 | 0x00080000 | 0x00020000 | 0x00010000;

    // Вписывает КЛИЕНТСКУЮ область игры ровно в x,y,w,hh. Рамку не снимаем (иначе PoE считает размер
    // вместе с рамкой и растягивает картинку — мыло): заголовок уходит за край экрана, низ закрывает полоса.
    // true, если окно уже стоит ровно там.
    public static bool FitGame(IntPtr h, int x, int y, int w, int hh)
    {
      int s = GetWindowLong(h, GWL_STYLE);
      uint f = 0x0004 | 0x0010;
      if ((s & 0x00C00000) == 0)
      {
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

    // Делает окно Edge дочерним окном полосы; заголовок Edge уходит выше края (на cut пикселей).
    public static void Embed(IntPtr h, IntPtr parent, int w, int hh, int cut)
    {
      if (GetParent(h) != parent)
      {
        int s = GetWindowLong(h, GWL_STYLE);
        s = (s & ~(unchecked((int)0x80000000) | FRAME)) | 0x40000000;
        SetWindowLong(h, GWL_STYLE, s);
        SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) & ~0x8);
        SetWindowRgn(h, IntPtr.Zero, true);
        SetParent(h, parent);
        MoveWindow(h, 0, -cut, w, hh + cut, true);
        return;
      }
      RECT r; GetWindowRect(h, out r);
      if (r.R - r.L != w || r.B - r.T != hh + cut) MoveWindow(h, 0, -cut, w, hh + cut, true);
    }

    public static void Release(IntPtr h)
    {
      if (h == IntPtr.Zero || !IsWindow(h)) return;
      SetParent(h, IntPtr.Zero);
      PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero);
    }

    // Перетаскивание окна без рамки за любой элемент.
    public static void DragWindow(Form f)
    {
      ReleaseCapture();
      SendMessage(f.Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
    }
  }

  // ---------------------------------------------------------------- Тексты
  static class Loc
  {
    public static string Lang = "ru";
    static readonly Dictionary<string, string[]> M = new Dictionary<string, string[]>
    {
      { "time", new[] { "ВРЕМЯ", "TIME" } },
      { "sw", new[] { "СЕКУНДОМЕР", "STOPWATCH" } },
      { "start", new[] { "Старт", "Start" } },
      { "pause", new[] { "Пауза", "Pause" } },
      { "reset", new[] { "Сброс", "Reset" } },
      { "refresh", new[] { "Обновить график", "Refresh chart" } },
      { "hide", new[] { "Скрыть", "Hide" } },
      { "opening", new[] { "Открываю...", "Opening..." } },
      { "syncing", new[] { "Синхронизирую...", "Syncing..." } },
      { "limited", new[] { "Лимит сайта, позже", "Rate limited, try later" } },
      { "nobtn", new[] { "Кнопка не найдена", "Button not found" } },
      { "noedge", new[] { "Нет связи с Edge", "No link to Edge" } },
      { "windowed", new[] { "В игре включите Mode: Windowed", "Set game Mode to Windowed" } },
      { "menuSettings", new[] { "Настройки", "Settings" } },
      { "menuToggle", new[] { "Показать / скрыть полосу", "Show / hide strip" } },
      { "menuQuit", new[] { "Выход", "Quit" } },
      { "settingsTitle", new[] { "Настройки — Exile Strip", "Settings — Exile Strip" } },
      { "tabHotkeys", new[] { "Горячие клавиши", "Hotkeys" } },
      { "tabGeneral", new[] { "Основные", "General" } },
      { "tabAbout", new[] { "О программе", "About" } },
      { "clearHint", new[] { "Нажмите на поле и затем сочетание клавиш. Backspace — очистить, Esc — отмена.", "Click a field, then press the keys. Backspace clears, Esc cancels." } },
      { "hk_toggle", new[] { "Показать / скрыть полосу", "Show / hide strip" } },
      { "hk_startstop", new[] { "Секундомер: старт / пауза", "Stopwatch: start / pause" } },
      { "hk_reset", new[] { "Секундомер: сброс", "Stopwatch: reset" } },
      { "hk_refresh", new[] { "Обновить график WealthyExile", "Refresh WealthyExile chart" } },
      { "hk_settings", new[] { "Открыть настройки", "Open settings" } },
      { "notSet", new[] { "Не задано", "Not set" } },
      { "pressKeys", new[] { "Нажмите клавиши...", "Press keys..." } },
      { "busy", new[] { "занято", "taken" } },
      { "dup", new[] { "повтор", "duplicate" } },
      { "lang", new[] { "Язык", "Language" } },
      { "autostart", new[] { "Запускать вместе с Windows", "Start with Windows" } },
      { "onlyGame", new[] { "Показывать полосу, только когда запущена игра", "Show the strip only while the game is running" } },
      { "desktop", new[] { "Ярлык на рабочем столе", "Desktop shortcut" } },
      { "ytOn", new[] { "YouTube-плеер в карточке Breakdown", "YouTube player in the Breakdown card" } },
      { "muOn", new[] { "Музыкальный плеер (то, что играет в Windows)", "Music player (whatever plays in Windows)" } },
      { "save", new[] { "Сохранить", "Save" } },
      { "cancel", new[] { "Отмена", "Cancel" } },
      { "quit", new[] { "Выход", "Quit" } },
      { "version", new[] { "Версия", "Version" } },
      { "about1", new[] { "Тёмная полоса под оконной Path of Exile: часы, секундомер и трекер валюты WealthyExile.", "A dark strip under windowed Path of Exile: clock, stopwatch and the WealthyExile currency tracker." } },
      { "about2", new[] { "Включите в игре Options → Graphics → Mode: Windowed. Размер окна полоса подгонит сама.", "Set Options → Graphics → Mode: Windowed in the game. The strip fits the window by itself." } },
      { "about3", new[] { "Неофициальный инструмент, не связан с Grinding Gear Games и WealthyExile. Файлы игры не трогает.", "Unofficial tool, not affiliated with Grinding Gear Games or WealthyExile. Does not touch game files." } },
      { "github", new[] { "Страница на GitHub", "GitHub page" } },
      { "logs", new[] { "Папка с логом", "Log folder" } },
      { "uninstall", new[] { "Удалить Exile Strip", "Uninstall Exile Strip" } },
      { "uninstallAsk", new[] { "Удалить Exile Strip с этого компьютера?", "Remove Exile Strip from this computer?" } },
      { "uninstallData", new[] { "Удалить и настройки со входом в WealthyExile?\n\nНет — оставить, пригодятся при повторной установке.", "Also remove settings and the WealthyExile login?\n\nNo — keep them for a later reinstall." } },
      { "uninstalled", new[] { "Exile Strip удалён.", "Exile Strip has been removed." } },
      { "checkUpd", new[] { "Проверить обновления", "Check for updates" } },
      { "updNow", new[] { "Обновить до {0}", "Update to {0}" } },
      { "updLatest", new[] { "У вас последняя версия", "You have the latest version" } },
      { "updAvail", new[] { "Доступна версия {0}", "Version {0} is available" } },
      { "updChecking", new[] { "Проверяю...", "Checking..." } },
      { "updDownloading", new[] { "Скачиваю обновление...", "Downloading the update..." } },
      { "updFail", new[] { "Не удалось: {0}", "Failed: {0}" } },
      { "updBalloon", new[] { "Доступна новая версия {0}. Нажмите, чтобы обновить.", "New version {0} is available. Click to update." } },
      { "updated", new[] { "Exile Strip обновлён до версии {0}.", "Exile Strip has been updated to {0}." } },
      { "autoUpd", new[] { "Проверять обновления автоматически", "Check for updates automatically" } },
      { "welcome", new[] { "Exile Strip работает в трее. Запустите Path of Exile в режиме Windowed — полоса появится сама.", "Exile Strip is running in the tray. Start Path of Exile in Windowed mode and the strip appears by itself." } },
      { "hiddenTip", new[] { "Полоса скрыта. Вернуть: {0} или значок в трее.", "Strip hidden. Bring it back with {0} or the tray icon." } },
      { "hiddenTipNoKey", new[] { "Полоса скрыта. Вернуть: значок Exile Strip в трее.", "Strip hidden. Bring it back with the Exile Strip tray icon." } },
    };
    public static string Get(string key)
    {
      string[] v;
      if (!M.TryGetValue(key, out v)) return key;
      return Lang == "en" ? v[1] : v[0];
    }
  }

  // ---------------------------------------------------------------- Настройки
  class Settings
  {
    public string Lang = "ru";
    public bool Autostart = true, OnlyWithGame = true, DesktopIcon = true, YouTube = true, Music = true, AutoUpdate = true;
    public Dictionary<string, string> Hotkeys = new Dictionary<string, string>();

    public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ExileStrip");
    static string FileName { get { return Path.Combine(Dir, "settings.json"); } }
    public static readonly string[] HotkeyIds = { "toggle", "startstop", "reset", "refresh", "settings" };
    static readonly Dictionary<string, string> Defaults = new Dictionary<string, string>
    {
      { "toggle", "Ctrl+Alt+S" }, { "startstop", "Ctrl+Alt+W" }, { "reset", "Ctrl+Alt+R" }, { "refresh", "Ctrl+Alt+U" }, { "settings", "" },
    };

    public static Settings Load()
    {
      var s = new Settings();
      if (System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "ru") s.Lang = "en";
      try
      {
        if (File.Exists(FileName))
        {
          var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(FileName));
          object v;
          if (d.TryGetValue("lang", out v) && ((v as string) == "ru" || (v as string) == "en")) s.Lang = (string)v;
          if (d.TryGetValue("autostart", out v) && v is bool) s.Autostart = (bool)v;
          if (d.TryGetValue("onlyWithGame", out v) && v is bool) s.OnlyWithGame = (bool)v;
          if (d.TryGetValue("desktopIcon", out v) && v is bool) s.DesktopIcon = (bool)v;
          if (d.TryGetValue("youtube", out v) && v is bool) s.YouTube = (bool)v;
          if (d.TryGetValue("music", out v) && v is bool) s.Music = (bool)v;
          if (d.TryGetValue("autoUpdate", out v) && v is bool) s.AutoUpdate = (bool)v;
          if (d.TryGetValue("hotkeys", out v))
          {
            var hk = v as Dictionary<string, object>;
            if (hk != null) foreach (var kv in hk) s.Hotkeys[kv.Key] = (kv.Value as string) ?? "";
          }
        }
      }
      catch (Exception e) { App.Log("settings: " + e.Message); }
      foreach (var kv in Defaults) if (!s.Hotkeys.ContainsKey(kv.Key)) s.Hotkeys[kv.Key] = kv.Value;
      return s;
    }

    public void Save()
    {
      try
      {
        Directory.CreateDirectory(Dir);
        var d = new Dictionary<string, object>
        {
          { "lang", Lang }, { "autostart", Autostart }, { "onlyWithGame", OnlyWithGame }, { "desktopIcon", DesktopIcon },
          { "youtube", YouTube }, { "music", Music }, { "autoUpdate", AutoUpdate }, { "hotkeys", Hotkeys },
        };
        File.WriteAllText(FileName, new JavaScriptSerializer().Serialize(d), new UTF8Encoding(false));
      }
      catch (Exception e) { App.Log("settings save: " + e.Message); }
    }

    public Settings Clone()
    {
      var s = (Settings)MemberwiseClone();
      s.Hotkeys = new Dictionary<string, string>(Hotkeys);
      return s;
    }
  }

  // ---------------------------------------------------------------- Горячие клавиши
  static class Hotkey
  {
    public static bool Parse(string spec, out uint mods, out Keys key)
    {
      mods = 0; key = Keys.None;
      if (string.IsNullOrEmpty(spec)) return false;
      foreach (var part in spec.Split('+'))
      {
        var p = part.Trim();
        if (p == "Ctrl") mods |= 2;
        else if (p == "Alt") mods |= 1;
        else if (p == "Shift") mods |= 4;
        else if (p == "Win") mods |= 8;
        else
        {
          try { key = (Keys)Enum.Parse(typeof(Keys), p, true); } catch { return false; }
        }
      }
      return key != Keys.None;
    }

    public static bool IsModifier(Keys k)
    {
      return k == Keys.ShiftKey || k == Keys.ControlKey || k == Keys.Menu || k == Keys.LWin || k == Keys.RWin
        || k == Keys.LShiftKey || k == Keys.RShiftKey || k == Keys.LControlKey || k == Keys.RControlKey || k == Keys.LMenu || k == Keys.RMenu || k == Keys.None;
    }

    public static string Make(Keys data)
    {
      var parts = new List<string>();
      if ((data & Keys.Control) != 0) parts.Add("Ctrl");
      if ((data & Keys.Alt) != 0) parts.Add("Alt");
      if ((data & Keys.Shift) != 0) parts.Add("Shift");
      parts.Add((data & Keys.KeyCode).ToString());
      return string.Join("+", parts);
    }

    public static string Display(string spec)
    {
      if (string.IsNullOrEmpty(spec)) return Loc.Get("notSet");
      return string.Join(" + ", spec.Split('+').Select(Pretty));
    }

    static string Pretty(string p)
    {
      if (p.Length == 2 && p[0] == 'D' && char.IsDigit(p[1])) return p.Substring(1);
      if (p.StartsWith("NumPad")) return "Num " + p.Substring(6);
      switch (p)
      {
        case "Oemtilde": return "~";
        case "OemMinus": return "-";
        case "Oemplus": return "=";
        case "OemOpenBrackets": return "[";
        case "Oem6": return "]";
        case "Oem1": return ";";
        case "Oem7": return "'";
        case "Oemcomma": return ",";
        case "OemPeriod": return ".";
        case "OemQuestion": return "/";
        case "Oem5": return "\\";
        case "Next": return "PageDown";
        case "Prior": return "PageUp";
        case "Return": return "Enter";
        case "Capital": return "CapsLock";
        default: return p;
      }
    }
  }

  class HotkeyWindow : NativeWindow, IDisposable
  {
    public event Action<string> Pressed;
    readonly Dictionary<int, string> ids = new Dictionary<int, string>();
    int next = 1;

    public HotkeyWindow() { CreateHandle(new CreateParams()); }

    // false — сочетание занято другой программой. Пустое сочетание ничего не регистрирует.
    public bool Register(string name, string spec)
    {
      uint m; Keys k;
      if (!Hotkey.Parse(spec, out m, out k)) return true;
      int id = next++;
      if (Native.RegisterHotKey(Handle, id, m | 0x4000, (uint)k)) { ids[id] = name; return true; }
      return false;
    }

    public void Clear()
    {
      foreach (var id in ids.Keys) Native.UnregisterHotKey(Handle, id);
      ids.Clear();
    }

    protected override void WndProc(ref Message m)
    {
      if (m.Msg == 0x0312)
      {
        string n;
        if (ids.TryGetValue(m.WParam.ToInt32(), out n) && Pressed != null) Pressed(n);
      }
      base.WndProc(ref m);
    }

    public void Dispose() { Clear(); DestroyHandle(); }
  }

  // ---------------------------------------------------------------- Оформление в духе PoE
  static class Theme
  {
    public static Color C(string hex) { return ColorTranslator.FromHtml(hex); }
    public static readonly Color BgTop = C("#15100b"), BgBottom = C("#050403"), Bronze = C("#5c4523"), BronzeDk = C("#2a1f12"),
      Gold = C("#c8a050"), GoldLight = C("#f0d495"), Parchment = C("#a8946a"), Red = C("#d06048"), Inner = C("#7a5f30"),
      Window = C("#0b0806"), Content = C("#100b07"), Field = C("#17100a");
    public const string Serif = "Palatino Linotype";

    public static float T(float k, double v) { return (float)Math.Max(1, Math.Round(v * k)); }
    public static int S(float k, double v) { return (int)Math.Round(v * k); }

    public static void Gem(Graphics g, float k, float x, float y, float r, Color fill, Color edge)
    {
      var pts = new[] { new PointF(x, y - r), new PointF(x + r, y), new PointF(x, y + r), new PointF(x - r, y) };
      using (var b = new SolidBrush(fill)) g.FillPolygon(b, pts);
      using (var p = new Pen(edge, T(k, 1))) g.DrawPolygon(p, pts);
    }

    public static void Frame(Graphics g, float k, Rectangle r)
    {
      using (var o = new Pen(Bronze, T(k, 2))) g.DrawRectangle(o, r);
      int i = S(k, 4);
      using (var p = new Pen(Inner, T(k, 1))) g.DrawRectangle(p, r.X + i, r.Y + i, r.Width - 2 * i, r.Height - 2 * i);
      foreach (var pt in new[] { new Point(r.Left, r.Top), new Point(r.Right, r.Top), new Point(r.Left, r.Bottom), new Point(r.Right, r.Bottom) })
        Gem(g, k, pt.X, pt.Y, T(k, 5), BronzeDk, Gold);
    }

    public static void Divider(Graphics g, float k, int x1, int x2, int y)
    {
      int th = (int)T(k, 2);
      var rect = new Rectangle(x1, y - th / 2, x2 - x1, th);
      if (rect.Width <= 0) return;
      using (var lg = new LinearGradientBrush(rect, BronzeDk, BronzeDk, 0f))
      {
        var bl = new ColorBlend();
        bl.Colors = new[] { BronzeDk, Gold, BronzeDk };
        bl.Positions = new[] { 0f, 0.5f, 1f };
        lg.InterpolationColors = bl;
        g.FillRectangle(lg, rect);
      }
      Gem(g, k, (x1 + x2) / 2f, y, T(k, 4), BronzeDk, GoldLight);
    }

    // Значок: золотой ромб с тёмной серединой и камнем в центре.
    public static Bitmap Logo(int size)
    {
      var bmp = new Bitmap(size, size);
      using (var g = Graphics.FromImage(bmp))
      {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float c = size / 2f, r = size * 0.48f;
        Func<float, PointF[]> dia = rr => new[] { new PointF(c, c - rr), new PointF(c + rr, c), new PointF(c, c + rr), new PointF(c - rr, c) };
        using (var b = new LinearGradientBrush(new RectangleF(0, 0, size, size), C("#f6dc9c"), C("#8a6428"), 90f)) g.FillPolygon(b, dia(r));
        using (var b = new SolidBrush(C("#140d07"))) g.FillPolygon(b, dia(r * 0.66f));
        using (var b = new LinearGradientBrush(new RectangleF(0, 0, size, size), C("#fff0c8"), C("#c8a050"), 90f)) g.FillPolygon(b, dia(r * 0.3f));
        using (var p = new Pen(C("#2a1f12"), Math.Max(1f, size / 32f))) g.DrawPolygon(p, dia(r));
      }
      return bmp;
    }
  }

  // Кнопка в стиле игры: тёмный градиент, бронзовая рамка, ромбы по бокам, светлеет под мышью.
  class GoldButton : Control
  {
    bool hot;
    public float K = 1f;
    public bool Danger;

    public GoldButton()
    {
      SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
      SetStyle(ControlStyles.Selectable, false);
      Cursor = Cursors.Hand;
      ForeColor = Theme.GoldLight;
      BackColor = Color.Black;
    }

    protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
      var g = e.Graphics;
      g.SmoothingMode = SmoothingMode.AntiAlias;
      var r = ClientRectangle;
      if (r.Width <= 0 || r.Height <= 0) return;
      Color c1 = hot ? Theme.C("#4a3418") : Theme.C("#2c1f10");
      Color c2 = hot ? Theme.C("#1e140a") : Theme.C("#0d0906");
      if (Danger) { c1 = hot ? Theme.C("#5a2014") : Theme.C("#34140c"); c2 = Theme.C("#120806"); }
      using (var fill = new LinearGradientBrush(r, c1, c2, 90f)) g.FillRectangle(fill, r);
      float lw = Theme.T(K, 1);
      int half = (int)Math.Floor(lw / 2);
      using (var edge = new Pen(hot ? Theme.Gold : Theme.Bronze, lw))
        g.DrawRectangle(edge, half, half, r.Width - 1 - 2 * half, r.Height - 1 - 2 * half);
      using (var hi = new Pen(Theme.C("#6b5228"), lw))
        g.DrawLine(hi, Theme.S(K, 2), Theme.S(K, 2), r.Width - Theme.S(K, 3), Theme.S(K, 2));
      Color gem = hot ? Theme.GoldLight : Theme.Gold;
      if (r.Width > Theme.S(K, 50))
      {
        Theme.Gem(g, K, Theme.S(K, 6), r.Height / 2f, Theme.T(K, 3), Theme.BronzeDk, gem);
        Theme.Gem(g, K, r.Width - Theme.S(K, 7), r.Height / 2f, Theme.T(K, 3), Theme.BronzeDk, gem);
      }
      Color tc = hot ? Theme.C("#fff0c8") : ForeColor;
      TextRenderer.DrawText(g, Text, Font, r, tc, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
  }

  // Переключатель: квадрат с галочкой или кружок (radio).
  class Choice : Control
  {
    public bool Checked, Radio;
    public string Group = "";
    public float K = 1f;
    bool hot;

    public Choice()
    {
      SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
      SetStyle(ControlStyles.Selectable, false);
      Cursor = Cursors.Hand;
      ForeColor = Theme.Parchment;
      BackColor = Theme.Content;
    }

    protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnClick(EventArgs e)
    {
      if (Radio)
      {
        if (!Checked && Parent != null)
          foreach (Control c in Parent.Controls)
          {
            var o = c as Choice;
            if (o != null && o != this && o.Radio && o.Group == Group) { o.Checked = false; o.Invalidate(); }
          }
        Checked = true;
      }
      else Checked = !Checked;
      Invalidate();
      base.OnClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
      var g = e.Graphics;
      g.SmoothingMode = SmoothingMode.AntiAlias;
      using (var bg = new SolidBrush(BackColor)) g.FillRectangle(bg, ClientRectangle);
      int s = Theme.S(K, 18);
      var box = new Rectangle(Theme.S(K, 2), (Height - s) / 2, s, s);
      using (var b = new SolidBrush(Theme.Field))
      using (var p = new Pen(hot || Checked ? Theme.Gold : Theme.Bronze, Theme.T(K, 1)))
      {
        if (Radio) { g.FillEllipse(b, box); g.DrawEllipse(p, box); }
        else { g.FillRectangle(b, box); g.DrawRectangle(p, box); }
      }
      if (Checked)
      {
        if (Radio)
        {
          int i = Theme.S(K, 5);
          using (var b = new SolidBrush(Theme.GoldLight)) g.FillEllipse(b, box.X + i, box.Y + i, box.Width - 2 * i, box.Height - 2 * i);
        }
        else
        {
          using (var p = new Pen(Theme.GoldLight, Theme.T(K, 2.4)))
          {
            p.StartCap = p.EndCap = LineCap.Round;
            g.DrawLines(p, new[] {
              new PointF(box.X + s * 0.22f, box.Y + s * 0.52f), new PointF(box.X + s * 0.43f, box.Y + s * 0.74f), new PointF(box.X + s * 0.8f, box.Y + s * 0.28f) });
          }
        }
      }
      var tr = new Rectangle(box.Right + Theme.S(K, 10), 0, Width - box.Right - Theme.S(K, 10), Height);
      TextRenderer.DrawText(g, Text, Font, tr, Checked || hot ? Theme.GoldLight : ForeColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
  }

  // Поле горячей клавиши: клик — ждёт сочетание, Backspace — очистить, Esc — отмена.
  class HotkeyBox : Control
  {
    public string Spec = "";
    public float K = 1f;
    bool capturing, hot;

    public HotkeyBox()
    {
      SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
      TabStop = true;
      Cursor = Cursors.Hand;
    }

    protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnClick(EventArgs e) { Focus(); capturing = true; Invalidate(); base.OnClick(e); }
    protected override void OnLostFocus(EventArgs e) { capturing = false; Invalidate(); base.OnLostFocus(e); }
    protected override bool IsInputKey(Keys keyData) { return true; }

    protected override bool ProcessCmdKey(ref Message msg, Keys data)
    {
      if (!capturing) return base.ProcessCmdKey(ref msg, data);
      var k = data & Keys.KeyCode;
      var mods = data & Keys.Modifiers;
      if (Hotkey.IsModifier(k)) return true;
      if (k == Keys.Escape && mods == Keys.None) capturing = false;
      else if (k == Keys.Back && mods == Keys.None) { Spec = ""; capturing = false; }
      else { Spec = Hotkey.Make(data); capturing = false; }
      Invalidate();
      OnTextChanged(EventArgs.Empty);
      return true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
      var g = e.Graphics;
      var r = ClientRectangle;
      using (var b = new SolidBrush(capturing ? Theme.C("#2a1d0e") : Theme.Field)) g.FillRectangle(b, r);
      float lw = Theme.T(K, 1);
      using (var p = new Pen(capturing ? Theme.GoldLight : hot ? Theme.Gold : Theme.Bronze, lw))
        g.DrawRectangle(p, 0, 0, r.Width - 1, r.Height - 1);
      string text = capturing ? Loc.Get("pressKeys") : Hotkey.Display(Spec);
      Color c = capturing ? Theme.GoldLight : string.IsNullOrEmpty(Spec) ? Theme.Red : Theme.GoldLight;
      TextRenderer.DrawText(g, text, Font, r, c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
  }

  // Пункт меню слева в настройках.
  class NavItem : Control
  {
    public bool Selected;
    public float K = 1f;
    bool hot;

    public NavItem()
    {
      SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
      SetStyle(ControlStyles.Selectable, false);
      Cursor = Cursors.Hand;
      BackColor = Theme.Window;
    }

    protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
      var g = e.Graphics;
      var r = ClientRectangle;
      Color bg = Selected ? Theme.C("#24190e") : hot ? Theme.C("#150f09") : BackColor;
      using (var b = new SolidBrush(bg)) g.FillRectangle(b, r);
      if (Selected)
      {
        using (var b = new SolidBrush(Theme.Gold)) g.FillRectangle(b, 0, 0, Theme.T(K, 3), r.Height);
        using (var p = new Pen(Theme.Bronze, Theme.T(K, 1))) g.DrawLine(p, 0, r.Height - 1, r.Width, r.Height - 1);
      }
      var tr = new Rectangle(Theme.S(K, 16), 0, r.Width - Theme.S(K, 16), r.Height);
      TextRenderer.DrawText(g, Text, Font, tr, Selected ? Theme.GoldLight : hot ? Theme.Gold : Theme.Parchment, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
    }
  }

  // ---------------------------------------------------------------- Связь со страницей WealthyExile (порт отладки Edge)
  static class Cdp
  {
    public const int Port = 9333;

    static object Get(Dictionary<string, object> d, string key)
    {
      object v;
      return d != null && d.TryGetValue(key, out v) ? v : null;
    }

    // Выполняет JavaScript на открытой странице WealthyExile, возвращает строковый результат.
    // Адрес вкладки запоминаем: виджеты обращаются к странице несколько раз в секунду.
    static volatile string cachedWs;

    public static string Eval(string js)
    {
      var ws = cachedWs ?? FindTab();
      try
      {
        var r = EvalAt(ws, js);
        cachedWs = ws;
        return r;
      }
      catch
      {
        cachedWs = null;
        throw;
      }
    }

    static string FindTab()
    {
      var req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + Port + "/json");
      req.Timeout = 2000;
      req.Proxy = null;
      string body;
      using (var resp = req.GetResponse())
      using (var rd = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) body = rd.ReadToEnd();
      var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
      string wsUrl = null;
      foreach (var t in ser.Deserialize<List<Dictionary<string, object>>>(body))
      {
        if ((Get(t, "type") as string) == "page" && ((Get(t, "url") as string) ?? "").Contains("wealthyexile.com"))
        { wsUrl = Get(t, "webSocketDebuggerUrl") as string; break; }
      }
      if (wsUrl == null) throw new Exception("WealthyExile tab not found");
      return wsUrl;
    }

    static string EvalAt(string wsUrl, string js)
    {
      var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
      using (var ws = new ClientWebSocket())
      {
        if (!ws.ConnectAsync(new Uri(wsUrl), CancellationToken.None).Wait(3000)) throw new Exception("no connection to Edge");
        var msg = ser.Serialize(new Dictionary<string, object> {
          { "id", 1 }, { "method", "Runtime.evaluate" },
          { "params", new Dictionary<string, object> { { "expression", js }, { "returnByValue", true } } } });
        var bytes = Encoding.UTF8.GetBytes(msg);
        ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None).Wait(3000);
        var buf = new byte[65536];
        var ms = new MemoryStream();
        WebSocketReceiveResult r;
        do
        {
          var task = ws.ReceiveAsync(new ArraySegment<byte>(buf), CancellationToken.None);
          if (!task.Wait(5000)) throw new Exception("Edge did not answer");
          r = task.Result;
          ms.Write(buf, 0, r.Count);
        } while (!r.EndOfMessage);
        var res = ser.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(ms.ToArray()));
        var outer = Get(res, "result") as Dictionary<string, object>;
        var inner = Get(outer, "result") as Dictionary<string, object>;
        return Get(inner, "value") as string;
      }
    }

    public const string SyncJs = @"(() => {
  const b = document.querySelector('button[aria-label=""Sync stash""]');
  if (!b) return 'missing';
  if (b.disabled) return 'disabled';
  b.click();
  return 'clicked';
})()";

    // Тема страницы в тех же тонах, что и полоса (сайт на Mantine: перекрашиваем его переменные).
    const string Css = @":root, :root[data-mantine-color-scheme=""dark""] {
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
.mantine-Button-root[data-variant=""filled""] {
  background: linear-gradient(180deg, #5a3f1a, #2a1c0c) !important;
  border: 1px solid #8a6a32 !important;
  color: #f3dfaa !important;
}
.mantine-Button-root:hover, .mantine-ActionIcon-root:hover { filter: brightness(1.25); }
h1, h2, h3, h4, .mantine-Title-root { color: #e0b864 !important; font-variant: small-caps; letter-spacing: .03em; }
::-webkit-scrollbar { width: 10px; background: #0b0806; }
::-webkit-scrollbar-thumb { background: #4a3920; border: 2px solid #0b0806; }";

    public static readonly string ThemeJs =
      "(() => { if (document.getElementById('exile-strip-theme')) return 'ok'; const s = document.createElement('style'); s.id = 'exile-strip-theme'; s.textContent = "
      + new JavaScriptSerializer().Serialize(Css) + "; document.head.appendChild(s); return 'added'; })()";
  }

  // ---------------------------------------------------------------- Полоса под игрой
  class StripForm : Form
  {
    const int BaseColW = 360, BaseH = 280, TitleCut = 30, MinGameH = 800;

    class Item
    {
      public Control C; public int X, Y, W, H; public float F; public FontStyle S; public string Family;
      public Item(Control c, int x, int y, int w, int h, float f, FontStyle s, string family = Theme.Serif)
      { C = c; X = x; Y = y; W = w; H = h; F = f; S = s; Family = family; }
    }

    readonly App app;
    float k = 1f, fontK = -1f;
    int colW = BaseColW, n;
    readonly Label clockTitle, clock, swTitle, swLabel, hint;
    readonly GoldButton bStart, bReset, bRefresh, bHide, bGear;
    readonly Panel host;
    readonly List<Item> layout;
    readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer();
    readonly Stopwatch sw = new Stopwatch();
    IntPtr wealth = IntPtr.Zero, game = IntPtr.Zero, lastGame = IntPtr.Zero;
    int fitTries;
    bool gameStuck;
    volatile bool themeBusy, syncBusy;
    DateTime refreshResetAt = DateTime.MinValue, edgeStartedAt = DateTime.MinValue;
    readonly string edgeExe, edgeData;
    public bool GameRunning { get; private set; }

    public StripForm(App app)
    {
      this.app = app;
      Text = "Exile Strip";
      FormBorderStyle = FormBorderStyle.None;
      BackColor = Color.Black;
      StartPosition = FormStartPosition.Manual;
      ShowInTaskbar = false;
      KeyPreview = true;
      TopMost = true;
      DoubleBuffered = true;
      Icon = app.AppIcon;
      KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) app.HideStrip(); };

      clockTitle = NewLabel(Theme.Parchment);
      clock = NewLabel(Theme.Gold);
      swTitle = NewLabel(Theme.Parchment);
      swLabel = NewLabel(Theme.Gold);
      hint = NewLabel(Theme.Red);
      hint.Visible = false;
      clock.Text = DateTime.Now.ToString("HH:mm");
      swLabel.Text = "00:00:00";

      bStart = NewBtn((s, e) => StartStop());
      bReset = NewBtn((s, e) => ResetStopwatch());
      bRefresh = NewBtn((s, e) => RefreshChart());
      bHide = NewBtn((s, e) => app.HideStrip());
      bGear = NewBtn((s, e) => app.ShowSettings());
      bGear.Text = "⚙";

      host = new Panel { BackColor = Color.Black };
      Controls.Add(host);

      layout = new List<Item>
      {
        new Item(clockTitle, 24, 24, 146, 18, 9, FontStyle.Regular),
        new Item(clock, 24, 42, 146, 50, 26, FontStyle.Regular),
        new Item(swTitle, 182, 24, 154, 18, 9, FontStyle.Regular),
        new Item(swLabel, 182, 42, 154, 50, 26, FontStyle.Regular),
        new Item(bStart, 24, 120, 150, 36, 11, FontStyle.Bold),
        new Item(bReset, 186, 120, 150, 36, 11, FontStyle.Bold),
        new Item(bRefresh, 24, 166, 312, 36, 11, FontStyle.Bold),
        new Item(bHide, 24, 212, 240, 36, 11, FontStyle.Bold),
        new Item(bGear, 272, 212, 64, 36, 15, FontStyle.Regular, "Segoe UI Symbol"),
        new Item(hint, 24, 250, 312, 16, 8, FontStyle.Bold),
      };

      edgeExe = FindEdge();
      edgeData = Path.Combine(Settings.Dir, "edge");
      SetTexts();

      tick.Interval = 250;
      tick.Tick += (s, e) => OnTick();
      var wt = new Thread(WidgetLoop) { IsBackground = true, Name = "widgets" };
      wt.Start();
    }

    // Без кнопки на панели задач и в Alt+Tab.
    protected override CreateParams CreateParams
    {
      get { var cp = base.CreateParams; cp.ExStyle |= 0x80; return cp; }
    }

    Label NewLabel(Color color)
    {
      var l = new Label { ForeColor = color, BackColor = Color.Transparent, AutoSize = false, TextAlign = ContentAlignment.MiddleCenter };
      Controls.Add(l);
      return l;
    }

    GoldButton NewBtn(EventHandler onClick)
    {
      var b = new GoldButton();
      b.Click += onClick;
      Controls.Add(b);
      return b;
    }

    public void StartTimer() { tick.Start(); OnTick(); }

    public void SetTexts()
    {
      clockTitle.Text = Loc.Get("time");
      swTitle.Text = Loc.Get("sw");
      hint.Text = Loc.Get("windowed");
      bStart.Text = Loc.Get(sw.IsRunning ? "pause" : "start");
      bReset.Text = Loc.Get("reset");
      if (refreshResetAt == DateTime.MinValue) bRefresh.Text = Loc.Get("refresh");
      bHide.Text = Loc.Get("hide");
    }

    public void StartStop()
    {
      if (sw.IsRunning) sw.Stop(); else sw.Start();
      SetTexts();
    }

    public void ResetStopwatch()
    {
      sw.Reset();
      swLabel.Text = "00:00:00";
      SetTexts();
    }

    // ---- Отрисовка
    protected override void OnPaint(PaintEventArgs e)
    {
      var g = e.Graphics;
      g.SmoothingMode = SmoothingMode.AntiAlias;
      var cs = ClientSize;
      if (cs.Width <= 0 || cs.Height <= 0) return;
      using (var bg = new LinearGradientBrush(new Rectangle(0, 0, cs.Width, cs.Height), Theme.BgTop, Theme.BgBottom, 90f))
        g.FillRectangle(bg, 0, 0, cs.Width, cs.Height);
      Theme.Divider(g, k, 0, cs.Width, 1);
      Theme.Frame(g, k, new Rectangle(S(10), S(12), colW - S(22), cs.Height - S(24)));
      Theme.Divider(g, k, S(30), colW - S(32), S(104));
      using (var sep = new Pen(Theme.Bronze, Theme.T(k, 1))) g.DrawLine(sep, S(176), S(26), S(176), S(92));
      var hb = host.Bounds;
      int o = S(6);
      Theme.Frame(g, k, new Rectangle(hb.X - o, hb.Y - o, hb.Width + 2 * o - 1, hb.Height + 2 * o - 1));
    }

    int S(double v) { return Theme.S(k, v); }

    void DoLayout()
    {
      int w = ClientSize.Width, h = ClientSize.Height;
      float dpi = app.Dpi;
      k = (float)Math.Max(0.6, Math.Min(dpi, h / (double)BaseH));
      colW = S(BaseColW);
      float fk = k / dpi;   // шрифты в пунктах Windows и так увеличивает по DPI
      foreach (var it in layout)
      {
        it.C.SetBounds(S(it.X), S(it.Y), S(it.W), S(it.H));
        if (fontK != fk) it.C.Font = new Font(it.Family, it.F * fk, it.S);
        var gb = it.C as GoldButton;
        if (gb != null) gb.K = k;
      }
      fontK = fk;
      host.SetBounds(colW + S(6), S(18), w - colW - S(24), h - S(36));
    }

    // ---- Игра
    static IntPtr FindGame()
    {
      foreach (var p in Process.GetProcesses())
      {
        try
        {
          if (p.ProcessName.StartsWith("PathOfExile", StringComparison.OrdinalIgnoreCase) && p.MainWindowHandle != IntPtr.Zero)
            return p.MainWindowHandle;
        }
        catch { }
        finally { p.Dispose(); }
      }
      return IntPtr.Zero;
    }

    // Высота полосы: базовая с учётом DPI, не больше 40% экрана; игре оставляем не меньше 800 px
    // (ниже PoE сжимает интерфейс и картинка мылится).
    int StripHeight(Rectangle screen)
    {
      int h = (int)Math.Min(Math.Round(BaseH * app.Dpi), Math.Floor(screen.Height * 0.4));
      int room = screen.Height - MinGameH;
      if (room >= 150) h = Math.Min(h, room);
      return h;
    }

    void FitGame(Rectangle screen, int stripH)
    {
      if (game == IntPtr.Zero) { gameStuck = false; return; }
      if (game != lastGame) { lastGame = game; fitTries = 0; gameStuck = false; }
      if (Native.IsIconic(game)) return;
      if (Native.FitGame(game, screen.Left, screen.Top, screen.Width, screen.Height - stripH)) { fitTries = 0; gameStuck = false; return; }
      fitTries++;
      if (fitTries >= 4) gameStuck = true;   // Fullscreen сам возвращает размер: подсказываем включить Windowed
    }

    void Place()
    {
      var screen = Screen.PrimaryScreen.Bounds;
      int stripH = StripHeight(screen);
      if (!gameStuck || n % 40 == 1) FitGame(screen, stripH);
      hint.Visible = gameStuck;
      // Панель задач тоже «поверх всех»: возвращаем полосу наверх, не забирая фокус.
      Native.SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
      var want = new Rectangle(screen.Left, screen.Bottom - stripH, screen.Width, stripH);
      if (Bounds != want)
      {
        Bounds = want;
        DoLayout();
        Invalidate(true);
      }
      PlaceWealth();
    }

    void OnTick()
    {
      n++;
      SyncWidgetFlags();
      if (n % 8 == 1)
      {
        game = FindGame();
        GameRunning = game != IntPtr.Zero;
        UpdateVisibility();
        if (Visible) Place();
      }
      if (!Visible) return;
      clock.Text = DateTime.Now.ToString("HH:mm");
      var e = sw.Elapsed;
      swLabel.Text = string.Format("{0:00}:{1:00}:{2:00}", (int)Math.Floor(e.TotalHours), e.Minutes, e.Seconds);
      if (refreshResetAt != DateTime.MinValue && DateTime.Now > refreshResetAt)
      {
        refreshResetAt = DateTime.MinValue;
        bRefresh.Text = Loc.Get("refresh");
      }
      if (n % 12 == 6) SetTheme();   // после перезагрузки страницы тема ставится заново
    }

    // ---- Виджеты на странице: YouTube и музыкальный плеер (фоновый поток, ~0,7 с)
    volatile bool wActive, wYt, wMu;
    volatile string wLang = "ru";

    void SyncWidgetFlags()
    {
      wActive = Visible && wealth != IntPtr.Zero;
      wYt = app.Cfg.YouTube;
      wMu = app.Cfg.Music;
      wLang = Loc.Lang;
    }

    // Тип Media трогаем только в этих методах: на старой Windows без медиа-сессий ошибка загрузки
    // вылетит здесь, внутри try, а не уронит весь поток.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static Dictionary<string, object> MediaState(ref object m, string thumb)
    {
      if (m == null) m = new Media();
      return ((Media)m).State(thumb);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void MediaCommand(object m, string a, double f) { ((Media)m).Command(a, f); }

    void WidgetLoop()
    {
      object media = null;
      bool mediaBroken = false;
      string pageThumb = "";
      var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
      DateTime lastErrLog = DateTime.MinValue;
      bool wasOn = false;
      while (true)
      {
        Thread.Sleep(700);
        bool on = wActive && (wYt || wMu);
        // Выключили в настройках — один раз убираем виджеты со страницы.
        if (!on && !(wasOn && wActive)) { wasOn = false; continue; }
        wasOn = on;
        try
        {
          Dictionary<string, object> st = null;
          if (wMu && on && !mediaBroken)
          {
            try { st = MediaState(ref media, pageThumb); }
            catch (Exception e)
            {
              if (e is TypeLoadException || e is FileNotFoundException || e is MissingMethodException || e is BadImageFormatException)
              { mediaBroken = true; App.Log("media unavailable: " + e.Message); }   // Windows старше 10 1809
              else
              {
                st = new Dictionary<string, object> { { "none", true } };
                if ((DateTime.Now - lastErrLog).TotalMinutes > 5) { App.Log("media: " + e.Message); lastErrLog = DateTime.Now; }
              }
            }
          }
          if (wMu && mediaBroken) st = new Dictionary<string, object> { { "none", true } };
          var args = new Dictionary<string, object> { { "lang", wLang }, { "yt", on && wYt }, { "mu", on && wMu }, { "st", st } };
          var res = Cdp.Eval(Widgets.Js + ";\nwindow.__exs.run(" + ser.Serialize(args) + ")");
          if (string.IsNullOrEmpty(res)) continue;
          var d = ser.Deserialize<Dictionary<string, object>>(res);
          object v;
          pageThumb = d.TryGetValue("k", out v) ? (v as string ?? "") : "";
          var cmds = d.TryGetValue("c", out v) ? v as System.Collections.ArrayList : null;
          if (cmds != null && media != null)
            foreach (var c in cmds)
            {
              var cd = c as Dictionary<string, object>;
              if (cd == null) continue;
              object a, f;
              cd.TryGetValue("a", out a);
              cd.TryGetValue("f", out f);
              try { MediaCommand(media, a as string, f == null ? 0 : Convert.ToDouble(f)); }
              catch (Exception e) { App.Log("media cmd: " + e.Message); }
            }
        }
        catch (Exception e)
        {
          if ((DateTime.Now - lastErrLog).TotalMinutes > 5) { App.Log("widgets: " + e.Message); lastErrLog = DateTime.Now; }
          Thread.Sleep(2000);
        }
      }
    }

    public void UpdateVisibility()
    {
      bool want = app.WantVisible(GameRunning);
      if (want && !Visible)
      {
        Show();
        Place();
        // Иначе панель задач остаётся поверх полосы. Но если активна игра, фокус у неё не забираем.
        if (game == IntPtr.Zero || Native.GetForegroundWindow() != game) Activate();
        if (GetWealth() == IntPtr.Zero) StartWealth();
      }
      else if (!want && Visible) Hide();
    }

    // ---- WealthyExile в отдельном Edge со своим профилем
    static string FindEdge()
    {
      var candidates = new[] {
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Microsoft\Edge\Application\msedge.exe"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Edge\Application\msedge.exe") };
      foreach (var c in candidates) if (File.Exists(c)) return c;
      foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
      {
        try
        {
          using (var key = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe"))
          {
            var v = key == null ? null : key.GetValue("") as string;
            if (v != null && File.Exists(v)) return v;
          }
        }
        catch { }
      }
      return null;
    }

    void StartWealth()
    {
      if (edgeExe == null) { App.Log("Microsoft Edge не найден"); return; }
      if ((DateTime.Now - edgeStartedAt).TotalSeconds < 15) return;
      edgeStartedAt = DateTime.Now;
      try
      {
        Process.Start(new ProcessStartInfo(edgeExe,
          "--user-data-dir=\"" + edgeData + "\" --app=https://wealthyexile.com/stash --no-first-run --remote-debugging-port=" + Cdp.Port) { UseShellExecute = false });
      }
      catch (Exception e) { App.Log("edge: " + e.Message); }
    }

    // Окно Edge: уже встроенное или ещё отдельное (только что открытое / оставшееся с прошлого запуска).
    IntPtr GetWealth()
    {
      if (wealth != IntPtr.Zero && Native.IsWindow(wealth)) return wealth;
      wealth = IntPtr.Zero;
      foreach (var pid in OwnEdgeProcesses(true))
      {
        try
        {
          using (var p = Process.GetProcessById(pid))
            if (p.MainWindowHandle != IntPtr.Zero) { wealth = p.MainWindowHandle; break; }
        }
        catch { }
      }
      return wealth;
    }

    // Процессы «нашего» Edge (с профилем ExileStrip). mainOnly — только главный процесс браузера.
    public static List<int> OwnEdgeProcesses(bool mainOnly)
    {
      var list = new List<int>();
      try
      {
        using (var s = new ManagementObjectSearcher("SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name='msedge.exe'"))
          foreach (ManagementObject o in s.Get())
          {
            var cl = o["CommandLine"] as string;
            if (cl != null && cl.Contains("ExileStrip") && (!mainOnly || !cl.Contains("--type="))) list.Add(Convert.ToInt32(o["ProcessId"]));
            o.Dispose();
          }
      }
      catch (Exception e) { App.Log("wmi: " + e.Message); }
      return list;
    }

    void PlaceWealth()
    {
      var h = GetWealth();
      if (h != IntPtr.Zero)
        Native.Embed(h, host.Handle, host.ClientSize.Width, host.ClientSize.Height, (int)Math.Round(TitleCut * app.Dpi));
    }

    void ShowRefreshState(string key)
    {
      bRefresh.Text = Loc.Get(key);
      refreshResetAt = DateTime.Now.AddSeconds(3);
    }

    // Жмёт на сайте кнопку синхронизации стеша (а не перезагружает страницу).
    public void RefreshChart()
    {
      if (GetWealth() == IntPtr.Zero) { StartWealth(); ShowRefreshState("opening"); return; }
      if (syncBusy) return;
      syncBusy = true;
      ThreadPool.QueueUserWorkItem(_ =>
      {
        string key;
        try
        {
          var r = Cdp.Eval(Cdp.SyncJs);
          key = r == "clicked" ? "syncing" : r == "disabled" ? "limited" : "nobtn";
        }
        catch (Exception e) { App.Log("sync: " + e.Message); key = "noedge"; }
        syncBusy = false;
        try { BeginInvoke((Action)(() => ShowRefreshState(key))); } catch { }
      });
    }

    void SetTheme()
    {
      if (wealth == IntPtr.Zero || themeBusy) return;
      themeBusy = true;
      ThreadPool.QueueUserWorkItem(_ =>
      {
        try { Cdp.Eval(Cdp.ThemeJs); } catch { }
        themeBusy = false;
      });
    }

    public void Shutdown()
    {
      tick.Stop();
      Native.Release(wealth);
      wealth = IntPtr.Zero;
    }
  }

  // ---------------------------------------------------------------- Окно настроек (как у Awakened PoE Trade)
  class SettingsForm : Form
  {
    readonly App app;
    readonly float k;
    readonly Label title, info, aboutName, aboutVer, about1, about2, about3, langLabel, updStatus;
    readonly GoldButton close, save, cancel, quit, github, logs, uninstall, updBtn;
    readonly Choice upd;
    readonly NavItem[] navs;
    readonly Panel[] pages;
    readonly Dictionary<string, HotkeyBox> boxes = new Dictionary<string, HotkeyBox>();
    readonly Dictionary<string, Label> rowLabels = new Dictionary<string, Label>();
    readonly Dictionary<string, Label> busy = new Dictionary<string, Label>();
    readonly Choice ru, en, auto, only, desk, yt, mu;

    int S(double v) { return Theme.S(k, v); }

    public SettingsForm(App app, int page)
    {
      this.app = app;
      k = app.Dpi;
      FormBorderStyle = FormBorderStyle.None;
      StartPosition = FormStartPosition.CenterScreen;
      ShowInTaskbar = true;
      TopMost = true;
      DoubleBuffered = true;
      KeyPreview = true;
      BackColor = Theme.Window;
      Icon = app.AppIcon;
      ClientSize = new Size(S(860), S(560));
      int w = ClientSize.Width, h = ClientSize.Height;
      var fText = new Font(Theme.Serif, 10.5f);
      var fBold = new Font(Theme.Serif, 10.5f, FontStyle.Bold);
      var fNav = new Font(Theme.Serif, 11f, FontStyle.Bold);

      // Заголовок окна: за него можно таскать.
      title = new Label { ForeColor = Theme.Gold, BackColor = Color.Transparent, Font = new Font(Theme.Serif, 11f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft };
      title.SetBounds(S(16), 0, w - S(80), S(38));
      title.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) Native.DragWindow(this); };
      Controls.Add(title);
      MouseDown += (s, e) => { if (e.Button == MouseButtons.Left && e.Y < S(38)) Native.DragWindow(this); };
      close = Btn("✕", w - S(48), S(5), S(38), S(28), new Font("Segoe UI Symbol", 10f), (s, e) => Close());

      // Меню слева.
      navs = new NavItem[3];
      for (int i = 0; i < 3; i++)
      {
        int idx = i;
        var nv = new NavItem { K = k, Font = fNav };
        nv.SetBounds(S(10), S(56) + i * S(44), S(184), S(38));
        nv.Click += (s, e) => ShowPage(idx);
        Controls.Add(nv);
        navs[i] = nv;
      }
      quit = Btn("", S(16), S(56) + 3 * S(44) + S(24), S(172), S(36), fBold, (s, e) => { Close(); app.Quit(); });

      // Страницы справа.
      pages = new Panel[3];
      for (int i = 0; i < 3; i++)
      {
        var p = new Panel { BackColor = Theme.Content, Visible = false };
        p.SetBounds(S(230), S(68), w - S(230) - S(34), h - S(68) - S(84));
        Controls.Add(p);
        pages[i] = p;
      }
      int pw = pages[0].Width;

      // Горячие клавиши.
      var hp = pages[0];
      info = new Label { ForeColor = Theme.GoldLight, BackColor = Theme.C("#1f160d"), Font = fText, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(S(10), 0, 0, 0) };
      info.SetBounds(0, 0, pw, S(34));
      hp.Controls.Add(info);
      for (int i = 0; i < Settings.HotkeyIds.Length; i++)
      {
        var id = Settings.HotkeyIds[i];
        int y = S(56) + i * S(48);
        var l = new Label { ForeColor = Theme.Parchment, BackColor = Color.Transparent, Font = fText, TextAlign = ContentAlignment.MiddleLeft };
        l.SetBounds(0, y, S(290), S(32));
        hp.Controls.Add(l);
        rowLabels[id] = l;
        var b = new HotkeyBox { K = k, Font = fBold, Spec = app.Cfg.Hotkeys[id] };
        b.SetBounds(S(296), y, S(210), S(32));
        b.TextChanged += (s, e) => { foreach (var bl in busy.Values) bl.Text = ""; };
        hp.Controls.Add(b);
        boxes[id] = b;
        var bl2 = new Label { ForeColor = Theme.Red, BackColor = Color.Transparent, Font = fText, TextAlign = ContentAlignment.MiddleLeft };
        bl2.SetBounds(S(514), y, pw - S(514), S(32));
        hp.Controls.Add(bl2);
        busy[id] = bl2;
      }

      // Основные.
      var gp = pages[1];
      langLabel = new Label { ForeColor = Theme.Parchment, BackColor = Color.Transparent, Font = fText, TextAlign = ContentAlignment.MiddleLeft };
      langLabel.SetBounds(0, 0, S(120), S(34));
      gp.Controls.Add(langLabel);
      ru = new Choice { K = k, Radio = true, Group = "lang", Font = fText, Text = "Русский", Checked = app.Cfg.Lang == "ru" };
      ru.SetBounds(S(130), 0, S(130), S(34));
      en = new Choice { K = k, Radio = true, Group = "lang", Font = fText, Text = "English", Checked = app.Cfg.Lang == "en" };
      en.SetBounds(S(270), 0, S(130), S(34));
      auto = new Choice { K = k, Font = fText, Checked = app.Cfg.Autostart };
      auto.SetBounds(0, S(56), pw, S(34));
      only = new Choice { K = k, Font = fText, Checked = app.Cfg.OnlyWithGame };
      only.SetBounds(0, S(98), pw, S(34));
      desk = new Choice { K = k, Font = fText, Checked = app.Cfg.DesktopIcon };
      desk.SetBounds(0, S(140), pw, S(34));
      yt = new Choice { K = k, Font = fText, Checked = app.Cfg.YouTube };
      yt.SetBounds(0, S(196), pw, S(34));
      mu = new Choice { K = k, Font = fText, Checked = app.Cfg.Music };
      mu.SetBounds(0, S(238), pw, S(34));
      upd = new Choice { K = k, Font = fText, Checked = app.Cfg.AutoUpdate };
      upd.SetBounds(0, S(280), pw, S(34));
      gp.Controls.AddRange(new Control[] { ru, en, auto, only, desk, yt, mu, upd });

      // О программе.
      var ap = pages[2];
      aboutName = new Label { Text = "Exile Strip", ForeColor = Theme.GoldLight, BackColor = Color.Transparent, Font = new Font(Theme.Serif, 20f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft };
      aboutName.SetBounds(0, 0, pw, S(44));
      aboutVer = new Label { ForeColor = Theme.Gold, BackColor = Color.Transparent, Font = fText };
      aboutVer.SetBounds(0, S(46), pw, S(24));
      about1 = new Label { ForeColor = Theme.Parchment, BackColor = Color.Transparent, Font = fText };
      about1.SetBounds(0, S(80), pw, S(48));
      about2 = new Label { ForeColor = Theme.Parchment, BackColor = Color.Transparent, Font = fText };
      about2.SetBounds(0, S(130), pw, S(48));
      about3 = new Label { ForeColor = Theme.C("#7a6845"), BackColor = Color.Transparent, Font = new Font(Theme.Serif, 9f) };
      about3.SetBounds(0, S(180), pw, S(40));
      ap.Controls.AddRange(new Control[] { aboutName, aboutVer, about1, about2, about3 });
      updBtn = Btn("", S(0), S(232), S(260), S(36), fBold, (s, e) => { if (app.Pending != null) app.ApplyUpdate(); else app.CheckUpdates(true); }, ap);
      updStatus = new Label { ForeColor = Theme.Gold, BackColor = Color.Transparent, Font = fText, TextAlign = ContentAlignment.MiddleLeft };
      updStatus.SetBounds(S(272), S(232), pw - S(272), S(36));
      ap.Controls.Add(updStatus);
      github = Btn("", S(0), S(280), S(220), S(36), fBold, (s, e) => Open("https://github.com/" + Updater.Repo), ap);
      logs = Btn("", S(232), S(280), S(220), S(36), fBold, (s, e) => { Directory.CreateDirectory(Settings.Dir); Open(Settings.Dir); }, ap);
      uninstall = Btn("", S(0), S(334), S(260), S(36), fBold, (s, e) => app.UninstallFromSettings(this), ap);
      uninstall.Danger = true;

      // Кнопки снизу.
      cancel = Btn("", w - S(24) - S(140), h - S(58), S(140), S(38), fBold, (s, e) => Close());
      save = Btn("", w - S(24) - S(140) - S(12) - S(170), h - S(58), S(170), S(38), fBold, (s, e) => Save());

      KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape && !(ActiveControl is HotkeyBox)) Close(); };
      SetTexts();
      ShowPage(page);
    }

    GoldButton Btn(string text, int x, int y, int w, int h, Font f, EventHandler onClick, Control parent = null)
    {
      var b = new GoldButton { Text = text, Font = f, K = k };
      b.SetBounds(x, y, w, h);
      b.Click += onClick;
      (parent ?? this).Controls.Add(b);
      return b;
    }

    static void Open(string target)
    {
      try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch { }
    }

    void SetTexts()
    {
      Text = Loc.Get("settingsTitle");
      title.Text = Loc.Get("settingsTitle");
      navs[0].Text = Loc.Get("tabHotkeys");
      navs[1].Text = Loc.Get("tabGeneral");
      navs[2].Text = Loc.Get("tabAbout");
      quit.Text = Loc.Get("quit");
      info.Text = "ⓘ  " + Loc.Get("clearHint");
      foreach (var id in Settings.HotkeyIds) rowLabels[id].Text = Loc.Get("hk_" + id);
      langLabel.Text = Loc.Get("lang");
      auto.Text = Loc.Get("autostart");
      only.Text = Loc.Get("onlyGame");
      desk.Text = Loc.Get("desktop");
      yt.Text = Loc.Get("ytOn");
      mu.Text = Loc.Get("muOn");
      upd.Text = Loc.Get("autoUpd");
      RefreshUpdate();
      aboutVer.Text = Loc.Get("version") + " " + Program.Version;
      about1.Text = Loc.Get("about1");
      about2.Text = Loc.Get("about2");
      about3.Text = Loc.Get("about3");
      github.Text = Loc.Get("github");
      logs.Text = Loc.Get("logs");
      uninstall.Text = Loc.Get("uninstall");
      save.Text = Loc.Get("save");
      cancel.Text = Loc.Get("cancel");
      foreach (Control c in Controls) c.Invalidate(true);
    }

    // Кнопка и строка состояния обновления в «О программе».
    public void RefreshUpdate()
    {
      updBtn.Text = app.Pending != null ? string.Format(Loc.Get("updNow"), app.Pending.Version) : Loc.Get("checkUpd");
      updStatus.Text = app.UpdStatus;
    }

    void ShowPage(int idx)
    {
      for (int i = 0; i < pages.Length; i++)
      {
        pages[i].Visible = i == idx;
        navs[i].Selected = i == idx;
        navs[i].Invalidate();
      }
    }

    void Save()
    {
      var s = app.Cfg.Clone();
      s.Lang = en.Checked ? "en" : "ru";
      s.Autostart = auto.Checked;
      s.OnlyWithGame = only.Checked;
      s.DesktopIcon = desk.Checked;
      s.YouTube = yt.Checked;
      s.Music = mu.Checked;
      s.AutoUpdate = upd.Checked;
      foreach (var id in Settings.HotkeyIds) s.Hotkeys[id] = boxes[id].Spec;

      // Одно сочетание на два действия не даём.
      bool dup = false;
      foreach (var id in Settings.HotkeyIds)
      {
        var spec = s.Hotkeys[id];
        bool d = !string.IsNullOrEmpty(spec) && Settings.HotkeyIds.Count(o => s.Hotkeys[o] == spec) > 1;
        busy[id].Text = d ? Loc.Get("dup") : "";
        dup |= d;
      }
      if (dup) { ShowPage(0); return; }

      var failed = app.ApplySettings(s);
      if (failed.Count == 0) { Close(); return; }
      app.SuspendHotkeys();   // пока окно открыто, клавиши не перехватываем
      SetTexts();
      foreach (var id in Settings.HotkeyIds) busy[id].Text = failed.Contains(id) ? Loc.Get("busy") : "";
      ShowPage(0);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
      var g = e.Graphics;
      g.SmoothingMode = SmoothingMode.AntiAlias;
      int w = ClientSize.Width, h = ClientSize.Height;
      using (var tb = new LinearGradientBrush(new Rectangle(0, 0, w, S(38)), Theme.C("#21170d"), Theme.Window, 90f)) g.FillRectangle(tb, 0, 0, w, S(38));
      Theme.Divider(g, k, 0, w, S(38));
      using (var p = new Pen(Theme.BronzeDk, Theme.T(k, 1))) g.DrawLine(p, S(204), S(46), S(204), h - S(12));
      var content = new Rectangle(S(216), S(54), w - S(216) - S(20), h - S(54) - S(76));
      using (var b = new SolidBrush(Theme.Content)) g.FillRectangle(b, content);
      Theme.Frame(g, k, content);
      using (var p = new Pen(Theme.Bronze, Theme.T(k, 2))) g.DrawRectangle(p, 0, 0, w - 1, h - 1);
    }
  }

  // ---------------------------------------------------------------- Установка в систему
  static class Installer
  {
    public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "ExileStrip");
    public static readonly string Exe = Path.Combine(Dir, "ExileStrip.exe");
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string UninstKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ExileStrip";
    static readonly string StartMenuLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Exile Strip.lnk");
    static readonly string DesktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Exile Strip.lnk");

    public static bool IsInstalledCopy
    {
      get { return string.Equals(Path.GetFullPath(Application.ExecutablePath), Path.GetFullPath(Exe), StringComparison.OrdinalIgnoreCase); }
    }

    // Копирует exe в папку программы, регистрирует в «Установленных приложениях», делает ярлык в «Пуске».
    public static bool Install()
    {
      try
      {
        Directory.CreateDirectory(Dir);
        // Старая копия могла только что закрыться и ещё держать файл: пробуем несколько раз.
        for (int i = 0; ; i++)
        {
          try { File.Copy(Application.ExecutablePath, Exe, true); break; }
          catch (IOException) { if (i >= 20) throw; Thread.Sleep(250); }
          catch (UnauthorizedAccessException) { if (i >= 20) throw; Thread.Sleep(250); }
        }
        // Файлы старой версии (PowerShell-скрипт и его установщик).
        foreach (var old in new[] { "exile-strip.ps1", "exile-strip.vbs", "install.ps1", "install.cmd", "uninstall.cmd", "README.md" })
          try { File.Delete(Path.Combine(Dir, old)); } catch { }
        using (var key = Registry.CurrentUser.CreateSubKey(UninstKey))
        {
          key.SetValue("DisplayName", "Exile Strip");
          key.SetValue("DisplayIcon", Exe);
          key.SetValue("DisplayVersion", Program.Version);
          key.SetValue("Publisher", "Exile Strip");
          key.SetValue("InstallLocation", Dir);
          key.SetValue("UninstallString", "\"" + Exe + "\" --uninstall");
          key.SetValue("NoModify", 1, RegistryValueKind.DWord);
          key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
          key.SetValue("EstimatedSize", (int)(new FileInfo(Exe).Length / 1024), RegistryValueKind.DWord);
        }
        MakeShortcut(StartMenuLnk);
        App.Log("installed to " + Dir);
        return true;
      }
      catch (Exception e) { App.Log("install: " + e); return false; }
    }

    // Автозапуск и ярлык на рабочем столе — по настройкам.
    public static void Sync(Settings s)
    {
      if (!IsInstalledCopy) return;
      try
      {
        using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
        {
          if (s.Autostart) key.SetValue("ExileStrip", "\"" + Exe + "\" --autostart");
          else key.DeleteValue("ExileStrip", false);
        }
        if (s.DesktopIcon) MakeShortcut(DesktopLnk);
        else if (File.Exists(DesktopLnk)) File.Delete(DesktopLnk);
        if (!File.Exists(StartMenuLnk)) MakeShortcut(StartMenuLnk);
      }
      catch (Exception e) { App.Log("sync: " + e.Message); }
    }

    static void MakeShortcut(string path)
    {
      var t = Type.GetTypeFromProgID("WScript.Shell");
      dynamic sh = Activator.CreateInstance(t);
      try
      {
        dynamic l = sh.CreateShortcut(path);
        l.TargetPath = Exe;
        l.WorkingDirectory = Dir;
        l.IconLocation = Exe + ",0";
        l.Description = "Exile Strip";
        l.Save();
        Marshal.FinalReleaseComObject(l);
      }
      finally { Marshal.FinalReleaseComObject(sh); }
    }

    public static void Uninstall(bool removeData)
    {
      try { using (var key = Registry.CurrentUser.CreateSubKey(RunKey)) key.DeleteValue("ExileStrip", false); } catch { }
      try { Registry.CurrentUser.DeleteSubKeyTree(UninstKey, false); } catch { }
      foreach (var l in new[] { StartMenuLnk, DesktopLnk }) try { if (File.Exists(l)) File.Delete(l); } catch { }
      if (removeData)
      {
        foreach (var pid in StripForm.OwnEdgeProcesses(false))
          try { using (var p = Process.GetProcessById(pid)) p.Kill(); } catch { }
        Thread.Sleep(1000);
        try { Directory.Delete(Settings.Dir, true); } catch { }
      }
      // Свой exe, пока он запущен, не удалить: удаляем папку чуть позже.
      if (Directory.Exists(Dir))
        Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"" + Dir + "\"")
          { CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden, UseShellExecute = false });
    }
  }

  // ---------------------------------------------------------------- Приложение в трее
  class App : ApplicationContext
  {
    static readonly object logLock = new object();
    public static void Log(string s)
    {
      try
      {
        lock (logLock)
        {
          Directory.CreateDirectory(Settings.Dir);
          File.AppendAllText(Path.Combine(Settings.Dir, "strip.log"), DateTime.Now.ToString("s") + " " + s + Environment.NewLine);
        }
      }
      catch { }
    }

    public Settings Cfg;
    public readonly StripForm Strip;
    public readonly Icon AppIcon;
    public readonly float Dpi = 1f;
    readonly NotifyIcon tray;
    readonly HotkeyWindow hk;
    SettingsForm settingsForm;
    bool userHidden, forceShow, hiddenTipShown, quitting, balloonIsUpdate;

    // ---- Обновления
    public Updater.Release Pending;
    public string UpdStatus = "";
    bool updBusy;
    readonly System.Windows.Forms.Timer updTimer = new System.Windows.Forms.Timer();

    void Balloon(string text, bool isUpdate = false)
    {
      balloonIsUpdate = isUpdate;
      tray.ShowBalloonTip(isUpdate ? 15000 : 8000, "Exile Strip", text, ToolTipIcon.Info);
    }

    void RefreshUpdateUi()
    {
      BuildMenu();
      if (settingsForm != null && !settingsForm.IsDisposed) settingsForm.RefreshUpdate();
    }

    // manual — нажали кнопку: показываем и «последняя версия», и ошибки.
    public void CheckUpdates(bool manual)
    {
      if (updBusy || quitting) return;
      updBusy = true;
      if (manual) { UpdStatus = Loc.Get("updChecking"); RefreshUpdateUi(); }
      ThreadPool.QueueUserWorkItem(_ =>
      {
        Updater.Release r = null;
        string err = null;
        try { r = Updater.Latest(); } catch (Exception e) { err = e.Message; }
        try
        {
          Strip.BeginInvoke((Action)(() =>
          {
            updBusy = false;
            if (err != null)
            {
              Log("update check: " + err);
              if (manual) UpdStatus = string.Format(Loc.Get("updFail"), err);
            }
            else if (r.IsNewer && r.Url != null)
            {
              bool fresh = Pending == null || Pending.Version != r.Version;
              Pending = r;
              UpdStatus = string.Format(Loc.Get("updAvail"), r.Version);
              if (fresh && !manual) Balloon(string.Format(Loc.Get("updBalloon"), r.Version), true);
            }
            else UpdStatus = manual ? Loc.Get("updLatest") + " (" + Program.Version + ")" : "";
            RefreshUpdateUi();
          }));
        }
        catch { }
      });
    }

    public void ApplyUpdate()
    {
      if (Pending == null || updBusy) return;
      updBusy = true;
      UpdStatus = Loc.Get("updDownloading");
      RefreshUpdateUi();
      var r = Pending;
      ThreadPool.QueueUserWorkItem(_ =>
      {
        try { Updater.Apply(r); }   // новый exe сам попросит эту копию закрыться
        catch (Exception e)
        {
          Log("update: " + e.Message);
          try
          {
            Strip.BeginInvoke((Action)(() =>
            {
              updBusy = false;
              UpdStatus = string.Format(Loc.Get("updFail"), e.Message);
              RefreshUpdateUi();
            }));
          }
          catch { }
        }
      });
    }

    public App(string mode)
    {
      Cfg = Settings.Load();
      Loc.Lang = Cfg.Lang;
      try { AppIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
      using (var g = Graphics.FromHwnd(IntPtr.Zero)) Dpi = g.DpiX / 96f;

      Strip = new StripForm(this);
      var unused = Strip.Handle;   // окно нужно для BeginInvoke из фоновых потоков

      tray = new NotifyIcon { Icon = TrayIcon(), Text = "Exile Strip", Visible = true };
      tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowSettings(); };
      tray.BalloonTipClicked += (s, e) => { if (balloonIsUpdate) ApplyUpdate(); };
      BuildMenu();

      hk = new HotkeyWindow();
      hk.Pressed += OnHotkey;
      RegisterHotkeys();

      Installer.Sync(Cfg);
      ListenSignals();
      if (mode == "welcome") Balloon(Loc.Get("welcome"));
      else if (mode == "updated") Balloon(string.Format(Loc.Get("updated"), Program.Version));
      Strip.StartTimer();

      // Автопроверка: через 20 с после старта, потом раз в 6 часов.
      updTimer.Interval = 20000;
      updTimer.Tick += (s, e) => { updTimer.Interval = 6 * 3600 * 1000; if (Cfg.AutoUpdate) CheckUpdates(false); };
      updTimer.Start();
      Log("start " + Program.Version + " (pid " + Process.GetCurrentProcess().Id + ")");
    }

    Icon TrayIcon()
    {
      var size = SystemInformation.SmallIconSize.Width;
      using (var bmp = Theme.Logo(size))
      {
        var h = bmp.GetHicon();
        var ico = (Icon)Icon.FromHandle(h).Clone();
        Native.DestroyIcon(h);
        return ico;
      }
    }

    class MenuColors : ProfessionalColorTable
    {
      public override Color MenuItemSelected { get { return Theme.C("#2c1f10"); } }
      public override Color MenuItemBorder { get { return Theme.Bronze; } }
      public override Color MenuBorder { get { return Theme.Bronze; } }
      public override Color ToolStripDropDownBackground { get { return Theme.Window; } }
      public override Color ImageMarginGradientBegin { get { return Theme.Window; } }
      public override Color ImageMarginGradientMiddle { get { return Theme.Window; } }
      public override Color ImageMarginGradientEnd { get { return Theme.Window; } }
      public override Color SeparatorDark { get { return Theme.BronzeDk; } }
      public override Color SeparatorLight { get { return Theme.BronzeDk; } }
    }

    void BuildMenu()
    {
      var m = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new MenuColors()), ShowImageMargin = false, Font = new Font(Theme.Serif, 10.5f) };
      Func<string, EventHandler, ToolStripMenuItem> item = (text, h) => { var i = new ToolStripMenuItem(text, null, h) { ForeColor = Theme.GoldLight }; return i; };
      var settings = item(Loc.Get("menuSettings"), (s, e) => ShowSettings());
      settings.Font = new Font(Theme.Serif, 10.5f, FontStyle.Bold);
      m.Items.Add(settings);
      m.Items.Add(item(Loc.Get("menuToggle"), (s, e) => ToggleStrip()));
      m.Items.Add(new ToolStripSeparator());
      if (Pending != null)
      {
        var up = item(string.Format(Loc.Get("updNow"), Pending.Version), (s, e) => ApplyUpdate());
        up.Font = new Font(Theme.Serif, 10.5f, FontStyle.Bold);
        up.ForeColor = Theme.C("#fff0c8");
        m.Items.Add(up);
      }
      else m.Items.Add(item(Loc.Get("checkUpd"), (s, e) => { CheckUpdates(true); ShowSettings(2); }));
      m.Items.Add(item(Loc.Get("menuQuit"), (s, e) => Quit()));
      var old = tray.ContextMenuStrip;
      tray.ContextMenuStrip = m;
      if (old != null) old.Dispose();
    }

    // Второй запуск просит открыть настройки; установщик новой версии просит закрыться.
    void ListenSignals()
    {
      var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\ExileStrip.Show");
      var quit = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\ExileStrip.Quit");
      var t = new Thread(() =>
      {
        while (true)
        {
          int i = WaitHandle.WaitAny(new WaitHandle[] { show, quit });
          try
          {
            if (i == 0) Strip.BeginInvoke((Action)(() => ShowSettings()));
            else { Strip.BeginInvoke((Action)Quit); return; }
          }
          catch { return; }
        }
      });
      t.IsBackground = true;
      t.Start();
    }

    // ---- Полоса
    public bool WantVisible(bool gameRunning)
    {
      return !userHidden && (gameRunning || forceShow || !Cfg.OnlyWithGame);
    }

    public void ToggleStrip()
    {
      if (Strip.Visible) HideStrip();
      else
      {
        userHidden = false;
        forceShow = !Strip.GameRunning;   // показать и без игры; с игрой — до её закрытия
        Strip.UpdateVisibility();
      }
    }

    public void HideStrip()
    {
      userHidden = true;
      forceShow = false;
      Strip.UpdateVisibility();
      if (!hiddenTipShown)
      {
        hiddenTipShown = true;
        var key = Cfg.Hotkeys["toggle"];
        var text = string.IsNullOrEmpty(key) ? Loc.Get("hiddenTipNoKey") : string.Format(Loc.Get("hiddenTip"), Hotkey.Display(key));
        tray.ShowBalloonTip(5000, "Exile Strip", text, ToolTipIcon.Info);
      }
    }

    // ---- Горячие клавиши
    void OnHotkey(string id)
    {
      switch (id)
      {
        case "toggle": ToggleStrip(); break;
        case "startstop": Strip.StartStop(); break;
        case "reset": Strip.ResetStopwatch(); break;
        case "refresh": Strip.RefreshChart(); break;
        case "settings": ShowSettings(); break;
      }
    }

    public List<string> RegisterHotkeys()
    {
      hk.Clear();
      var failed = new List<string>();
      foreach (var id in Settings.HotkeyIds)
        if (!hk.Register(id, Cfg.Hotkeys[id])) { failed.Add(id); Log("hotkey taken: " + id + " " + Cfg.Hotkeys[id]); }
      return failed;
    }

    public void SuspendHotkeys() { hk.Clear(); }

    // ---- Настройки
    public void ShowSettings(int page = 0)
    {
      if (quitting) return;
      if (settingsForm != null && !settingsForm.IsDisposed) { settingsForm.Activate(); return; }
      SuspendHotkeys();   // чтобы поле могло поймать уже назначенное сочетание
      settingsForm = new SettingsForm(this, page);
      settingsForm.FormClosed += (s, e) => { settingsForm = null; if (!quitting) RegisterHotkeys(); };
      settingsForm.Show();
      settingsForm.Activate();
    }

    public List<string> ApplySettings(Settings s)
    {
      Cfg = s;
      Cfg.Save();
      Loc.Lang = Cfg.Lang;
      Strip.SetTexts();
      BuildMenu();
      Installer.Sync(Cfg);
      Strip.UpdateVisibility();
      return RegisterHotkeys();
    }

    public void UninstallFromSettings(Form owner)
    {
      if (MessageBox.Show(owner, Loc.Get("uninstallAsk"), "Exile Strip", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
      bool data = MessageBox.Show(owner, Loc.Get("uninstallData"), "Exile Strip", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
      Shutdown();
      Installer.Uninstall(data);
      MessageBox.Show(Loc.Get("uninstalled"), "Exile Strip", MessageBoxButtons.OK, MessageBoxIcon.Information);
      ExitThread();
    }

    void Shutdown()
    {
      if (quitting) return;
      quitting = true;
      if (settingsForm != null && !settingsForm.IsDisposed) settingsForm.Close();
      updTimer.Stop();
      hk.Dispose();
      tray.Visible = false;
      tray.Dispose();
      Strip.Shutdown();
      Log("quit");
    }

    public void Quit()
    {
      Shutdown();
      ExitThread();
    }
  }

  // ---------------------------------------------------------------- Точка входа
  static class Program
  {
    public const string Version = "2.2.1";
    const string MutexName = @"Local\ExileStrip.App";

    [STAThread]
    static void Main(string[] args)
    {
      Native.SetProcessDPIAware();
      Application.EnableVisualStyles();
      Application.SetCompatibleTextRenderingDefault(false);
      Func<string, bool> has = a => args.Any(x => string.Equals(x, a, StringComparison.OrdinalIgnoreCase));

      if (has("--uninstall"))
      {
        Loc.Lang = Settings.Load().Lang;
        if (MessageBox.Show(Loc.Get("uninstallAsk"), "Exile Strip", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        bool data = MessageBox.Show(Loc.Get("uninstallData"), "Exile Strip", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        StopRunning();
        Installer.Uninstall(data);
        MessageBox.Show(Loc.Get("uninstalled"), "Exile Strip", MessageBoxButtons.OK, MessageBoxIcon.Information);
        return;
      }

      // Запуск из «Загрузок» и т.п.: ставим себя в папку программы и запускаемся оттуда.
      if (!Installer.IsInstalledCopy && !has("--portable"))
      {
        StopRunning();
        if (Installer.Install())
        {
          Process.Start(new ProcessStartInfo(Installer.Exe, has("--updated") ? "--updated" : "--welcome") { UseShellExecute = false, WorkingDirectory = Installer.Dir });
          return;
        }
      }

      bool created;
      var mutex = new Mutex(true, MutexName, out created);
      if (!created)
      {
        // Уже работает: пусть откроет настройки.
        try { using (var e = EventWaitHandle.OpenExisting(@"Local\ExileStrip.Show")) e.Set(); } catch { }
        return;
      }
      KillScriptStrips();
      try { Application.Run(new App(has("--welcome") ? "welcome" : has("--updated") ? "updated" : "")); }
      catch (Exception e) { App.Log("ERROR: " + e); }
      GC.KeepAlive(mutex);
    }

    // Просит работающую копию закрыться и ждёт; не закрылась — завершает.
    static void StopRunning()
    {
      try { using (var e = EventWaitHandle.OpenExisting(@"Local\ExileStrip.Quit")) e.Set(); }
      catch { return; }
      for (int i = 0; i < 50; i++)
      {
        using (var m = new Mutex(false, MutexName))
        {
          try { if (m.WaitOne(0)) { m.ReleaseMutex(); return; } }
          catch (AbandonedMutexException) { m.ReleaseMutex(); return; }
        }
        Thread.Sleep(100);
      }
      int me = Process.GetCurrentProcess().Id;
      foreach (var p in Process.GetProcessesByName("ExileStrip"))
        try { if (p.Id != me) { p.Kill(); p.WaitForExit(3000); } } catch { }
    }

    // Полосы старой версии (PowerShell-скрипт), чтобы две полосы не тянули окно WealthyExile друг к другу.
    static void KillScriptStrips()
    {
      try
      {
        using (var s = new ManagementObjectSearcher("SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name='powershell.exe'"))
          foreach (ManagementObject o in s.Get())
          {
            var cl = o["CommandLine"] as string;
            if (cl != null && cl.IndexOf("exile-strip.ps1", StringComparison.OrdinalIgnoreCase) >= 0)
              try { using (var p = Process.GetProcessById(Convert.ToInt32(o["ProcessId"]))) p.Kill(); } catch { }
            o.Dispose();
          }
      }
      catch { }
    }
  }
}
