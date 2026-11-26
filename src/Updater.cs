// Обновление из GitHub Releases: смотрим последний релиз, скачиваем ExileStrip.exe и запускаем его.
// Новый exe сам попросит работающую копию закрыться, заменит её в папке программы и запустится оттуда.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace ExileStrip
{
  static class Updater
  {
    public const string Repo = "GordeyGS/exile-strip";
    const string Agent = "ExileStrip-updater";

    public class Release
    {
      public string Version, Url, Page;
      public bool IsNewer
      {
        get
        {
          System.Version a, b;
          return System.Version.TryParse(Version, out a) && System.Version.TryParse(Program.Version, out b) && a > b;
        }
      }
    }

    static Updater()
    {
      try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
    }

    // Последний релиз на GitHub (без черновиков и пре-релизов).
    public static Release Latest()
    {
      var req = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + Repo + "/releases/latest");
      req.UserAgent = Agent;
      req.Accept = "application/vnd.github+json";
      req.Timeout = 15000;
      string body;
      using (var resp = req.GetResponse())
      using (var rd = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) body = rd.ReadToEnd();
      var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(body);
      object v;
      var r = new Release();
      if (d.TryGetValue("tag_name", out v)) r.Version = ((v as string) ?? "").TrimStart('v', 'V');
      if (d.TryGetValue("html_url", out v)) r.Page = v as string;
      if (d.TryGetValue("assets", out v) && v is ArrayList)
        foreach (var a in (ArrayList)v)
        {
          var ad = a as Dictionary<string, object>;
          object name, url;
          if (ad != null && ad.TryGetValue("name", out name) && string.Equals(name as string, "ExileStrip.exe", StringComparison.OrdinalIgnoreCase)
              && ad.TryGetValue("browser_download_url", out url))
            r.Url = url as string;
        }
      return r;
    }

    // Скачивает exe релиза во временную папку и запускает его. Дальше обновление идёт само.
    public static void Apply(Release r)
    {
      if (r == null || string.IsNullOrEmpty(r.Url)) throw new Exception("ExileStrip.exe not found in the release");
      var dir = Path.Combine(Path.GetTempPath(), "ExileStrip-update");
      Directory.CreateDirectory(dir);
      var file = Path.Combine(dir, "ExileStrip.exe");
      var tmp = file + ".part";
      using (var wc = new WebClient())
      {
        wc.Headers[HttpRequestHeader.UserAgent] = Agent;
        wc.DownloadFile(r.Url, tmp);
      }
      // Проверка, что скачался именно exe, а не страница с ошибкой.
      var head = new byte[2];
      using (var fs = File.OpenRead(tmp)) fs.Read(head, 0, 2);
      if (new FileInfo(tmp).Length < 50000 || head[0] != 'M' || head[1] != 'Z') { File.Delete(tmp); throw new Exception("bad download"); }
      if (File.Exists(file)) File.Delete(file);
      File.Move(tmp, file);
      App.Log("update " + Program.Version + " -> " + r.Version);
      Process.Start(new ProcessStartInfo(file, "--updated") { UseShellExecute = false, WorkingDirectory = dir });
    }
  }
}
