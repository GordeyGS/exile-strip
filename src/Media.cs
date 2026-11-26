// Что сейчас играет в Windows (Spotify, Яндекс Музыка, YouTube в браузере...) и управление им:
// системные медиа-сессии Windows 10 1809+ (GlobalSystemMediaTransportControls).
// Отдельный файл без System.Drawing: у WinRT свои Point/Size, имена бы конфликтовали.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace ExileStrip
{
  class Media
  {
    GlobalSystemMediaTransportControlsSessionManager mgr;
    string thumbKey = "", thumbData;
    DateTime thumbTriedAt = DateTime.MinValue;

    // Ждём WinRT-операцию без вспомогательной библиотеки (её нет без Windows SDK).
    static T W<T>(IAsyncOperation<T> op, int ms = 3000)
    {
      var sw = Stopwatch.StartNew();
      while (op.Status == AsyncStatus.Started)
      {
        if (sw.ElapsedMilliseconds > ms) { op.Cancel(); throw new TimeoutException("media"); }
        Thread.Sleep(5);
      }
      if (op.Status != AsyncStatus.Completed) throw new Exception(op.ErrorCode != null ? op.ErrorCode.Message : "media: " + op.Status);
      return op.GetResults();
    }

    GlobalSystemMediaTransportControlsSession Session()
    {
      if (mgr == null) mgr = W(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
      return mgr.GetCurrentSession();
    }

    // Состояние для плеера на странице. Обложку шлём, только если у страницы другая (pageThumbKey).
    public Dictionary<string, object> State(string pageThumbKey)
    {
      var d = new Dictionary<string, object>();
      var s = Session();
      if (s == null) { d["none"] = true; return d; }
      var p = W(s.TryGetMediaPropertiesAsync());
      var pb = s.GetPlaybackInfo();
      var t = s.GetTimelineProperties();
      bool playing = pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
      double dur = (t.EndTime - t.StartTime).TotalSeconds;
      double pos = (t.Position - t.StartTime).TotalSeconds;
      if (playing && t.LastUpdatedTime.Year > 2000) pos += (DateTimeOffset.Now - t.LastUpdatedTime).TotalSeconds;
      if (dur > 0) pos = Math.Max(0, Math.Min(dur, pos)); else pos = 0;

      string app = s.SourceAppUserModelId ?? "";
      int bang = app.LastIndexOf('!');
      if (bang >= 0) app = app.Substring(bang + 1);
      if (app.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) app = app.Substring(0, app.Length - 4);

      d["title"] = p.Title ?? "";
      d["artist"] = string.IsNullOrEmpty(p.Artist) ? (p.AlbumArtist ?? "") : p.Artist;
      d["app"] = app;
      d["playing"] = playing;
      d["pos"] = Math.Round(pos, 1);
      d["dur"] = Math.Round(dur, 1);
      var c = pb.Controls;
      d["canSeek"] = c.IsPlaybackPositionEnabled && dur > 0;
      d["canNext"] = c.IsNextEnabled;
      d["canPrev"] = c.IsPreviousEnabled;

      // Обложка: читаем при смене трека; если её ещё нет (плееры присылают позже) — пробуем раз в 3 с.
      string key = (s.SourceAppUserModelId ?? "") + "|" + p.Title + "|" + p.Artist;
      if (key != thumbKey) { thumbKey = key; thumbData = null; thumbTriedAt = DateTime.MinValue; }
      if (thumbData == null && p.Thumbnail != null && (DateTime.Now - thumbTriedAt).TotalSeconds > 3)
      {
        thumbTriedAt = DateTime.Now;
        try { thumbData = ReadThumb(p.Thumbnail); } catch { }
      }
      string sentKey = thumbData == null ? "" : thumbKey + "#" + thumbData.Length;
      d["thumbKey"] = sentKey;
      if (thumbData != null && pageThumbKey != sentKey) d["thumb"] = thumbData;
      return d;
    }

    static string ReadThumb(IRandomAccessStreamReference r)
    {
      using (var st = W(r.OpenReadAsync()))
      {
        if (st.Size == 0 || st.Size > 3000000) return null;
        using (var dr = new DataReader(st.GetInputStreamAt(0)))
        {
          uint n = W(dr.LoadAsync((uint)st.Size));
          var bytes = new byte[n];
          dr.ReadBytes(bytes);
          var type = string.IsNullOrEmpty(st.ContentType) ? "image/png" : st.ContentType;
          return "data:" + type + ";base64," + Convert.ToBase64String(bytes);
        }
      }
    }

    public void Command(string a, double f)
    {
      var s = Session();
      if (s == null) return;
      switch (a)
      {
        case "prev": W(s.TrySkipPreviousAsync()); break;
        case "next": W(s.TrySkipNextAsync()); break;
        case "toggle": W(s.TryTogglePlayPauseAsync()); break;
        case "seek":
          var t = s.GetTimelineProperties();
          var target = t.StartTime + TimeSpan.FromSeconds(Math.Max(0, Math.Min(1, f)) * (t.EndTime - t.StartTime).TotalSeconds);
          W(s.TryChangePlaybackPositionAsync(target.Ticks));
          break;
      }
    }
  }
}
