using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace GearAdvisor
{
    static class Program
    {
        public const string Version = "1.3.1";
        public const string AppName = "PoE2 장비 도우미";

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--selftest") return SelfTest(args);
            if (args.Length > 0 && args[0] == "--eval") return EvalCli(args);
            if (args.Length > 1 && args[0] == "--analyze") return AnalyzeCli(args);
            if (args.Length > 1 && args[0] == "--budget") return BudgetCli(args);
            if (args.Length > 0 && args[0] == "--limtest") { TradeClient.LimTest(); return 0; }
            if (args.Length > 2 && args[0] == "--trans") { Db.Load(); Db.Lang = int.Parse(args[1]); foreach (string l in File.ReadAllLines(args[2], Encoding.UTF8)) Console.WriteLine(Db.Show(l) + "   |   " + Db.ShowName(l)); return 0; }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(args));
            return 0;
        }

        // 예산 탐색 점검: --budget <PoB xml> q  → 부위별 검색 조건 출력 / --budget <PoB xml> test <엑잘> → 목표 구성 조각을 가짜 매물로 넣어 배분 확인
        static int BudgetCli(string[] args)
        {
            Db.Load(); Profile prof = Profile.Load(Db.Resource("assassin.json")); Advisor adv = new Advisor(prof);
            Character c = Character.Read(args[1]);
            foreach (KeyValuePair<string, Item> kv in c.Items) { kv.Value.Finish(prof); adv.Gear[kv.Key] = Piece.Of(kv.Value); }
            SurvCtx sc = SurvCtx.From(c, adv.Current(), prof.Tiers[0]);
            Console.WriteLine("pool " + sc.Pool + " resSum " + sc.ResSum + " needRes " + sc.NeedRes + " needLife " + sc.NeedLife);
            if (args.Length > 2 && args[2] == "q")
            {
                foreach (string[] g in Budget.Groups()) { string sum; Console.WriteLine(g[0] + "\t" + Budget.Query(adv, g[0], 10, "exalted", sc, c.Level, out sum)); Console.WriteLine("  " + sum); }
                return 0;
            }
            double ex = args.Length > 3 ? double.Parse(args[3], CultureInfo.InvariantCulture) : 20;
            List<Cand> cands = new List<Cand>(); double[] price = { 2, 8, 30 };
            for (int t = 0; t < prof.Tiers.Count; t++)
                foreach (string[] g in Budget.Groups())
                {
                    Piece pc; if (!prof.Tiers[t].Slots.TryGetValue(g[0], out pc)) continue;
                    Cand k = new Cand(); k.L = new Listing(); k.L.It = new Item(); k.L.It.Name = prof.Tiers[t].Name + " " + g[0]; k.L.Price = price[t] + " ex"; k.P = pc; k.Amount = price[t]; k.Currency = "exalted";
                    k.Cat = Profile.TradeCategory(g[0], prof.WeaponCat); cands.Add(k);
                    if (g.Length > 1) { Cand k2 = new Cand(); k2.L = k.L; k2.P = pc; k2.Amount = price[t]; k2.Currency = "exalted"; k2.Cat = k.Cat; cands.Add(k2); }
                }
            Dictionary<string, double> wallet = new Dictionary<string, double>(); wallet["exalted"] = ex;
            Budget.Score(adv, cands, sc);
            foreach (Cand k in cands) Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0,-22} {1,-8} U {2:0.000} map {3:+0.0;-0.0}% boss {4:+0.0;-0.0}% life {5:+0;-0} res {6:+0;-0} ehp {7:+0.0;-0.0}%", k.L.It.Name, k.BestSlot, k.U, k.Adv.GainMap * 100, k.Adv.GainBoss * 100, k.Adv.DLife, k.Adv.DRes, k.EhpGain * 100));
            foreach (Cand k in cands) k.Currency = "eq";
            wallet.Clear(); wallet["eq"] = ex; Dictionary<string, double> rate = new Dictionary<string, double>(); rate["exalted"] = 1; rate["divine"] = 117; rate["chaos"] = 5.6;
            string rerr; Console.WriteLine("rates fetched: " + Budget.FetchRates("Conquerors of Wraeclast", rate, out rerr) + " " + rerr + " div " + rate["divine"] + " chaos " + rate["chaos"]);
            Console.WriteLine("[all]\n" + Budget.Describe(Budget.Plan(adv, cands, wallet, sc, false, null), ex, rate, sc, cands.Count, false));
            Console.WriteLine("[all thrifty]\n" + Budget.Describe(Budget.Plan(adv, cands, wallet, sc, true, null), ex, rate, sc, cands.Count, false));
            List<Cand> rings = cands.FindAll(delegate(Cand k) { return k.Cat == "accessory.ring"; });
            Console.WriteLine("[ring only]\n" + Budget.Describe(Budget.Plan(adv, rings, wallet, sc, false, "ring1"), ex, rate, sc, rings.Count, true));
            return 0;
        }

        // 파이썬 모델이 만든 검증 벡터와 비교
        static int SelfTest(string[] args)
        {
            JavaScriptSerializer js = new JavaScriptSerializer(); js.MaxJsonLength = 50000000;
            ArrayList tv = js.Deserialize<ArrayList>(File.ReadAllText(args[1]));
            IBuildModel m = Models.Get("assassin"); double worst = 0;
            foreach (object o in tv)
            {
                Dictionary<string, object> t = (Dictionary<string, object>)o;
                S s = S.From((Dictionary<string, object>)t["s"]); ArrayList b = (ArrayList)t["b"];
                Weapon w = new Weapon(); w.PMin = Convert.ToDouble(b[0]); w.PMax = Convert.ToDouble(b[1]); w.Aps = Convert.ToDouble(b[2]); w.Crit = Convert.ToDouble(b[3]); w.Ele = Convert.ToDouble(b[4]);
                double em = Math.Abs(m.Dps(s, w, false) / Convert.ToDouble(t["map"]) - 1), eb = Math.Abs(m.Dps(s, w, true) / Convert.ToDouble(t["boss"]) - 1);
                worst = Math.Max(worst, Math.Max(em, eb));
            }
            Console.WriteLine("vectors " + tv.Count + " worst relative error " + worst.ToString("E3", CultureInfo.InvariantCulture));
            return worst < 1e-9 ? 0 : 1;
        }

        // 명령줄 점검: --eval <형식 clip|pob|pobfile> <파일>...
        static int EvalCli(string[] args)
        {
            Db.Load();
            Profile p = Profile.Load(Db.Resource("assassin.json"));
            Advisor ad = new Advisor(p);
            Tier hi = p.Tiers[p.Tiers.Count - 1];
            Result top = ad.TierResult(hi);
            foreach (Tier t in p.Tiers) { Result r = ad.TierResult(t); Console.WriteLine("tier " + t.Name + " map " + r.Map.ToString("0") + " boss " + r.Boss.ToString("0") + " life " + r.Life + " res " + r.Res); }
            for (int i = 1; i + 1 < args.Length; i += 2)
            {
                if (args[i] == "pobfile")
                {
                    string info; Dictionary<string, Item> g = PobFile.Read(args[i + 1], out info);
                    Console.WriteLine("pob: " + info);
                    foreach (KeyValuePair<string, Item> kv in g) { kv.Value.Finish(p); ad.Gear[kv.Key] = Piece.Of(kv.Value); Dump(kv.Key, kv.Value); }
                    continue;
                }
                if (args[i] == "trade")
                {
                    JavaScriptSerializer js = new JavaScriptSerializer(); js.MaxJsonLength = 50000000;
                    Item ti = Item.FromTrade(js.Deserialize<Dictionary<string, object>>(File.ReadAllText(args[i + 1], Encoding.UTF8)));
                    ti.Finish(p); Dump("trade", ti); continue;
                }
                Item it = args[i] == "pob" ? Item.FromPob(File.ReadAllText(args[i + 1], Encoding.UTF8)) : Item.FromClipboard(File.ReadAllText(args[i + 1], Encoding.UTF8));
                it.Finish(p);
                string[] slots = p.SlotsFor(it.Cat); string slot = slots.Length == 0 ? "?" : slots[0];
                foreach (string s in slots) if (!ad.Gear.ContainsKey(s)) { slot = s; break; }
                Dump(slot, it);
                if (slots.Length > 0) ad.Gear[slot] = Piece.Of(it);
            }
            Result c = ad.Current();
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "current map {0:0.0}% boss {1:0.0}% life {2} res {3}", c.Map / top.Map * 100, c.Boss / top.Boss * 100, c.Life, c.Res));
            foreach (SlotAdvice a in ad.Priorities(hi))
                Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0,-8} gain {1:+0.0;-0.0}% (map {2:+0.0;-0.0}% boss {3:+0.0;-0.0}%) life {4:+0;-0} res {5:+0;-0} {6}", a.Slot, a.Gain * 100, a.GainMap * 100, a.GainBoss * 100, a.DLife, a.DRes, a.Empty ? "(empty)" : ""));
            foreach (string slot in new string[] { "gloves", "weapon1" })
            {
                Console.WriteLine("weights " + slot);
                foreach (WeightRow w in ad.Weights(slot)) Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "   {0} x{1} = {2:+0.00}%", w.E.Ko, w.Unit, (Math.Exp(w.PerUnit * w.Unit) - 1) * 100));
                string sum; Console.WriteLine(ad.TradeQuery(slot, null, hi, 0.05, false, out sum)); Console.WriteLine(ad.TradeQuery(slot, null, hi, 0.05, true, out sum));
            }
            return 0;
        }
        // 명령줄 분석: --analyze <PoB xml> [출력 파일]
        static int AnalyzeCli(string[] args)
        {
            Db.Load();
            Profile p = Profile.Load(Db.Resource("assassin.json"));
            Advisor ad = new Advisor(p);
            Character c = Character.Read(args[1]);
            foreach (KeyValuePair<string, Item> kv in c.Items) { kv.Value.Finish(p); ad.Gear[kv.Key] = Piece.Of(kv.Value); }
            string rep = Analyzer.Report(p, ad, c.Items, c, Analyzer.Run(p, ad, c.Items, c));
            if (args.Length > 2) File.WriteAllText(args[2], rep, new UTF8Encoding(false)); else Console.WriteLine(rep);
            return 0;
        }
        static void Dump(string slot, Item it)
        {
            Console.WriteLine("[" + slot + "] " + it.Title + " | " + it.Rarity + " | " + it.Cat + (it.W != null ? string.Format(CultureInfo.InvariantCulture, " | phys {0:0.#}-{1:0.#} ele {2:0.#} aps {3:0.##} crit {4:0.##}", it.W.PMin, it.W.PMax, it.W.Ele, it.W.Aps, it.W.Crit) : ""));
            foreach (ModLine m in it.Lines) Console.WriteLine("    " + (m.E == null ? "??" : m.E.Key + "=" + m.Value.ToString(CultureInfo.InvariantCulture)) + (m.Counted ? " *" : "") + "  " + m.Text);
        }
    }
}
