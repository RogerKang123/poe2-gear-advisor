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
        public const string Version = "1.0.2";
        public const string AppName = "PoE2 장비 도우미";

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--selftest") return SelfTest(args);
            if (args.Length > 0 && args[0] == "--eval") return EvalCli(args);
            if (args.Length > 1 && args[0] == "--analyze") return AnalyzeCli(args);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(args));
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
