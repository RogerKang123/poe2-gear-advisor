// 프로필(빌드 기준)과 장비 평가: 부위별 업그레이드 우선순위, 옵션 가치, 거래소 검색 조건.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Web.Script.Serialization;

namespace GearAdvisor
{
    class UniqueDef { public string En, Ko, Note; public S Map, Boss; }
    class GemName { public string En, Ko; }
    class GemDef { public string En, Ko, Role; public int Need; public List<GemName> Supports = new List<GemName>(); }

    // 장비 한 부위가 모델에 주는 것
    class Piece
    {
        public S Map = new S(), Boss = new S();
        public Weapon W;
        public string Desc = "";
        public static Piece Of(Item it) { Piece p = new Piece(); p.Map = it.Map; p.Boss = it.Boss; p.W = it.W; p.Desc = it.Title; return p; }
    }

    class Tier
    {
        public string Name; public double Life, Res;
        public Dictionary<string, Piece> Slots = new Dictionary<string, Piece>();
    }

    class Profile
    {
        public string Id, Name, Version, WeaponCat;
        public IBuildModel Model;
        public S Base;
        public Weapon RefWeapon;
        public List<Tier> Tiers = new List<Tier>();
        public List<UniqueDef> Uniques = new List<UniqueDef>();
        public List<string> Notes = new List<string>();
        public List<int> TreeNodes = new List<int>();
        public List<GemDef> Gems = new List<GemDef>();
        public List<string> Ascends = new List<string>();

        public static readonly string[] SlotOrder = { "weapon1", "weapon2", "helmet", "body", "gloves", "boots", "belt", "amulet", "ring1", "ring2" };
        public static string SlotName(string s)
        {
            switch (s)
            {
                case "weapon1": return "무기 1"; case "weapon2": return "무기 2"; case "helmet": return "투구"; case "body": return "갑옷"; case "gloves": return "장갑";
                case "boots": return "장화"; case "belt": return "허리띠"; case "amulet": return "목걸이"; case "ring1": return "반지 1"; case "ring2": return "반지 2";
            }
            return s;
        }
        // 아이템 분류 → 들어갈 수 있는 부위
        public string[] SlotsFor(string cat)
        {
            if (cat == WeaponCat) return new string[] { "weapon1", "weapon2" };
            if (cat == "ring") return new string[] { "ring1", "ring2" };
            if (cat == "helmet" || cat == "body" || cat == "gloves" || cat == "boots" || cat == "belt" || cat == "amulet") return new string[] { cat };
            return new string[0];
        }
        public static string TradeCategory(string slot, string weaponCat)
        {
            switch (slot)
            {
                case "weapon1": case "weapon2": return weaponCat;
                case "helmet": return "armour.helmet"; case "body": return "armour.chest"; case "gloves": return "armour.gloves"; case "boots": return "armour.boots";
                case "belt": return "accessory.belt"; case "amulet": return "accessory.amulet"; default: return "accessory.ring";
            }
        }
        public UniqueDef FindUnique(string name)
        {
            foreach (UniqueDef u in Uniques) if (u.En == name || u.Ko == name) return u;
            return null;
        }

        static Weapon Wp(Dictionary<string, object> d)
        {
            Weapon w = new Weapon();
            w.PMin = Convert.ToDouble(d["pmin"]); w.PMax = Convert.ToDouble(d["pmax"]); w.Aps = Convert.ToDouble(d["aps"]); w.Crit = Convert.ToDouble(d["crit"]); w.Ele = Convert.ToDouble(d["ele"]);
            return w;
        }
        public static Profile Load(string json)
        {
            JavaScriptSerializer js = new JavaScriptSerializer(); js.MaxJsonLength = 50000000;
            Dictionary<string, object> d = js.Deserialize<Dictionary<string, object>>(json);
            Profile p = new Profile();
            p.Id = (string)d["id"]; p.Name = (string)d["name"]; p.Version = (string)d["version"]; p.WeaponCat = (string)d["weaponCat"];
            p.Model = Models.Get((string)d["model"]);
            p.Base = S.From((Dictionary<string, object>)d["base"]);
            p.RefWeapon = Wp((Dictionary<string, object>)d["refWeapon"]);
            foreach (object o in (ArrayList)d["tiers"])
            {
                Dictionary<string, object> t = (Dictionary<string, object>)o;
                Tier tr = new Tier(); tr.Name = (string)t["name"]; tr.Life = Convert.ToDouble(t["life"]); tr.Res = Convert.ToDouble(t["res"]);
                foreach (KeyValuePair<string, object> kv in (Dictionary<string, object>)t["slots"])
                {
                    Dictionary<string, object> sd = (Dictionary<string, object>)kv.Value;
                    Piece pc = new Piece(); pc.Map = S.From((Dictionary<string, object>)sd["stats"]); pc.Boss = pc.Map; pc.Desc = (string)sd["desc"];
                    if (sd.ContainsKey("fin")) pc.W = Wp((Dictionary<string, object>)sd["fin"]);
                    tr.Slots[kv.Key] = pc;
                }
                p.Tiers.Add(tr);
            }
            foreach (object o in (ArrayList)d["uniques"])
            {
                Dictionary<string, object> u = (Dictionary<string, object>)o;
                UniqueDef ud = new UniqueDef(); ud.En = (string)u["en"]; ud.Ko = (string)u["ko"]; ud.Note = (string)u["note"];
                ud.Map = S.From((Dictionary<string, object>)u["map"]); ud.Boss = S.From((Dictionary<string, object>)u["boss"]);
                p.Uniques.Add(ud);
            }
            foreach (object o in (ArrayList)d["notes"]) p.Notes.Add((string)o);
            if (d.ContainsKey("treeNodes")) foreach (object o in (ArrayList)d["treeNodes"]) p.TreeNodes.Add(Convert.ToInt32(o));
            if (d.ContainsKey("ascend")) foreach (object o in (ArrayList)d["ascend"]) p.Ascends.Add((string)o);
            if (d.ContainsKey("gems")) foreach (object o in (ArrayList)d["gems"])
                {
                    Dictionary<string, object> g = (Dictionary<string, object>)o;
                    GemDef gd = new GemDef(); gd.En = (string)g["en"]; gd.Ko = (string)g["ko"]; gd.Role = (string)g["role"]; gd.Need = Convert.ToInt32(g["need"]);
                    foreach (object so in (ArrayList)g["supports"]) { Dictionary<string, object> sd = (Dictionary<string, object>)so; GemName gn = new GemName(); gn.En = (string)sd["en"]; gn.Ko = (string)sd["ko"]; gd.Supports.Add(gn); }
                    p.Gems.Add(gd);
                }
            return p;
        }
    }

    class Result
    {
        public double Map, Boss, Life, Res, Chaos;
        public double Score { get { return Math.Sqrt(Map * Boss); } }
    }

    class SlotAdvice
    {
        public string Slot; public Piece Target;
        public double GainMap, GainBoss, Gain;       // 목표 장비로 바꿨을 때 (비율 - 1)
        public double DLife, DRes;
        public bool Empty;
    }

    class WeightRow { public StatEntry E; public double PerUnit; public double Unit; }   // PerUnit: 표시 수치 1당 ln(점수) 증가

    class Advisor
    {
        public Profile P; public int LevelCap;      // 0이면 요구 레벨 조건 없음
        public Dictionary<string, Piece> Gear = new Dictionary<string, Piece>();
        public Advisor(Profile p) { P = p; }

        public static Dictionary<string, Piece> With(Dictionary<string, Piece> g, string slot, Piece pc)
        {
            Dictionary<string, Piece> r = new Dictionary<string, Piece>(g);
            if (pc == null) r.Remove(slot); else r[slot] = pc;
            return r;
        }

        // 장비 구성 → 화력(맵·보스)과 방어 합계
        public Result Eval(Dictionary<string, Piece> g)
        {
            Result r = new Result();
            for (int mode = 0; mode < 2; mode++)
            {
                bool boss = mode == 1;
                S s = P.Base.Clone();
                Piece w1, w2; g.TryGetValue("weapon1", out w1); g.TryGetValue("weapon2", out w2);
                if (w1 != null && w1.W == null) w1 = null;
                if (w2 != null && w2.W == null) w2 = null;
                if (w1 == null) w1 = w2; if (w2 == null) w2 = w1;       // 한 자루만 알면 두 자루가 같다고 본다
                Weapon w = w1 == null ? P.RefWeapon : Weapon.Avg(w1.W, w2.W);
                foreach (KeyValuePair<string, Piece> kv in g)
                {
                    if (kv.Key == "weapon1" || kv.Key == "weapon2") continue;
                    s.Add(boss ? kv.Value.Boss : kv.Value.Map);
                }
                if (w1 != null)
                {
                    S a = boss ? w1.Boss : w1.Map, b = boss ? w2.Boss : w2.Map;
                    double wcb = (a["wcb"] + b["wcb"]) / 2;            // 무기 치명타 피해 보너스는 무기별이라 평균
                    s.Add(a); s.Add(b); s["wcb"] = s["wcb"] - a["wcb"] - b["wcb"] + wcb;
                }
                s["pp"] = -20;                                           // 무기는 표시 수치(품질 포함)를 그대로 쓴다
                double v = P.Model.Dps(s, w, boss);
                if (boss) r.Boss = v; else { r.Map = v; r.Life = s["life"]; r.Res = s["res"]; r.Chaos = s["_chaos"]; }
            }
            return r;
        }

        public Result Current() { return Eval(Gear); }
        public Result TierResult(Tier t) { return Eval(t.Slots); }

        public List<SlotAdvice> Priorities(Tier t)
        {
            Result cur = Current();
            List<SlotAdvice> l = new List<SlotAdvice>();
            foreach (string slot in Profile.SlotOrder)
            {
                Piece tg; if (!t.Slots.TryGetValue(slot, out tg)) continue;
                Result r = Eval(With(Gear, slot, tg));
                SlotAdvice a = new SlotAdvice(); a.Slot = slot; a.Target = tg; a.Empty = !Gear.ContainsKey(slot);
                a.GainMap = r.Map / cur.Map - 1; a.GainBoss = r.Boss / cur.Boss - 1; a.Gain = r.Score / cur.Score - 1;
                a.DLife = r.Life - cur.Life; a.DRes = r.Res - cur.Res;
                l.Add(a);
            }
            l.Sort(delegate(SlotAdvice a, SlotAdvice b) { return b.Gain.CompareTo(a.Gain); });
            return l;
        }

        // 후보 아이템을 부위에 넣었을 때의 변화
        public SlotAdvice Compare(string slot, Piece cand)
        {
            Result cur = Current(), r = Eval(With(Gear, slot, cand));
            SlotAdvice a = new SlotAdvice(); a.Slot = slot; a.Target = cand; a.Empty = !Gear.ContainsKey(slot);
            a.GainMap = r.Map / cur.Map - 1; a.GainBoss = r.Boss / cur.Boss - 1; a.Gain = r.Score / cur.Score - 1;
            a.DLife = r.Life - cur.Life; a.DRes = r.Res - cur.Res;
            return a;
        }

        static double UnitFor(StatEntry e)
        {
            if (e.Key == "lvm" || e.Key == "lvp" || e.Key == "shade") return 1;
            if (e.Key == "ex" || e.Key == "exch" || e.Key == "exph" || e.Key == "dark") return 5;
            return 10;
        }

        // 이 부위에서 옵션 수치 1이 점수에 주는 영향(현재 장비 상태 기준 수치 미분)
        public List<WeightRow> Weights(string slot)
        {
            bool weapon = slot.StartsWith("weapon");
            Piece cur; Gear.TryGetValue(slot, out cur);
            double s0 = Current().Score;
            List<WeightRow> l = new List<WeightRow>(); HashSet<string> seen = new HashSet<string>();
            foreach (StatEntry e in Db.Stats)
            {
                if (e.Key.StartsWith("_") || e.Key == "life" || e.Key == "res") continue;
                if (e.TradeId.Length == 0 || !seen.Add(e.TradeId)) continue;
                if (weapon && e.Local) continue;
                if (!weapon && e.Local) continue;
                double unit = UnitFor(e);
                Piece p = new Piece();
                if (cur != null) { p.Map = cur.Map.Clone(); p.Boss = cur.Boss.Clone(); p.W = cur.W; }
                else if (weapon) continue;
                p.Map[e.Key] = p.Map[e.Key] + unit * e.Mult; p.Boss[e.Key] = p.Boss[e.Key] + unit * e.Mult;
                double s1 = Eval(With(Gear, slot, p)).Score;
                double g = Math.Log(s1 / s0) / unit;
                if (g > 1e-5) { WeightRow w = new WeightRow(); w.E = e; w.PerUnit = g; w.Unit = unit; l.Add(w); }
            }
            l.Sort(delegate(WeightRow a, WeightRow b) { return (b.PerUnit * b.Unit).CompareTo(a.PerUnit * a.Unit); });
            return l;
        }

        static string N(double v, string f = "0.###") { return v.ToString(f, CultureInfo.InvariantCulture); }

        // 거래소 검색 조건(JSON). 지금 아이템보다 모델 점수가 minGain 이상 높은 것만 나오도록 옵션 가중합 하한을 건다.
        public string TradeQuery(string slot, Item current, Tier tier, double minGain, bool weighted, out string summary)
        {
            bool weapon = slot.StartsWith("weapon");
            StringBuilder sb = new StringBuilder(); StringBuilder sum = new StringBuilder();
            sb.Append("{\"query\":{\"status\":{\"option\":\"online\"},\"stats\":[");
            string cat = Profile.TradeCategory(slot, P.WeaponCat);
            string equip = "";
            if (weapon)
            {
                Piece cur; Gear.TryGetValue(slot, out cur);
                Weapon w = cur != null && cur.W != null ? cur.W : P.RefWeapon;
                // 물리와 원소 중 이 빌드에서 값어치가 큰 쪽의 DPS 하한을 올린다
                double s0 = Current().Score;
                Piece a = new Piece(), b = new Piece();
                if (cur != null) { a.Map = cur.Map; a.Boss = cur.Boss; b.Map = cur.Map; b.Boss = cur.Boss; }
                a.W = w.Clone(); a.W.PMin *= 1.1; a.W.PMax *= 1.1; b.W = w.Clone(); b.W.Ele = b.W.Ele * 1.1 + 1;
                double gp = Eval(With(Gear, slot, a)).Score / s0 - 1, ge = Eval(With(Gear, slot, b)).Score / s0 - 1;
                double f = 1 + Math.Max(minGain, 0.02) * 2;        // 한 자루만 바꾸면 효과가 절반이라 무기 수치는 두 배 폭으로
                if (ge >= gp)
                {
                    equip = "\"edps\":{\"min\":" + N(w.EDps * f, "0") + "},\"crit\":{\"min\":" + N(Math.Floor(w.Crit * 0.95 * 10) / 10, "0.#") + "}";
                    sum.Append("원소 DPS " + N(w.EDps * f, "0") + " 이상, 치명타 " + N(Math.Floor(w.Crit * 0.95 * 10) / 10, "0.#") + "% 이상");
                }
                else
                {
                    equip = "\"pdps\":{\"min\":" + N(w.PDps * f, "0") + "},\"crit\":{\"min\":" + N(Math.Floor(w.Crit * 0.95 * 10) / 10, "0.#") + "}";
                    sum.Append("물리 DPS " + N(w.PDps * f, "0") + " 이상, 치명타 " + N(Math.Floor(w.Crit * 0.95 * 10) / 10, "0.#") + "% 이상");
                }
                sb.Append("{\"type\":\"and\",\"filters\":[]}");
            }
            else
            {
                List<WeightRow> ws = Weights(slot);
                double curSum = 0;
                if (current != null)
                {
                    if (current.UniqueKnown)
                    {
                        // 고유는 줄 단위로 못 나누므로, 생명력·저항만 남긴 빈 부위 대비 로그 이득을 기준으로 삼는다
                        Piece bare = new Piece(); bare.Map["life"] = current.Life; bare.Map["res"] = current.Res; bare.Boss = bare.Map;
                        curSum = Math.Log(Current().Score / Eval(With(Gear, slot, bare)).Score);
                    }
                    else foreach (ModLine m in current.Lines)
                        if (m.Counted && m.E.Key != "life" && m.E.Key != "res")
                            foreach (WeightRow w in ws) if (w.E.Key == m.E.Key) { curSum += w.PerUnit * m.Value * m.E.Mult / w.E.Mult; break; }
                }
                double goal = curSum + Math.Log(1 + minGain);
                if (weighted)
                {
                    // 가중합 검색: 거래 사이트에 로그인한 브라우저에서만 된다(비로그인은 "Query is too complex")
                    sb.Append("{\"type\":\"weight\",\"value\":{\"min\":" + N(goal * 100, "0.##") + "},\"filters\":[");
                    int n = 0;
                    foreach (WeightRow w in ws)
                    {
                        if (n >= 24) break;
                        if (n++ > 0) sb.Append(',');
                        sb.Append("{\"id\":\"" + w.E.TradeId + "\",\"value\":{\"weight\":" + N(w.PerUnit * 100, "0.####") + "}}");
                    }
                    sb.Append("]}");
                    sum.Append("옵션 가중합 " + N(goal * 100, "0.#") + " 이상 (지금 아이템 " + N(curSum * 100, "0.#") + ")");
                }
                else
                {
                    // 개수 검색(로그인 불필요): 값어치 큰 옵션 8개 중 k개 이상. 옵션 하나의 하한은 그것만으로 step 만큼 오르는 수치
                    double step = Math.Max(Math.Log(1.03), goal / 4);
                    int k = Math.Max(1, Math.Min(4, (int)Math.Ceiling(goal / step - 1e-9)));
                    sb.Append("{\"type\":\"count\",\"value\":{\"min\":" + k + "},\"filters\":[");
                    int n = 0;
                    foreach (WeightRow w in ws)
                    {
                        if (n >= 8) break;
                        double min = Math.Ceiling(step / w.PerUnit - 1e-9);
                        if (min > 400) continue;
                        if (n++ > 0) sb.Append(',');
                        sb.Append("{\"id\":\"" + w.E.TradeId + "\",\"value\":{\"min\":" + N(min, "0") + "}}");
                    }
                    sb.Append("]}");
                    sum.Append("값어치 큰 옵션 " + n + "개 중 " + k + "개 이상 (옵션 하나가 +" + N((Math.Exp(step) - 1) * 100, "0.#") + "% 이상)");
                }
                // 생명력·저항: 계획한 합계 밑으로 내려가지 않게, 이미 밑이면 지금보다 줄지 않게
                Result cr = Current();
                double life = current != null ? current.Life : 0, res = current != null ? current.Res : 0;
                double needLife = Math.Max(0, Math.Min(life, tier.Life - (cr.Life - life)));
                double needRes = Math.Max(0, Math.Min(res, tier.Res - (cr.Res - res)));
                sb.Append(",{\"type\":\"and\",\"filters\":[");
                bool any = false;
                if (needLife >= 1) { sb.Append("{\"id\":\"pseudo.pseudo_total_life\",\"value\":{\"min\":" + N(Math.Floor(needLife), "0") + "}}"); any = true; sum.Append(", 생명력 " + N(Math.Floor(needLife), "0") + " 이상"); }
                if (needRes >= 1) { if (any) sb.Append(','); sb.Append("{\"id\":\"pseudo.pseudo_total_elemental_resistance\",\"value\":{\"min\":" + N(Math.Floor(needRes), "0") + "}}"); sum.Append(", 원소 저항 합 " + N(Math.Floor(needRes), "0") + "% 이상"); }
                sb.Append("]}");
            }
            sb.Append("],\"filters\":{\"type_filters\":{\"filters\":{\"category\":{\"option\":\"" + cat + "\"}}}");
            if (equip.Length > 0) sb.Append(",\"equipment_filters\":{\"filters\":{" + equip + "}}");
            if (LevelCap > 0) { sb.Append(",\"req_filters\":{\"filters\":{\"lvl\":{\"max\":" + LevelCap + "}}}"); sum.Append(", 요구 레벨 " + LevelCap + " 이하"); }
            sb.Append("}},\"sort\":{\"price\":\"asc\"}}");
            summary = sum.ToString();
            return sb.ToString();
        }
    }
}
