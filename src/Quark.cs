using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace WRDL
{
    public class PanAccount
    {
        public string XmlPath;
        public string Nick;
        public string Cookie;
        public string Pan = "quark";
        public override string ToString() { return Nick + "（" + Pan + "）"; }
    }

    public static class PanAccounts
    {
        public static List<string> CandidateDirs()
        {
            var list = new List<string>();
            string desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            list.Add(Path.Combine(desk, "GeZi", "accounts"));
            list.Add(Path.Combine(desk, "GeZi", "Assets"));
            string lad = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            list.Add(Path.Combine(lad, "GeZi", "accounts"));
            string ad = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            list.Add(Path.Combine(ad, "GeZi", "accounts"));
            return list;
        }

        public static string SecretKeyPath()
        {
            string lad = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string p = Path.Combine(lad, "GeZi", "secret.key");
            return File.Exists(p) ? p : null;
        }

        public static List<PanAccount> Load()
        {
            var result = new List<PanAccount>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var dir in CandidateDirs())
            {
                if (!Directory.Exists(dir)) continue;
                string[] files;
                try { files = Directory.GetFiles(dir, "*.xml", SearchOption.AllDirectories); }
                catch { continue; }
                foreach (var f in files)
                {
                    if (seen.Contains(f)) continue;
                    seen.Add(f);
                    try
                    {
                        var doc = new System.Xml.XmlDocument();
                        doc.Load(f);
                        var root = doc.DocumentElement;
                        if (root == null || root.Name != "AccountProfile") continue;
                        var nick = root.SelectSingleNode("Nick");
                        var ck = root.SelectSingleNode("Cookie");
                        var a = new PanAccount();
                        a.XmlPath = f;
                        a.Nick = nick == null ? Path.GetFileNameWithoutExtension(f) : nick.InnerText.Trim();
                        if (a.Nick.Length == 0) a.Nick = Path.GetFileNameWithoutExtension(f);
                        a.Cookie = ck == null ? "" : ck.InnerText.Trim();
                        a.Pan = f.IndexOf("uc", StringComparison.OrdinalIgnoreCase) >= 0 ? "uc" : "quark";
                        result.Add(a);
                    }
                    catch { }
                }
            }
            return result;
        }

        public static string DecryptCookie(string raw)
        {
            if (string.IsNullOrEmpty(raw)) throw new Exception("账号文件里没有 Cookie");
            if (!raw.StartsWith("enc:v1:", StringComparison.Ordinal)) return raw;
            string keyPath = SecretKeyPath();
            if (keyPath == null) throw new Exception("找不到 GeZi 的 secret.key（必须在本机解密）");
            byte[] blob = Convert.FromBase64String(raw.Substring(7));
            byte[] entropy = File.ReadAllBytes(keyPath);
            byte[] plain = ProtectedData.Unprotect(blob, entropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plain);
        }
    }

    public class QuarkFile
    {
        public string Fid;
        public string Name;
        public long Size;
        public bool IsDir;
        public string Url;
        public override string ToString() { return Name; }
    }

    public class QuarkClient
    {
        public const string ApiUa = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) quark-cloud-drive/2.5.20 Chrome/100.0.4896.160 Safari/537.36";
        const string Base = "https://drive-pc.quark.cn";
        readonly JavaScriptSerializer json = new JavaScriptSerializer();

        public string Cookie;
        public string PwdId;
        public string Passcode;
        public string Stoken;

        public QuarkClient(string cookie) { Cookie = cookie; }

        static QuarkClient()
        {
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
            }
            catch { }
        }

        Dictionary<string, object> Post(string url, string body)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.UserAgent = ApiUa;
            req.Headers.Add("Cookie", Cookie);
            req.Referer = "https://pan.quark.cn/";
            req.ContentType = "application/json;charset=UTF-8";
            req.Accept = "application/json, text/plain, */*";
            req.Timeout = 25000;
            req.ReadWriteTimeout = 25000;
            byte[] data = Encoding.UTF8.GetBytes(body);
            req.ContentLength = data.Length;
            using (var s = req.GetRequestStream()) s.Write(data, 0, data.Length);
            return ReadJson(req);
        }

        Dictionary<string, object> ReadJson(HttpWebRequest req)
        {
            try
            {
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    return json.Deserialize<Dictionary<string, object>>(sr.ReadToEnd());
            }
            catch (WebException we)
            {
                if (we.Response != null)
                {
                    using (var sr = new StreamReader(we.Response.GetResponseStream(), Encoding.UTF8))
                    {
                        string text = sr.ReadToEnd();
                        try { return json.Deserialize<Dictionary<string, object>>(text); }
                        catch { throw new Exception("接口返回异常：" + text); }
                    }
                }
                throw;
            }
        }

        static string S(Dictionary<string, object> d, string k)
        {
            object v;
            if (d != null && d.TryGetValue(k, out v) && v != null) return Convert.ToString(v);
            return null;
        }

        static Dictionary<string, object> D(Dictionary<string, object> d, string k)
        {
            object v;
            if (d != null && d.TryGetValue(k, out v)) return v as Dictionary<string, object>;
            return null;
        }

        public string Nick()
        {
            var req = (HttpWebRequest)WebRequest.Create("https://pan.quark.cn/account/info?fr=pc&platform=pc");
            req.UserAgent = ApiUa;
            req.Headers.Add("Cookie", Cookie);
            req.Timeout = 20000;
            var d = ReadJson(req);
            return S(D(d, "data"), "nickname");
        }

        public string OpenShare(string link, string code)
        {
            var m = System.Text.RegularExpressions.Regex.Match(link, @"pan\.quark\.cn/s/([0-9a-zA-Z]+)");
            if (!m.Success) throw new Exception("链接里没找到 pan.quark.cn/s/xxxx");
            PwdId = m.Groups[1].Value;
            Passcode = code ?? "";
            if (Passcode.Length == 0)
            {
                var mc = System.Text.RegularExpressions.Regex.Match(link, @"提取码[:：\s]*([0-9a-zA-Z]{4})");
                if (mc.Success) Passcode = mc.Groups[1].Value;
            }
            string body = "{\"pwd_id\":\"" + PwdId + "\",\"passcode\":\"" + Passcode + "\"}";
            var d = Post(Base + "/1/clouddrive/share/sharepage/token?pr=ucpro&fr=pc&uc_param_str=", body);
            var data = D(d, "data");
            Stoken = S(data, "stoken");
            if (string.IsNullOrEmpty(Stoken))
            {
                string msg = S(d, "message");
                throw new Exception("打开分享失败：" + (msg ?? "未知错误"));
            }
            string title = S(data, "title");
            return string.IsNullOrEmpty(title) ? PwdId : title;
        }

        static List<object> AsList(object obj)
        {
            var list = obj as List<object>;
            if (list != null) return list;
            var arr = obj as object[];
            if (arr != null) return new List<object>(arr);
            var al = obj as System.Collections.ArrayList;
            if (al != null)
            {
                var r = new List<object>();
                foreach (var o in al) r.Add(o);
                return r;
            }
            return null;
        }

        public List<QuarkFile> List(string pdirFid)
        {
            var body = new Dictionary<string, object>();
            body["pwd_id"] = PwdId;
            body["stoken"] = Stoken;
            body["pdir_fid"] = pdirFid;
            body["passcode"] = Passcode;
            body["force"] = 0;
            body["_page"] = 1;
            body["_size"] = 200;
            body["_fetch_total"] = 1;
            body["_sort"] = "file_type:asc,file_name:asc";
            var d = Post(Base + "/1/clouddrive/share/sharepage/v2/detail?pr=ucpro&fr=pc&uc_param_str=", json.Serialize(body));
            var data = D(d, "data");
            if (data == null) throw new Exception("读取目录失败：" + (S(d, "message") ?? "未知错误"));
            var ti = D(data, "token_info");
            string ns = S(ti, "stoken");
            if (!string.IsNullOrEmpty(ns)) Stoken = ns;

            var list = new List<QuarkFile>();
            var info = D(data, "detail_info");
            object arrObj;
            if (info == null || !info.TryGetValue("list", out arrObj)) return list;
            var arr = AsList(arrObj);
            if (arr == null) return list;
            foreach (var o in arr)
            {
                var dd = o as Dictionary<string, object>;
                if (dd == null) continue;
                var f = new QuarkFile();
                f.Fid = S(dd, "fid");
                f.Name = S(dd, "file_name");
                f.Size = dd.ContainsKey("size") ? Convert.ToInt64(dd["size"]) : 0;
                f.IsDir = dd.ContainsKey("dir") && Convert.ToBoolean(dd["dir"]);
                list.Add(f);
            }
            return list;
        }

        public string DirectUrl(string fid)
        {
            var body = new Dictionary<string, object>();
            body["fids"] = new object[] { fid };
            body["pwd_id"] = PwdId;
            body["stoken"] = Stoken;
            var d = Post(Base + "/1/clouddrive/file/download?pr=ucpro&fr=pc&uc_param_str=", json.Serialize(body));
            var arr = d.ContainsKey("data") ? AsList(d["data"]) : null;
            if (arr == null || arr.Count == 0)
                throw new Exception("获取直链失败：" + (S(d, "message") ?? "未知错误"));
            var one = arr[0] as Dictionary<string, object>;
            string url = S(one, "download_url");
            if (string.IsNullOrEmpty(url)) throw new Exception("获取直链失败：返回为空");
            return url;
        }
    }
}
