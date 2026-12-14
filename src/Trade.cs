// 공식 거래 사이트 조회. 읽기 전용이고, 사용자가 버튼을 누를 때만 search 1회 + fetch 1회를 보낸다.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace GearAdvisor
{
    class Listing
    {
        public Item It; public string Price = ""; public string Seller = ""; public SlotAdvice Adv;
        public double Amount; public string Currency = "";
    }
    class SearchResult { public string Id = ""; public int Total; public List<string> Ids = new List<string>(); public string Query; }

    class TradeClient
    {
        public string Host = "https://www.pathofexile.com";
        public string League = "";
        static DateTime nextAllowed = DateTime.MinValue;

        [ThreadStatic] public static string LastLimit, LastState;

        // ---- 요청 제한 관리: 내가 보낸 시각을 기억하고, 응답 머리말의 사용량(브라우저 등 같은 IP의 다른 요청 포함)에 맞춘다.
        // 사이트 한도(검색 5회/10초·15회/60초·30회/300초, 불러오기 12회/4초·16회/12초)보다 2회씩 적게 쓴다.
        class Limiter
        {
            public int[] Limit, Period; List<DateTime> times = new List<DateTime>();
            public Limiter(int[] limit, int[] period) { Limit = limit; Period = period; }
            public double Wait()
            {
                lock (times)
                {
                    DateTime now = DateTime.Now; double w = 0; int maxP = 0; foreach (int p in Period) maxP = Math.Max(maxP, p);
                    times.RemoveAll(delegate(DateTime t) { return (now - t).TotalSeconds > maxP + 5; });
                    for (int i = 0; i < Limit.Length; i++)
                    {
                        int allow = Math.Max(1, Limit[i] - 2);
                        List<DateTime> inWin = times.FindAll(delegate(DateTime t) { return (now - t).TotalSeconds < Period[i]; });
                        if (inWin.Count >= allow) { inWin.Sort(); DateTime free = inWin[inWin.Count - allow].AddSeconds(Period[i] + 0.5); w = Math.Max(w, (free - now).TotalSeconds); }
                    }
                    return w;
                }
            }
            public void Mark() { lock (times) times.Add(DateTime.Now); }
            // 응답 머리말: 한도 "5:10:60,15:60:300,..." 와 사용량 "2:10:0,3:60:0,..."
            public void Sync(string limit, string state)
            {
                if (string.IsNullOrEmpty(limit) || string.IsNullOrEmpty(state)) return;
                try
                {
                    string[] ls = limit.Split(','), ss = state.Split(',');
                    lock (times)
                    {
                        DateTime now = DateTime.Now;
                        for (int i = 0; i < ls.Length && i < ss.Length; i++)
                        {
                            string[] a = ls[i].Split(':'), b = ss[i].Split(':'); int per = int.Parse(a[1]), used = int.Parse(b[0]);
                            if (per > 600) continue;        // 6시간 창은 따로 세지 않는다
                            int mine = times.FindAll(delegate(DateTime t) { return (now - t).TotalSeconds < per; }).Count;
                            for (int k = mine; k < used; k++) times.Add(now);   // 다른 곳에서 쓴 만큼 채워 넣는다
                        }
                    }
                }
                catch { }
            }
        }
        static Limiter limSearch = new Limiter(new int[] { 5, 15, 30 }, new int[] { 10, 60, 300 });
        static Limiter limFetch = new Limiter(new int[] { 12, 16 }, new int[] { 4, 12 });
        public static void LimTest() { DateTime t0 = DateTime.Now; for (int i = 0; i < 5; i++) { while (limSearch.Wait() > 0) System.Threading.Thread.Sleep(100); limSearch.Mark(); Console.WriteLine(i + " " + (DateTime.Now - t0).TotalSeconds.ToString("0.0")); } limSearch.Sync("5:10:60,15:60:300,30:300:1800", "2:10:0,14:60:0,14:300:0"); Console.WriteLine("after sync wait " + limSearch.Wait().ToString("0")); }
        public double SearchWait() { return Math.Max(limSearch.Wait(), (nextAllowed - DateTime.Now).TotalSeconds); }
        public double FetchWait() { return Math.Max(limFetch.Wait(), (nextAllowed - DateTime.Now).TotalSeconds); }

        static JavaScriptSerializer Js() { JavaScriptSerializer js = new JavaScriptSerializer(); js.MaxJsonLength = 50000000; return js; }

        public static string Http(string method, string url, string body, string accept)
        {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2
            HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(url);
            rq.Method = method; rq.Timeout = 15000;
            rq.UserAgent = "Poe2GearAdvisor/" + Program.Version + " (personal gear helper; user-initiated searches only)";
            rq.Accept = accept ?? "application/json";
            if (body != null)
            {
                byte[] b = Encoding.UTF8.GetBytes(body);
                rq.ContentType = "application/json"; rq.ContentLength = b.Length;
                using (Stream s = rq.GetRequestStream()) s.Write(b, 0, b.Length);
            }
            using (HttpWebResponse rs = (HttpWebResponse)rq.GetResponse())
            using (StreamReader sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8)) { LastLimit = rs.Headers["X-Rate-Limit-Ip"]; LastState = rs.Headers["X-Rate-Limit-Ip-State"]; return sr.ReadToEnd(); }
        }

        string Api(string method, string path, string body)
        {
            try { return Http(method, Host + path, body, null); }
            catch (WebException ex)
            {
                HttpWebResponse r = ex.Response as HttpWebResponse;
                if (r != null && (int)r.StatusCode == 429)
                {
                    int wait = 60; int.TryParse(r.Headers["Retry-After"], out wait); wait = Math.Max(wait, 10);
                    nextAllowed = DateTime.Now.AddSeconds(wait);
                    throw new Exception("거래 사이트 속도 제한에 걸렸습니다. " + wait + "초 뒤에 다시 조회할 수 있습니다.");
                }
                if (r != null)
                {
                    string t = "";
                    try { using (StreamReader sr = new StreamReader(r.GetResponseStream(), Encoding.UTF8)) t = sr.ReadToEnd(); } catch { }
                    if (t.Contains("too complex")) throw new Exception("검색 조건이 비로그인 한도를 넘었습니다.");
                    if ((int)r.StatusCode == 403) throw new Exception("거래 사이트가 프로그램의 접속을 막았습니다(403). '거래소 검색 열기'로 브라우저에서 보세요.");
                    throw new Exception("거래 사이트 응답 " + (int)r.StatusCode + (t.Length > 0 ? ": " + (t.Length > 160 ? t.Substring(0, 160) : t) : ""));
                }
                throw;
            }
        }

        public int WaitSeconds() { double s = SearchWait(); return s > 0 ? (int)Math.Ceiling(s) : 0; }

        public void EnsureLeague()
        {
            if (League.Length > 0) return;
            Dictionary<string, object> lg = Js().Deserialize<Dictionary<string, object>>(Api("GET", "/api/trade2/data/leagues", null));
            foreach (object o in (ArrayList)lg["result"])
            {
                Dictionary<string, object> d = (Dictionary<string, object>)o;
                if ((string)d["realm"] == "poe2") { League = (string)d["id"]; break; }
            }
            if (League.Length == 0) throw new Exception("리그 목록을 받지 못했습니다.");
        }

        public SearchResult Search(string query)
        {
            EnsureLeague();
            double w = SearchWait();
            if (w > 0) throw new Exception("조회 간격 제한: " + (int)Math.Ceiling(w) + "초 뒤에 다시 조회할 수 있습니다.");
            limSearch.Mark();
            Dictionary<string, object> sr = Js().Deserialize<Dictionary<string, object>>(Api("POST", "/api/trade2/search/poe2/" + Uri.EscapeDataString(League), query));
            limSearch.Sync(LastLimit, LastState);
            SearchResult r = new SearchResult(); r.Query = query;
            r.Id = (string)sr["id"]; r.Total = Convert.ToInt32(sr["total"]);
            foreach (object o in (ArrayList)sr["result"]) r.Ids.Add((string)o);
            return r;
        }

        public List<Listing> Fetch(SearchResult sr, int offset, int count)
        {
            List<Listing> l = new List<Listing>();
            if (offset >= sr.Ids.Count) return l;
            StringBuilder ids = new StringBuilder();
            for (int i = offset; i < Math.Min(sr.Ids.Count, offset + count); i++) { if (ids.Length > 0) ids.Append(','); ids.Append(sr.Ids[i]); }
            double fw = FetchWait(); if (fw > 0) System.Threading.Thread.Sleep((int)Math.Min(15000, fw * 1000 + 50));
            limFetch.Mark();
            Dictionary<string, object> fr = Js().Deserialize<Dictionary<string, object>>(Api("GET", "/api/trade2/fetch/" + ids + "?query=" + Uri.EscapeDataString(sr.Id) + "&realm=poe2", null));
            limFetch.Sync(LastLimit, LastState);
            foreach (object o in (ArrayList)fr["result"])
            {
                Dictionary<string, object> r = o as Dictionary<string, object>; if (r == null) continue;
                Dictionary<string, object> item = r.ContainsKey("item") ? r["item"] as Dictionary<string, object> : null; if (item == null) continue;
                Listing x = new Listing(); x.It = Item.FromTrade(item);
                Dictionary<string, object> listing = r.ContainsKey("listing") ? r["listing"] as Dictionary<string, object> : null;
                if (listing != null)
                {
                    Dictionary<string, object> price = listing.ContainsKey("price") ? listing["price"] as Dictionary<string, object> : null;
                    if (price != null) { x.Amount = Convert.ToDouble(price["amount"]); x.Currency = (string)price["currency"]; }
                    if (price != null) x.Price = Convert.ToDouble(price["amount"]).ToString("0.##", CultureInfo.InvariantCulture) + " " + Cur((string)price["currency"]);
                    Dictionary<string, object> acc = listing.ContainsKey("account") ? listing["account"] as Dictionary<string, object> : null;
                    if (acc != null && acc.ContainsKey("lastCharacterName")) x.Seller = acc["lastCharacterName"] as string ?? "";
                }
                l.Add(x);
            }
            return l;
        }

        static string Cur(string c)
        {
            switch (c)
            {
                case "exalted": return "엑잘티드"; case "divine": return "디바인"; case "chaos": return "카오스"; case "regal": return "리갈";
                case "alch": return "연금술"; case "annul": return "소멸"; case "mirror": return "미러"; case "chance": return "기회";
                case "vaal": return "바알"; case "aug": return "증강"; case "transmute": return "변환";
                default: return c;
            }
        }

        // 브라우저에서 여는 주소. 조회에 성공했으면 그 검색 id 로, 아니면 조건을 주소에 실어 보낸다.
        public string UrlFor(SearchResult sr) { return Host + "/trade2/search/poe2/" + Uri.EscapeDataString(League) + "/" + sr.Id; }
        public string UrlFor(string query, string leagueFallback)
        {
            string lg = League.Length > 0 ? League : leagueFallback;
            return Host + "/trade2/search/poe2/" + Uri.EscapeDataString(lg) + "?q=" + Uri.EscapeDataString(query);
        }
    }
}
