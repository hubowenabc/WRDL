using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace WRDL
{
    public class Segment
    {
        public long Start;
        public long End;
        public long Pos;
        public string PartPath;
        public bool Finished;
    }

    public class DownloadTask
    {
        public string Id = Guid.NewGuid().ToString("N").Substring(0, 10);
        public string Url;
        public string FileName;
        public string SaveDir;
        public Dictionary<string, string> Headers = new Dictionary<string, string>();
        public long Total;
        public long Downloaded;
        public int Connections = 16;
        public string Status = "等待";
        public string Error = "";
        public bool SupportsRange;
        public bool CancelRequested;
        public bool Paused;
        public double Speed;

        public List<Segment> Segs = new List<Segment>();
        public object Sync = new object();
        public long LastTickDownloaded;
        public DateTime LastTick = DateTime.Now;

        public string FinalPath { get { return Path.Combine(SaveDir, FileName); } }
        public string StatePath { get { return Path.Combine(SaveDir, FileName + ".wrdl.json"); } }

        public int Percent
        {
            get
            {
                if (Total <= 0) return 0;
                long d = Downloaded;
                int p = (int)(d * 100 / Total);
                if (p > 100) p = 100;
                return p;
            }
        }

        public string SizeText
        {
            get { return Util.Human(Total); }
        }

        public string SpeedText
        {
            get
            {
                if (Status == "下载中") return Util.Human((long)Speed) + "/s";
                return "";
            }
        }
    }

    public static class Util
    {
        public static string Human(long bytes)
        {
            if (bytes < 0) return "-";
            if (bytes >= 1099511627776L) return (bytes / 1099511627776.0).ToString("0.00") + " TB";
            if (bytes >= 1073741824L) return (bytes / 1073741824.0).ToString("0.00") + " GB";
            if (bytes >= 1048576L) return (bytes / 1048576.0).ToString("0.0") + " MB";
            if (bytes >= 1024L) return (bytes / 1024.0).ToString("0") + " KB";
            return bytes + " B";
        }

        public static string SafeFileName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "未命名文件";
            foreach (char c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            name = name.Trim();
            if (name.Length > 120) name = name.Substring(0, 120);
            return name.Length == 0 ? "未命名文件" : name;
        }

        public static string GuessName(string url, string contentDisposition)
        {
            if (!string.IsNullOrEmpty(contentDisposition))
            {
                int i = contentDisposition.IndexOf("filename=", StringComparison.OrdinalIgnoreCase);
                if (i >= 0)
                {
                    string n = contentDisposition.Substring(i + 9).Trim().Trim('"', '\'');
                    n = Uri.UnescapeDataString(n);
                    if (n.Length > 0) return SafeFileName(n);
                }
            }
            try
            {
                var u = new Uri(url);
                string n = Uri.UnescapeDataString(Path.GetFileName(u.AbsolutePath));
                if (!string.IsNullOrEmpty(n)) return SafeFileName(n);
            }
            catch { }
            return "download_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
        }
    }

    public class DownloadEngine
    {
        public const string DefaultUa = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/122.0.0.0 Safari/537.36";

        static DownloadEngine()
        {
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls | SecurityProtocolType.Ssl3;
            }
            catch { }
            ServicePointManager.DefaultConnectionLimit = 64;
            try { ServicePointManager.Expect100Continue = false; } catch { }
        }

        public event Action<DownloadTask> TaskChanged;

        void Notify(DownloadTask t)
        {
            var h = TaskChanged;
            if (h != null) { try { h(t); } catch { } }
        }

        public static HttpWebRequest CreateRequest(string url, Dictionary<string, string> headers, string method)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = method;
            req.UserAgent = DefaultUa;
            req.AllowAutoRedirect = true;
            req.Timeout = 30000;
            req.ReadWriteTimeout = 60000;
            req.KeepAlive = true;
            req.AutomaticDecompression = DecompressionMethods.None;
            if (headers != null)
            {
                foreach (var kv in headers)
                {
                    if (string.IsNullOrEmpty(kv.Key) || string.IsNullOrEmpty(kv.Value)) continue;
                    string k = kv.Key.ToLowerInvariant();
                    if (k == "user-agent") req.UserAgent = kv.Value;
                    else if (k == "referer") req.Referer = kv.Value;
                    else if (k == "range") req.Headers["Range"] = kv.Value;
                    else if (k == "accept") req.Accept = kv.Value;
                    else
                    {
                        try { req.Headers[kv.Key] = kv.Value; }
                        catch { }
                    }
                }
            }
            return req;
        }

        /// <summary>探测文件大小与是否支持分段</summary>
        public void Probe(DownloadTask t)
        {
            t.Status = "解析中";
            Notify(t);
            try
            {
                var req = CreateRequest(t.Url, t.Headers, "GET");
                req.AddRange(0, 0);
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    string cr = resp.Headers["Content-Range"];
                    string disp = resp.Headers["Content-Disposition"];
                    if (!string.IsNullOrEmpty(cr))
                    {
                        // bytes 0-0/12345
                        int slash = cr.LastIndexOf('/');
                        if (slash > 0)
                        {
                            long total;
                            if (long.TryParse(cr.Substring(slash + 1), out total)) t.Total = total;
                        }
                        t.SupportsRange = true;
                    }
                    else
                    {
                        t.Total = resp.ContentLength;
                        t.SupportsRange = false;
                    }
                    if (string.IsNullOrEmpty(t.FileName))
                        t.FileName = Util.GuessName(t.Url, disp);
                }
                if (t.Total <= 0)
                {
                    // 不支持 Range 的探测失败，退回普通 HEAD
                    try
                    {
                        var h = CreateRequest(t.Url, t.Headers, "HEAD");
                        using (var r2 = (HttpWebResponse)h.GetResponse())
                        {
                            if (r2.ContentLength > 0) t.Total = r2.ContentLength;
                            if (string.IsNullOrEmpty(t.FileName))
                                t.FileName = Util.GuessName(t.Url, r2.Headers["Content-Disposition"]);
                        }
                    }
                    catch { }
                }
                t.Status = "等待";
                Notify(t);
            }
            catch (Exception ex)
            {
                t.Status = "失败";
                t.Error = ex.Message;
                Notify(t);
                throw;
            }
        }

        public void Start(DownloadTask t)
        {
            if (t.CancelRequested) return;
            if (!Directory.Exists(t.SaveDir)) Directory.CreateDirectory(t.SaveDir);

            if (t.Total <= 0 || t.Segs.Count == 0)
            {
                try { Probe(t); }
                catch { return; }
                BuildSegments(t);
            }

            t.Paused = false;
            t.CancelRequested = false;
            t.Status = "下载中";
            t.LastTick = DateTime.Now;
            t.LastTickDownloaded = t.Downloaded;
            Notify(t);

            if (!t.SupportsRange)
            {
                var th = new Thread(delegate () { SingleStream(t); });
                th.IsBackground = true;
                th.Start();
                return;
            }

            foreach (var seg in t.Segs)
            {
                if (seg.Finished) continue;
                var s = seg;
                var th = new Thread(delegate () { SegmentWorker(t, s); });
                th.IsBackground = true;
                th.Start();
            }
        }

        void BuildSegments(DownloadTask t)
        {
            t.Segs.Clear();
            t.Downloaded = 0;
            if (t.Total <= 0 || !t.SupportsRange)
            {
                var one = new Segment();
                one.Start = 0;
                one.End = t.Total > 0 ? t.Total - 1 : -1;
                one.Pos = 0;
                one.PartPath = t.FinalPath + ".wrdl.part";
                t.Segs.Add(one);
                return;
            }

            int n = t.Connections;
            if (n < 1) n = 1;
            if (n > 32) n = 32;
            long per = t.Total / n;
            if (per < 262144) { n = 1; per = t.Total; }

            for (int i = 0; i < n; i++)
            {
                var seg = new Segment();
                seg.Start = per * i;
                seg.End = (i == n - 1) ? t.Total - 1 : per * (i + 1) - 1;
                seg.PartPath = t.FinalPath + ".wrdl.p" + i;
                long existing = 0;
                try { if (File.Exists(seg.PartPath)) existing = new FileInfo(seg.PartPath).Length; }
                catch { }
                long segLen = seg.End - seg.Start + 1;
                if (existing > segLen) existing = segLen;
                seg.Pos = existing;
                seg.Finished = (existing >= segLen);
                t.Segs.Add(seg);
                t.Downloaded += existing;
            }
        }

        void SegmentWorker(DownloadTask t, Segment seg)
        {
            int attempt = 0;
            while (true)
            {
                if (t.CancelRequested || t.Paused) return;
                if (seg.Finished) break;
                try
                {
                    long from = seg.Start + seg.Pos;
                    if (from > seg.End) { seg.Finished = true; break; }

                    var req = CreateRequest(t.Url, t.Headers, "GET");
                    req.AddRange(from, seg.End);
                    using (var resp = (HttpWebResponse)req.GetResponse())
                    using (var src = resp.GetResponseStream())
                    using (var fs = new FileStream(seg.PartPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                    {
                        var buf = new byte[262144];
                        while (true)
                        {
                            if (t.CancelRequested || t.Paused) return;
                            int n = src.Read(buf, 0, buf.Length);
                            if (n <= 0) break;
                            fs.Write(buf, 0, n);
                            seg.Pos += n;
                            lock (t.Sync) t.Downloaded += n;
                        }
                    }
                    if (seg.Start + seg.Pos > seg.End) { seg.Finished = true; }
                    attempt = 0;
                    if (seg.Finished) break;
                }
                catch (Exception ex)
                {
                    if (t.CancelRequested || t.Paused) return;
                    attempt++;
                    t.Error = ex.Message;
                    if (attempt >= 5)
                    {
                        lock (t.Sync)
                        {
                            if (t.Status != "暂停") t.Status = "失败";
                        }
                        Notify(t);
                        return;
                    }
                    Thread.Sleep(800 * attempt);
                }
            }

            bool allDone;
            lock (t.Sync)
            {
                allDone = true;
                foreach (var s in t.Segs) if (!s.Finished) { allDone = false; break; }
            }
            if (allDone && !t.CancelRequested) Finish(t);
        }

        void SingleStream(DownloadTask t)
        {
            var seg = t.Segs[0];
            try
            {
                var req = CreateRequest(t.Url, t.Headers, "GET");
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var src = resp.GetResponseStream())
                using (var fs = new FileStream(seg.PartPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
                {
                    if (t.Total <= 0) { t.Total = resp.ContentLength; Notify(t); }
                    var buf = new byte[262144];
                    while (true)
                    {
                        if (t.CancelRequested || t.Paused) return;
                        int n = src.Read(buf, 0, buf.Length);
                        if (n <= 0) break;
                        fs.Write(buf, 0, n);
                        seg.Pos += n;
                        lock (t.Sync) t.Downloaded += n;
                    }
                }
                seg.Finished = true;
                Finish(t);
            }
            catch (Exception ex)
            {
                if (t.CancelRequested || t.Paused) return;
                t.Status = "失败";
                t.Error = ex.Message;
                Notify(t);
            }
        }

        void Finish(DownloadTask t)
        {
            lock (t.Sync)
            {
                if (t.Status == "已完成" || t.Status == "合并中") return;
                t.Status = "合并中";
            }
            try
            {
                string target = t.FinalPath;
                if (t.Segs.Count == 1)
                {
                    string part = t.Segs[0].PartPath;
                    if (File.Exists(target)) File.Delete(target);
                    File.Move(part, target);
                }
                else
                {
                    using (var dst = new FileStream(target, FileMode.Create, FileAccess.Write))
                    {
                        foreach (var s in t.Segs)
                        {
                            using (var src = new FileStream(s.PartPath, FileMode.Open, FileAccess.Read))
                            {
                                var buf = new byte[1048576];
                                int n;
                                while ((n = src.Read(buf, 0, buf.Length)) > 0) dst.Write(buf, 0, n);
                            }
                        }
                    }
                    foreach (var s in t.Segs) { try { File.Delete(s.PartPath); } catch { } }
                }
                if (t.Total <= 0) t.Total = t.Downloaded;
                lock (t.Sync) { t.Status = "已完成"; t.Downloaded = t.Total; }
                Notify(t);
            }
            catch (Exception ex)
            {
                lock (t.Sync) { t.Status = "失败"; t.Error = "合并文件失败：" + ex.Message; }
                Notify(t);
            }
        }

        public void Pause(DownloadTask t)
        {
            t.Paused = true;
            lock (t.Sync) t.Status = "暂停";
            Notify(t);
        }

        public void Resume(DownloadTask t)
        {
            if (t.Status == "已完成") return;
            t.Paused = false;
            Start(t);
        }

        public void Cancel(DownloadTask t)
        {
            t.CancelRequested = true;
            lock (t.Sync) t.Status = "已删除";
            Notify(t);
        }
    }
}
