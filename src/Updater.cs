// 자동 업데이트: GitHub 공개 저장소의 최신 릴리스를 확인해 exe 를 내려받아 교체한다.
// 접속하는 곳은 api.github.com 과 릴리스 자산 주소뿐이고, 보내는 정보는 없다.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Web.Script.Serialization;

namespace GearAdvisor
{
    static class Updater
    {
        public const string DefaultRepo = "RogerKang123/poe2-gear-advisor";            // "소유자/저장소". 비어 있으면 설정의 값을 쓴다.
        public static string ExePath { get { return Assembly.GetExecutingAssembly().Location; } }

        public static void CleanOld()
        {
            try { string old = ExePath + ".old"; if (File.Exists(old)) File.Delete(old); } catch { }
        }

        static Version Ver(string s)
        {
            s = (s ?? "").Trim().TrimStart('v', 'V');
            Version v; return Version.TryParse(s, out v) ? v : new Version(0, 0);
        }

        // report(상태 글, 재시작하면 새 버전이 되는지)
        public static void CheckAsync(string repo, Action<string, bool> report)
        {
            if (string.IsNullOrEmpty(repo)) { report("자동 업데이트: 저장소가 아직 설정되지 않았습니다.", false); return; }
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    JavaScriptSerializer js = new JavaScriptSerializer(); js.MaxJsonLength = 20000000;
                    Dictionary<string, object> rel = js.Deserialize<Dictionary<string, object>>(TradeClient.Http("GET", "https://api.github.com/repos/" + repo + "/releases/latest", null, "application/vnd.github+json"));
                    string tag = rel["tag_name"] as string;
                    if (Ver(tag) <= Ver(Program.Version)) { report("최신 버전입니다 (v" + Program.Version + ").", false); return; }
                    string url = null;
                    foreach (object o in (ArrayList)rel["assets"])
                    {
                        Dictionary<string, object> a = (Dictionary<string, object>)o;
                        string n = a["name"] as string ?? "";
                        if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) { url = a["browser_download_url"] as string; break; }
                    }
                    if (url == null) { report("새 버전 " + tag + " 이 있지만 내려받을 파일이 없습니다.", false); return; }
                    if (!url.StartsWith("https://github.com/" + repo + "/", StringComparison.OrdinalIgnoreCase)) { report("새 버전 주소가 저장소와 달라 받지 않았습니다.", false); return; }
                    report("새 버전 " + tag + " 내려받는 중...", false);
                    string exe = ExePath, tmp = exe + ".new";
                    ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
                    using (WebClient wc = new WebClient())
                    {
                        wc.Headers[HttpRequestHeader.UserAgent] = "Poe2GearAdvisor/" + Program.Version;
                        wc.DownloadFile(url, tmp);
                    }
                    byte[] head = new byte[2];
                    using (FileStream fs = File.OpenRead(tmp)) { if (fs.Length < 50000 || fs.Read(head, 0, 2) != 2 || head[0] != 'M' || head[1] != 'Z') throw new Exception("받은 파일이 실행 파일이 아닙니다."); }
                    string old = exe + ".old";
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(exe, old);            // 실행 중인 exe 도 이름은 바꿀 수 있다
                    try { File.Move(tmp, exe); } catch { File.Move(old, exe); throw; }
                    report("새 버전 " + tag + " 을 받았습니다. 다시 시작하면 적용됩니다.", true);
                }
                catch (WebException ex)
                {
                    HttpWebResponse r = ex.Response as HttpWebResponse;
                    if (r != null && (int)r.StatusCode == 404) report("자동 업데이트: 저장소에 공개된 릴리스가 없습니다 (" + repo + ").", false);
                    else report("업데이트 확인 실패: " + ex.Message, false);
                }
                catch (Exception ex) { report("업데이트 실패: " + ex.Message, false); }
            });
        }

        public static void Restart()
        {
            try { Process.Start(ExePath); } catch { }
            System.Windows.Forms.Application.Exit();
        }
    }
}
