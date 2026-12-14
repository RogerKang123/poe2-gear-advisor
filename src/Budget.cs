// 예산 탐색: 가진 화폐 안에서 살 수 있는 매물을 부위별로 조회해 모델로 다시 계산하고, 전체 향상이 가장 큰 조합을 고른다.
// 사용자가 시작 버튼을 누를 때만 돌고, 거래 사이트 요청 간격(검색 12초, 불러오기 2초)을 지킨다.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;

namespace GearAdvisor
{
    // 생존 판정에 쓰는 캐릭터 상태. PoB 파일이 있으면 실제 값, 없으면 장비 합계 기준 추정.
    class SurvCtx
    {
        public bool Known; public int Level;
        public double Pool;          // 생명력 + 에너지 보호막
        public double ResSum;        // 원소 저항 3종 합(각 75 상한 적용 전 실제 값의 합)
        public double PoolGoal;      // 무난한 선(레벨×30)
        public bool NeedRes { get { return ResSum < 224.5; } }
        public bool NeedLife { get { return Pool < PoolGoal; } }

        public static SurvCtx From(Character c, Result cur, Tier t)
        {
            SurvCtx s = new SurvCtx();
            if (c != null && c.Has("Life") && c.Level > 0)
            {
                s.Known = true; s.Level = c.Level; s.Pool = c.St("Life") + c.St("EnergyShield");
                s.ResSum = Math.Min(75, c.St("FireResist")) + Math.Min(75, c.St("ColdResist")) + Math.Min(75, c.St("LightningResist"));
                s.PoolGoal = c.Level * 30;
            }
            else
            {
                // PoB 없이: 목표 구성의 장비 합계를 75%·무난한 생명력으로 보고 부족분만큼 뺀다
                s.ResSum = Math.Min(225, 225 - (t.Res - cur.Res));
                s.PoolGoal = 1800; s.Pool = Math.Max(300, s.PoolGoal - (t.Life - cur.Life));
            }
            return s;
        }

        // 종합 점수(로그): 화력 + 생명력 총량 + 원소 피해 감소. 저항은 세 속성에 고르게 들어간다고 본다(합계 근사).
        public double Utility(Result r, Result cur)
        {
            double pool = Math.Max(100, Pool + (r.Life - cur.Life));
            double res = Math.Max(-60, Math.Min(225, ResSum + (r.Res - cur.Res))) / 3;        // 평균 저항, 75 상한
            double wl = pool < PoolGoal ? 1.0 : 0.3;                                          // 무난한 선을 넘으면 생명력 가치를 낮춘다
            double lp = pool < PoolGoal ? Math.Log(pool / PoolGoal) : 0.3 * Math.Log(pool / PoolGoal);
            return Math.Log(Math.Sqrt(r.Map * r.Boss)) + lp + Math.Log(1.0 / (1 - res / 100));
        }
        public double Ehp(Result r, Result cur)
        {
            double pool = Math.Max(100, Pool + (r.Life - cur.Life));
            double res = Math.Max(-60, Math.Min(225, ResSum + (r.Res - cur.Res))) / 3;
            return pool / (1 - res / 100);
        }
    }

    class Cand
    {
        public Listing L; public string Cat; public string Url = "";
        public Piece P; public double Amount; public string Currency = "";
        public string BestSlot = ""; public double U; public SlotAdvice Adv; public double EhpGain;
    }

    class Pick { public string Slot; public Cand C; public SlotAdvice Adv; }

    class BudgetPlan
    {
        public List<Pick> Picks = new List<Pick>();
        public Dictionary<string, double> Spent = new Dictionary<string, double>();
        public Result Before, After; public double EhpBefore, EhpAfter; public double ResBefore, ResAfter, PoolBefore, PoolAfter;
    }

    static class Budget
    {
        public static readonly string[] Currencies = { "exalted", "chaos", "divine" };
        public static string CurKo(string c) { return c == "exalted" ? "엑잘티드" : c == "chaos" ? "카오스" : c == "divine" ? "디바인" : c; }
        static string N(double v, string f = "0.###") { return v.ToString(f, CultureInfo.InvariantCulture); }

        // 부위 묶음(같은 검색을 쓰는 부위)
        public static List<string[]> Groups()
        {
            List<string[]> g = new List<string[]>();
            g.Add(new string[] { "weapon1", "weapon2" }); g.Add(new string[] { "ring1", "ring2" });
            foreach (string s in new string[] { "helmet", "body", "gloves", "boots", "belt", "amulet" }) g.Add(new string[] { s });
            return g;
        }

        // 예산 검색 조건: 가격 상한 + (무기) DPS 순, (그 외) 생명력·저항·값어치 큰 옵션 중 2개 이상, 비싼 순
        public static string Query(Advisor adv, string slot, double maxPrice, string currency, SurvCtx sc, int levelCap, out string summary)
        {
            bool weapon = slot.StartsWith("weapon");
            string cat = Profile.TradeCategory(slot, adv.P.WeaponCat);
            StringBuilder sb = new StringBuilder(), sum = new StringBuilder();
            sb.Append("{\"query\":{\"status\":{\"option\":\"online\"},\"stats\":[");
            string equip = "";
            if (weapon)
            {
                double dps = 0;
                foreach (string s in new string[] { "weapon1", "weapon2" }) { Piece p; if (adv.Gear.TryGetValue(s, out p) && p.W != null) dps = dps == 0 ? p.W.PDps + p.W.EDps : Math.Min(dps, p.W.PDps + p.W.EDps); }
                sb.Append("{\"type\":\"and\",\"filters\":[]}");
                if (dps > 0) { equip = "\"dps\":{\"min\":" + N(Math.Floor(dps * 1.05), "0") + "}"; sum.Append("DPS " + N(Math.Floor(dps * 1.05), "0") + " 이상, DPS 높은 순"); }
                else sum.Append("DPS 높은 순");
            }
            else
            {
                List<WeightRow> ws = adv.Weights(slot);
                double step = Math.Log(1.04);
                sb.Append("{\"type\":\"count\",\"value\":{\"min\":2},\"filters\":[");
                sb.Append("{\"id\":\"pseudo.pseudo_total_life\",\"value\":{\"min\":" + (sc.NeedLife ? 70 : 50) + "}}");
                sb.Append(",{\"id\":\"pseudo.pseudo_total_elemental_resistance\",\"value\":{\"min\":" + (sc.NeedRes ? 40 : 25) + "}}");
                int n = 0;
                foreach (WeightRow w in ws)
                {
                    if (n >= 5) break;
                    double min = Math.Ceiling(step / w.PerUnit - 1e-9);
                    if (min > 400) continue;
                    n++; sb.Append(",{\"id\":\"" + w.E.TradeId + "\",\"value\":{\"min\":" + N(min, "0") + "}}");
                }
                sb.Append("]}");
                // 저항이 모자라면 저항 붙은 매물만 본다(장신구·방어구 공통)
                if (sc.NeedRes) sb.Append(",{\"type\":\"and\",\"filters\":[{\"id\":\"pseudo.pseudo_total_elemental_resistance\",\"value\":{\"min\":20}}]}");
                sum.Append("생명력·저항·화력 옵션 중 2개 이상" + (sc.NeedRes ? ", 원소 저항 합 20% 이상" : "") + ", 비싼 순");
            }
            sb.Append("],\"filters\":{\"type_filters\":{\"filters\":{\"category\":{\"option\":\"" + cat + "\"}}}");
            sb.Append(",\"trade_filters\":{\"filters\":{\"price\":{\"max\":" + N(maxPrice, "0.##") + ",\"option\":\"" + currency + "\"}}}");
            if (levelCap > 0) sb.Append(",\"req_filters\":{\"filters\":{\"lvl\":{\"max\":" + levelCap + "}}}");
            if (equip.Length > 0) sb.Append(",\"equipment_filters\":{\"filters\":{" + equip + "}}");
            sb.Append("}},\"sort\":{" + (weapon ? "\"dps\":\"desc\"" : "\"price\":\"desc\"") + "}}");
            summary = sum.ToString();
            return sb.ToString();
        }

        // 환율(1개 = 엑잘티드 몇 개). poe.ninja 의 거래소 시세에서 읽는다. 실패하면 화면에 적힌 값을 그대로 쓴다.
        public static bool FetchRates(string league, Dictionary<string, double> rate, out string err)
        {
            err = null;
            try
            {
                string t = TradeClient.Http("GET", "https://poe.ninja/poe2/api/economy/exchange/current/overview?league=" + Uri.EscapeDataString(league).Replace("%20", "+") + "&type=Currency", null, null);
                System.Web.Script.Serialization.JavaScriptSerializer js = new System.Web.Script.Serialization.JavaScriptSerializer(); js.MaxJsonLength = 50000000;
                Dictionary<string, object> d = js.Deserialize<Dictionary<string, object>>(t);
                Dictionary<string, double> v = new Dictionary<string, double>();
                foreach (object o in (System.Collections.ArrayList)d["lines"])
                {
                    Dictionary<string, object> l = o as Dictionary<string, object>; if (l == null || !l.ContainsKey("id") || !l.ContainsKey("primaryValue")) continue;
                    v[(string)l["id"]] = Convert.ToDouble(l["primaryValue"], CultureInfo.InvariantCulture);
                }
                if (!v.ContainsKey("exalted") || !v.ContainsKey("divine") || !v.ContainsKey("chaos") || v["exalted"] <= 0) { err = "시세 표에 화폐가 없습니다"; return false; }
                rate["exalted"] = 1; rate["divine"] = v["divine"] / v["exalted"]; rate["chaos"] = v["chaos"] / v["exalted"];
                return true;
            }
            catch (Exception ex) { err = ex.Message; return false; }
        }

        class CacheEntry { public DateTime At; public string Url = ""; public List<Listing> Items = new List<Listing>(); }
        static Dictionary<string, CacheEntry> cache = new Dictionary<string, CacheEntry>();

        // 조회 실행(백그라운드 스레드에서 호출). 총예산(엑잘티드 환산)을 화폐별 상한으로 바꿔 화폐마다 검색한다.
        public static List<Cand> Run(Advisor adv, Profile prof, TradeClient trade, double totalEx, Dictionary<string, double> rate, List<string[]> groups, SurvCtx sc, int levelCap, int pages, Action<string> progress, bool[] cancel, List<string> errors)
        {
            List<Cand> all = new List<Cand>();
            try { trade.EnsureLeague(); } catch (Exception ex) { errors.Add(ex.Message); return all; }
            List<string> curs = new List<string>();
            foreach (string c in Currencies) if (rate.ContainsKey(c) && rate[c] > 0 && Math.Floor(totalEx / rate[c] + 1e-9) >= 1) curs.Add(c);
            int total = curs.Count * groups.Count, done = 0; DateTime lastSearch = DateTime.MinValue;
            foreach (string cur in curs)
            {
                foreach (string[] g in groups)
                {
                    if (cancel[0]) return all;
                    done++;
                    double have = Math.Floor(totalEx / rate[cur] + 1e-9);
                    string sum; string q = Query(adv, g[0], have, cur, sc, levelCap, out sum);
                    string cat = Profile.TradeCategory(g[0], prof.WeaponCat);
                    try
                    {
                        string ck = trade.League + "|" + q; CacheEntry ce;
                        lock (cache) { if (cache.TryGetValue(ck, out ce) && (DateTime.Now - ce.At).TotalMinutes > 10) { cache.Remove(ck); ce = null; } }
                        if (ce == null)
                        {
                            while (trade.SearchWait() > 0)
                            {
                                if (cancel[0]) return all;
                                int ws = (int)Math.Ceiling(trade.SearchWait());
                                if (ws > 90) { errors.Add("거래 사이트 요청 한도가 찼습니다. " + ws + "초 뒤에 다시 실행하세요 (그동안 거래 사이트 검색을 브라우저에서 많이 했어도 같이 셉니다)."); return all; }
                                progress("(" + done + "/" + total + ") " + Profile.SlotName(g[0]) + " · " + CurKo(cur) + " 조회 대기 " + ws + "초 (거래 사이트 요청 제한 준수)");
                                Thread.Sleep(500);
                            }
                            progress("(" + done + "/" + total + ") " + Profile.SlotName(g[0]) + " · " + CurKo(cur) + " " + N(have, "0") + " 이하 조회 중");
                            SearchResult sr = trade.Search(q);
                            ce = new CacheEntry(); ce.At = DateTime.Now; ce.Url = trade.UrlFor(sr);
                            // 무기는 DPS 높은 순 앞쪽부터, 그 외는 비싼 쪽·중간·싼 쪽에서 10개씩 뽑아 가격대를 고르게 본다
                            List<int> offs = new List<int>(); int cnt = sr.Ids.Count;
                            if (g[0].StartsWith("weapon") || cnt <= pages * 10) { for (int p = 0; p < pages && p * 10 < cnt; p++) offs.Add(p * 10); }
                            else { for (int p = 0; p < pages; p++) offs.Add((int)Math.Round((cnt - 10) * (double)p / (pages - 1))); }
                            foreach (int off in offs)
                            {
                                if (cancel[0]) return all;
                                ce.Items.AddRange(trade.Fetch(sr, off, 10));
                            }
                            lock (cache) cache[ck] = ce;
                        }
                        else progress("(" + done + "/" + total + ") " + Profile.SlotName(g[0]) + " · " + CurKo(cur) + " 방금 받은 결과 사용");
                        foreach (Listing x in ce.Items)
                        {
                            if (x.Amount <= 0 || !rate.ContainsKey(x.Currency)) continue;
                            double cost = x.Amount * rate[x.Currency];
                            if (cost > totalEx * 1.0001) continue;
                            x.It.Finish(prof);
                            Cand c = new Cand(); c.L = x; c.Cat = cat; c.Url = ce.Url; c.P = Piece.Of(x.It); c.Amount = cost; c.Currency = "eq";
                            all.Add(c);
                        }
                    }
                    catch (Exception ex)
                    {
                        errors.Add(Profile.SlotName(g[0]) + " · " + CurKo(cur) + ": " + ex.Message);
                        if (ex.Message.Contains("403") || ex.Message.Contains("속도 제한")) return all;      // 막혔으면 더 보내지 않는다
                    }
                }
            }
            return all;
        }

        // 후보마다 가장 좋은 부위와 단독 향상을 계산
        public static void Score(Advisor adv, List<Cand> cands, SurvCtx sc)
        {
            Result cur = adv.Current(); double u0 = sc.Utility(cur, cur), e0 = sc.Ehp(cur, cur);
            foreach (Cand c in cands)
            {
                c.U = double.NegativeInfinity;
                foreach (string[] g in Groups())
                {
                    if (Profile.TradeCategory(g[0], adv.P.WeaponCat) != c.Cat) continue;
                    foreach (string slot in g)
                    {
                        Result r = adv.Eval(Advisor.With(adv.Gear, slot, c.P));
                        double u = sc.Utility(r, cur) - u0;
                        if (u > c.U) { c.U = u; c.BestSlot = slot; c.Adv = adv.Compare(slot, c.P); c.EhpGain = sc.Ehp(r, cur) / e0 - 1; }
                    }
                }
            }
            cands.Sort(delegate(Cand a, Cand b) { return b.U.CompareTo(a.U); });
        }

        // 예산 배분: 향상/비용 비율이 큰 것부터 담고, 남은 돈으로 더 좋은 매물로 바꿔 본다
        public static BudgetPlan Plan(Advisor adv, List<Cand> cands, Dictionary<string, double> wallet, SurvCtx sc, bool thrifty, string onlySlotGroup)
        {
            BudgetPlan plan = new BudgetPlan();
            Dictionary<string, double> left = new Dictionary<string, double>(wallet);
            Dictionary<string, Piece> gear = new Dictionary<string, Piece>(adv.Gear);
            Dictionary<string, Cand> chosen = new Dictionary<string, Cand>();
            Result cur = adv.Current();
            Func<Dictionary<string, Piece>, double> U = delegate(Dictionary<string, Piece> g) { return sc.Utility(adv.Eval(g), cur); };
            List<string> slotsOf = new List<string>();
            Func<Cand, string[]> slots = delegate(Cand c) { foreach (string[] g in Groups()) if (Profile.TradeCategory(g[0], adv.P.WeaponCat) == c.Cat) return g; return new string[0]; };
            if (onlySlotGroup != null)
            {
                double u0s = U(gear), bu = 0.005; Cand bcs = null; string bss = null;
                foreach (Cand c in cands)
                {
                    if (c.Amount > wallet[c.Currency] + 1e-9) continue;
                    foreach (string slot in slots(c))
                    {
                        double du = U(Advisor.With(gear, slot, c.P)) - u0s;
                        if (thrifty) du -= 0.25 * c.Amount / wallet[c.Currency];
                        if (du > bu) { bu = du; bcs = c; bss = slot; }
                    }
                }
                if (bcs != null) { chosen[bss] = bcs; gear[bss] = bcs.P; left[bcs.Currency] -= bcs.Amount; }
            }
            else while (true)
            {
                double u0 = U(gear), best = 0; Cand bc = null; string bs = null;
                foreach (Cand c in cands)
                {
                    if (chosen.ContainsValue(c)) continue;
                    double have; if (!left.TryGetValue(c.Currency, out have) || c.Amount > have + 1e-9) continue;
                    foreach (string slot in slots(c))
                    {
                        if (chosen.ContainsKey(slot)) continue;
                        double du = U(Advisor.With(gear, slot, c.P)) - u0;
                        if (du < 0.01) continue;
                        if (thrifty && du / (c.Amount / wallet[c.Currency]) < 0.25) continue;      // 가성비 우선: 예산 10%당 종합 향상 2.5% 미만이면 사지 않는다
                        double ratio = du / Math.Max(0.02, c.Amount / wallet[c.Currency]);
                        if (ratio > best) { best = ratio; bc = c; bs = slot; }
                    }
                }
                if (bc == null) break;
                chosen[bs] = bc; gear[bs] = bc.P; left[bc.Currency] -= bc.Amount;
            }
            // 바꿔 보기: 고른 부위마다, 환불한 돈으로 살 수 있는 다른 매물이 전체 점수를 올리면 교체
            for (int pass = 0; pass < (thrifty || onlySlotGroup != null ? 0 : 4); pass++)
            {
                bool changed = false;
                foreach (string slot in new List<string>(chosen.Keys))
                {
                    Cand old = chosen[slot]; double uOld = U(gear);
                    Cand bc = null; double bu = uOld + 1e-4;
                    foreach (Cand c in cands)
                    {
                        if (c == old || chosen.ContainsValue(c) || Array.IndexOf(slots(c), slot) < 0) continue;
                        double have = left[c.Currency] + (c.Currency == old.Currency ? old.Amount : 0);
                        if (c.Amount > have + 1e-9) continue;
                        double u = U(Advisor.With(gear, slot, c.P));
                        if (u > bu) { bu = u; bc = c; }
                    }
                    if (bc != null) { left[old.Currency] += old.Amount; left[bc.Currency] -= bc.Amount; chosen[slot] = bc; gear[slot] = bc.P; changed = true; }
                }
                if (!changed) break;
            }
            // 결과 정리: 하나씩 적용한 순서대로 단계별 향상
            Dictionary<string, Piece> g2 = new Dictionary<string, Piece>(adv.Gear);
            foreach (string slot in Profile.SlotOrder)
            {
                Cand c; if (!chosen.TryGetValue(slot, out c)) continue;
                Result a = adv.Eval(g2); g2[slot] = c.P; Result b = adv.Eval(g2);
                Pick p = new Pick(); p.Slot = slot; p.C = c; p.Adv = new SlotAdvice();
                p.Adv.Slot = slot; p.Adv.GainMap = b.Map / a.Map - 1; p.Adv.GainBoss = b.Boss / a.Boss - 1; p.Adv.Gain = b.Score / a.Score - 1; p.Adv.DLife = b.Life - a.Life; p.Adv.DRes = b.Res - a.Res;
                plan.Picks.Add(p);
                double sp; plan.Spent.TryGetValue(c.Currency, out sp); plan.Spent[c.Currency] = sp + c.Amount;
            }
            plan.Before = cur; plan.After = adv.Eval(g2);
            plan.EhpBefore = sc.Ehp(cur, cur); plan.EhpAfter = sc.Ehp(plan.After, cur);
            plan.PoolBefore = sc.Pool; plan.PoolAfter = sc.Pool + plan.After.Life - cur.Life;
            plan.ResBefore = sc.ResSum / 3; plan.ResAfter = Math.Min(225, sc.ResSum + plan.After.Res - cur.Res) / 3;
            return plan;
        }

        public static string Describe(BudgetPlan p, double totalEx, Dictionary<string, double> rate, SurvCtx sc, int nCands, bool single)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(string.Format(CultureInfo.InvariantCulture, "총예산 엑잘티드 환산 {0:0.#} (1 디바인 = {1:0.#} 엑잘티드, 1 카오스 = {2:0.##} 엑잘티드)\r\n", totalEx, rate["divine"], rate["chaos"]));
            if (p.Picks.Count == 0) { sb.Append("이 예산으로 지금 장비보다 나은 매물을 찾지 못했습니다 (평가한 매물 " + nCands + "개).\r\n"); return sb.ToString(); }
            sb.Append((single ? "이 부위에서 가장 좋은 매물" : "추천 조합") + " (평가한 매물 " + nCands + "개 중 " + p.Picks.Count + "개)\r\n");
            double spent = 0;
            foreach (Pick k in p.Picks)
            {
                spent += k.C.Amount;
                sb.Append(string.Format(CultureInfo.InvariantCulture, "  {0}: {1}  {2}{3}  → 맵 {4:+0.#;-0.#}% 보스 {5:+0.#;-0.#}% 생명력 {6:+0;-0} 저항 {7:+0;-0}%\r\n",
                    Profile.SlotName(k.Slot), k.C.L.It.Title, k.C.L.Price, k.C.L.Currency == "exalted" ? "" : " (약 " + N(k.C.Amount, "0.#") + " 엑잘티드)", k.Adv.GainMap * 100, k.Adv.GainBoss * 100, k.Adv.DLife, k.Adv.DRes));
            }
            sb.Append("쓰는 금액: 엑잘티드 환산 " + N(spent, "0.#") + " / " + N(totalEx, "0.#") + "\r\n");
            sb.Append(string.Format(CultureInfo.InvariantCulture, "{0}: 맵 화력 {1:+0;-0}%, 보스 화력 {2:+0;-0}%, 생명력 총량 {3:0} → {4:0}, 평균 원소 저항 {5:0}% → {6:0}%, 원소 피해 기준 버티는 양 {7:+0;-0}%\r\n",
                single ? "바꾸면" : "전부 사면", (p.After.Map / p.Before.Map - 1) * 100, (p.After.Boss / p.Before.Boss - 1) * 100, p.PoolBefore, p.PoolAfter, p.ResBefore, p.ResAfter, (p.EhpAfter / p.EhpBefore - 1) * 100));
            if (!sc.Known) sb.Append("PoB 파일이 없어 생명력·저항은 장비 합계로 추정했습니다.\r\n");
            sb.Append("판매자가 매긴 화폐로 내야 하므로, 다른 화폐 매물은 게임 안 화폐 거래소에서 바꿔서 사세요. 저항은 합계로 계산했으니 속성별 75%는 구매 전에 확인하세요.\r\n");
            return sb.ToString();
        }
    }
}
