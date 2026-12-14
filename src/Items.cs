// 아이템 읽기: 게임에서 Ctrl+C로 복사한 글(한글·영문), Path of Building 저장 파일, 공식 거래 API 응답.
// 옵션 문구는 stats.tsv(한글·영문 문구와 거래 stat id)로 모델 키에 연결한다.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace GearAdvisor
{
    class StatEntry
    {
        public string Ref, Key, TradeId, Kinds, Ko;
        public double Mult;
        public bool Local;
    }
    class StatHit { public StatEntry E; public bool Negate; }

    class BaseInfo { public string Ko, En, Cat; }

    static class Db
    {
        public static readonly List<StatEntry> Stats = new List<StatEntry>();
        static readonly Dictionary<string, List<StatHit>> byText = new Dictionary<string, List<StatHit>>();
        public static readonly Dictionary<string, BaseInfo> Bases = new Dictionary<string, BaseInfo>();      // 한글·영문 이름 → 기본 아이템
        public static readonly Dictionary<string, BaseInfo> Uniques = new Dictionary<string, BaseInfo>();    // 한글·영문 이름 → 고유
        public static readonly Dictionary<string, Weapon> WeaponBases = new Dictionary<string, Weapon>();    // 영문 기본 이름 → 기본 수치
        static List<string> baseNamesByLen;

        public static string Resource(string name)
        {
            Assembly a = Assembly.GetExecutingAssembly();
            using (Stream s = a.GetManifestResourceStream(name))
            {
                if (s == null) throw new Exception("내장 데이터 없음: " + name);
                using (StreamReader r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
            }
        }
        public static double D(string s) { double v; double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v); return v; }

        public static void Load()
        {
            if (Stats.Count > 0) return;
            foreach (string line in Resource("stats.tsv").Split('\n'))
            {
                string[] f = line.TrimEnd('\r').Split('\t');
                if (f.Length < 8) continue;
                StatEntry e = new StatEntry();
                e.Ref = f[0]; e.Key = f[1]; e.Mult = D(f[2]); e.Local = f[3] == "1"; e.TradeId = f[4]; e.Kinds = f[5];
                Stats.Add(e);
                e.Ko = f[6].Split(new string[] { ";;" }, StringSplitOptions.None)[0]; if (e.Ko.Length > 0) e.Ko = e.Ko.Substring(1);
                foreach (string part in (f[6] + ";;" + f[7]).Split(new string[] { ";;" }, StringSplitOptions.RemoveEmptyEntries))
                {
                    bool neg = part[0] == '-';
                    List<double> dummy;
                    string key = Norm(part.Substring(1), out dummy);
                    List<StatHit> l;
                    if (!byText.TryGetValue(key, out l)) { l = new List<StatHit>(); byText[key] = l; }
                    StatHit h = new StatHit(); h.E = e; h.Negate = neg; l.Add(h);
                }
            }
            foreach (string line in Resource("items.tsv").Split('\n'))
            {
                string[] f = line.TrimEnd('\r').Split('\t');
                if (f.Length < 4) continue;
                if (f[0] == "W")
                {
                    Weapon w = new Weapon(); w.PMin = D(f[2]); w.PMax = D(f[3]); w.Aps = D(f[4]); w.Crit = D(f[5]); w.Ele = f.Length > 6 ? D(f[6]) : 0;
                    WeaponBases[f[1]] = w; continue;
                }
                BaseInfo b = new BaseInfo(); b.Ko = f[1]; b.En = f[2]; b.Cat = f[3];
                Dictionary<string, BaseInfo> t = f[0] == "U" ? Uniques : Bases;
                if (!t.ContainsKey(b.Ko)) t[b.Ko] = b;
                if (!t.ContainsKey(b.En)) t[b.En] = b;
            }
            baseNamesByLen = new List<string>(Bases.Keys);
            baseNamesByLen.Sort(delegate(string a, string b) { return b.Length.CompareTo(a.Length); });
        }

        static readonly Regex RxPobTag = new Regex(@"^(\{[^}]*\})+", RegexOptions.Compiled);
        static readonly Regex RxMarkup = new Regex(@"\[(?:[^\]\|]*\|)?([^\]]*)\]", RegexOptions.Compiled);
        static readonly Regex RxTail = new Regex(@"\s*\((implicit|rune|enchant|fractured|desecrated|crafted|augmented|unmet|mutated)\)\s*$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex RxRange = new Regex(@"\((-?\d+(?:\.\d+)?)-(-?\d+(?:\.\d+)?)\)", RegexOptions.Compiled);
        static readonly Regex RxNum = new Regex(@"(?<![\w.])[+\-]?\d+(?:\.\d+)?", RegexOptions.Compiled);
        static readonly Regex RxSpace = new Regex(@"\s+", RegexOptions.Compiled);

        // ---- 표시 언어: 0 원문, 1 한글, 2 영어
        public static int Lang;
        static Dictionary<string, string> toKo, toEn;
        static readonly Regex RxNumTok = new Regex(@"(?<![\w.])[+\-]?\d+(?:\.\d+)?", RegexOptions.Compiled);
        static string TKey(string tpl) { return RxSpace.Replace(tpl.Replace("+#", "#"), " ").Trim().ToLowerInvariant(); }
        static void LoadTrans()
        {
            toKo = new Dictionary<string, string>(); toEn = new Dictionary<string, string>();
            foreach (string line in Resource("trans.tsv").Split('\n'))
            {
                string[] f = line.TrimEnd('\r').Split('\t'); if (f.Length < 2) continue;
                string kk = TKey(f[0]), ke = TKey(f[1]);
                if (!toEn.ContainsKey(kk)) toEn[kk] = f[1];
                if (!toKo.ContainsKey(ke)) toKo[ke] = f[0];
            }
        }
        // 옵션 한 줄을 표시 언어로 바꾼다. 표에 없는 줄은 원문 그대로.
        public static string Show(string line)
        {
            if (Lang == 0 || string.IsNullOrEmpty(line)) return line;
            try
            {
                if (toKo == null) LoadTrans();
                string s = RxPobTag.Replace(line.Trim(), "");
                s = RxMarkup.Replace(s, "$1");
                string tail = "";
                while (RxTail.IsMatch(s)) { tail = RxTail.Match(s).Value + tail; s = RxTail.Replace(s, ""); }
                List<string> nums = new List<string>();
                string key = RxNumTok.Replace(RxRange.Replace(s, delegate(Match m) { return ((D(m.Groups[1].Value) + D(m.Groups[2].Value)) / 2).ToString(CultureInfo.InvariantCulture); }), delegate(Match m) { nums.Add(m.Value); return "#"; });
                key = RxSpace.Replace(key, " ").Trim().ToLowerInvariant();
                string tpl;
                if (!(Lang == 1 ? toKo : toEn).TryGetValue(key, out tpl)) return line;
                StringBuilder sb = new StringBuilder(); int k = 0;
                for (int i = 0; i < tpl.Length; i++)
                {
                    if (tpl[i] == '#' && k < nums.Count)
                    {
                        string n = nums[k++]; bool plus = sb.Length > 0 && sb[sb.Length - 1] == '+';
                        if (plus) { sb.Length--; sb.Append(n.StartsWith("-") ? n : "+" + n.TrimStart('+')); }
                        else sb.Append(n);
                    }
                    else sb.Append(tpl[i]);
                }
                return sb.ToString() + tail;
            }
            catch { return line; }
        }
        // 기본 아이템·고유 이름을 표시 언어로
        public static string ShowName(string name)
        {
            if (Lang == 0 || string.IsNullOrEmpty(name)) return name;
            BaseInfo b;
            if (Bases.TryGetValue(name, out b) || Uniques.TryGetValue(name, out b)) return Lang == 1 ? b.Ko : b.En;
            foreach (string k in baseNamesByLen) if (name.Contains(k)) { BaseInfo x = Bases[k]; return name.Replace(k, Lang == 1 ? x.Ko : x.En); }
            return name;
        }

        // 옵션 한 줄을 숫자 자리표시(#)로 바꾼 비교용 글로 만든다
        public static string Norm(string line, out List<double> nums)
        {
            List<double> n = new List<double>();
            string s = RxPobTag.Replace(line.Trim(), "");
            s = RxMarkup.Replace(s, "$1");
            while (RxTail.IsMatch(s)) s = RxTail.Replace(s, "");
            s = RxRange.Replace(s, delegate(Match m) { return ((D(m.Groups[1].Value) + D(m.Groups[2].Value)) / 2).ToString(CultureInfo.InvariantCulture); });
            s = RxNum.Replace(s, delegate(Match m) { n.Add(D(m.Value)); return "#"; });
            s = RxSpace.Replace(s, " ").Trim().ToLowerInvariant();
            nums = n;
            return s;
        }

        public static StatHit Match(string line, bool weapon, out double value)
        {
            value = 0;
            List<double> nums; List<StatHit> l;
            if (!byText.TryGetValue(Norm(line, out nums), out l)) return null;
            StatHit pick = null;
            foreach (StatHit h in l) if (h.E.Local == weapon) { pick = h; break; }
            if (pick == null) pick = l[0];
            if (nums.Count == 0) value = 1;
            else if (nums.Count >= 2 && pick.E.Ref.StartsWith("Adds")) value = (nums[0] + nums[1]) / 2;
            else value = nums[0];
            if (pick.Negate) value = -value;
            return pick;
        }

        // 이름 줄에서 기본 아이템을 찾는다(마법 아이템은 접두·접미어가 붙어 있어 포함 관계로 찾음)
        public static BaseInfo FindBase(string name)
        {
            BaseInfo b;
            if (Bases.TryGetValue(name, out b)) return b;
            foreach (string k in baseNamesByLen) if (name.Contains(k)) return Bases[k];
            return null;
        }
    }

    class ModLine
    {
        public string Text; public StatEntry E; public double Value;   // E == null 이면 인식 못 한 줄
        public bool Counted;                                            // 모델 계산에 들어가는 줄
    }

    class Item
    {
        public string Name = "", Base = "", Rarity = "", Cat = "", Raw = "", Format = "clip";
        public int ItemLevel, Quality;
        public bool IsUnique, IsWeapon;
        public Weapon W;
        public S Map = new S(), Boss = new S();          // 모델 키 합계(고유는 맵·보스 가정이 다를 수 있음)
        public List<ModLine> Lines = new List<ModLine>();
        public string UniqueNote;
        public bool UniqueKnown;
        public string PriceText = "";                    // 거래 목록에서 온 경우

        public double Life { get { return Map["life"]; } }
        public double Res { get { return Map["res"]; } }
        public string Title { get { string n = Db.ShowName(Name), bs = Db.ShowName(Base); return Name.Length > 0 && Name != Base ? n + " (" + bs + ")" : bs; } }

        static readonly string[,] ClassCats = {
            { "단검", "weapon.dagger" }, { "Daggers", "weapon.dagger" }, { "장갑", "gloves" }, { "Gloves", "gloves" }, { "투구", "helmet" }, { "Helmets", "helmet" },
            { "갑옷", "body" }, { "Body Armours", "body" }, { "장화", "boots" }, { "Boots", "boots" }, { "반지", "ring" }, { "Rings", "ring" },
            { "목걸이", "amulet" }, { "Amulets", "amulet" }, { "허리띠", "belt" }, { "Belts", "belt" }, { "활", "weapon.bow" }, { "Bows", "weapon.bow" },
            { "창", "weapon.spear" }, { "Spears", "weapon.spear" }, { "화살통", "quiver" }, { "Quivers", "quiver" } };

        public static bool LooksLikeItem(string t)
        {
            if (string.IsNullOrEmpty(t) || t.Length > 8000) return false;
            return t.StartsWith("아이템 종류:") || t.StartsWith("Item Class:") || t.StartsWith("아이템 희귀도:") || t.StartsWith("Rarity:");
        }
        static string After(string l) { int i = l.IndexOf(':'); return i < 0 ? "" : l.Substring(i + 1).Trim(); }
        static readonly Regex RxPair = new Regex(@"(\d+(?:\.\d+)?)\s*-\s*(\d+(?:\.\d+)?)", RegexOptions.Compiled);
        static readonly Regex RxOne = new Regex(@"(\d+(?:\.\d+)?)", RegexOptions.Compiled);
        static bool Has(string l, params string[] keys) { foreach (string k in keys) if (l.StartsWith(k)) return true; return false; }

        void Resolve(string className)
        {
            BaseInfo u;
            if (Rarity == "unique" && Db.Uniques.TryGetValue(Name, out u)) { IsUnique = true; Cat = u.Cat; }
            else if (Rarity == "unique") IsUnique = true;
            BaseInfo b = Db.FindBase(Base);
            if (b == null && Name.Length > 0) b = Db.FindBase(Name);
            if (b != null && Cat.Length == 0) Cat = b.Cat;
            if (Cat.Length == 0 && className != null)
                for (int i = 0; i < ClassCats.GetLength(0); i++) if (className == ClassCats[i, 0]) { Cat = ClassCats[i, 1]; break; }
        }
        static string Rar(string r)
        {
            r = r.Trim().ToLowerInvariant();
            if (r == "고유" || r == "unique" || r == "relic") return "unique";
            if (r == "희귀" || r == "rare") return "rare";
            if (r == "마법" || r == "magic") return "magic";
            return "normal";
        }

        void AddMod(string text, bool weaponCtx)
        {
            double v; StatHit h = Db.Match(text, weaponCtx, out v);
            ModLine m = new ModLine(); m.Text = text.Trim(); m.Value = v;
            if (h != null) m.E = h.E;
            Lines.Add(m);
        }

        // 줄 목록을 모델 키 합계로. 고유 아이템 표가 있으면 화력 키는 표의 가정값을 쓴다.
        public void Finish(Profile p)
        {
            Map = new S(); Boss = new S(); UniqueKnown = false; UniqueNote = null;
            UniqueDef ud = null;
            if (IsUnique && p != null) ud = p.FindUnique(Name);
            foreach (ModLine m in Lines)
            {
                m.Counted = false;
                if (m.E == null) continue;
                string k = m.E.Key;
                if (IsWeapon && (m.E.Local || k == "_local")) continue;
                if (!IsWeapon && k == "_local") continue;
                bool info = k.StartsWith("_");
                if (ud != null && !info && k != "life" && k != "res") continue;
                Map[k] = Map[k] + m.Value * m.E.Mult; Boss[k] = Boss[k] + m.Value * m.E.Mult;
                m.Counted = !info;
            }
            if (ud != null) { Map.Add(ud.Map); Boss.Add(ud.Boss); UniqueKnown = true; UniqueNote = ud.Note; }
        }

        // ---- 게임에서 복사한 글
        public static Item FromClipboard(string text)
        {
            Item it = new Item(); it.Raw = text; it.Format = "clip";
            string[] lines = text.Replace("\r", "").Split('\n');
            int section = 0; List<string> head = new List<string>(); string cls = null;
            double pmin = 0, pmax = 0, ele = 0, aps = 0, crit = 0;
            List<string> mods = new List<string>();
            foreach (string raw in lines)
            {
                string l = raw.Trim();
                if (l.StartsWith("-----")) { section++; continue; }
                if (l.Length == 0) continue;
                if (Has(l, "아이템 종류:", "Item Class:")) { cls = After(l); continue; }
                if (Has(l, "아이템 희귀도:", "Rarity:")) { it.Rarity = Rar(After(l)); continue; }
                if (section == 0) { head.Add(l); continue; }
                if (Has(l, "물리 피해:", "Physical Damage:")) { Match m = RxPair.Match(After(l)); if (m.Success) { pmin = Db.D(m.Groups[1].Value); pmax = Db.D(m.Groups[2].Value); } continue; }
                if (Has(l, "원소 피해:", "화염 피해:", "냉기 피해:", "번개 피해:", "Elemental Damage:", "Fire Damage:", "Cold Damage:", "Lightning Damage:"))
                { foreach (Match m in RxPair.Matches(After(l))) ele += (Db.D(m.Groups[1].Value) + Db.D(m.Groups[2].Value)) / 2; continue; }
                if (Has(l, "카오스 피해:", "Chaos Damage:")) continue;
                if (Has(l, "초당 공격 횟수:", "Attacks per Second:")) { Match m = RxOne.Match(After(l)); if (m.Success) aps = Db.D(m.Groups[1].Value); continue; }
                if (Has(l, "치명타 명중 확률:", "치명타 확률:", "Critical Hit Chance:")) { Match m = RxOne.Match(After(l)); if (m.Success) crit = Db.D(m.Groups[1].Value); continue; }
                if (Has(l, "아이템 레벨:", "Item Level:")) { Match m = RxOne.Match(After(l)); if (m.Success) it.ItemLevel = (int)Db.D(m.Groups[1].Value); continue; }
                if (Has(l, "퀄리티:", "Quality:")) { Match m = RxOne.Match(After(l)); if (m.Success) it.Quality = (int)Db.D(m.Groups[1].Value); continue; }
                mods.Add(l);
            }
            if (head.Count > 0) it.Name = head[0];
            it.Base = head.Count > 1 ? head[head.Count - 1] : it.Name;
            it.Resolve(cls);
            it.IsWeapon = aps > 0 && it.Cat.StartsWith("weapon") || (aps > 0 && it.Cat.Length == 0);
            if (it.IsWeapon) { it.W = new Weapon(); it.W.PMin = pmin; it.W.PMax = pmax; it.W.Ele = ele; it.W.Aps = aps; it.W.Crit = crit; }
            foreach (string l in mods)
            {
                double v; bool known = Db.Match(l, it.IsWeapon, out v) != null;
                // '이름: 값' 꼴의 속성 줄(요구 사항, 홈 등)과 설명 글은 옵션이 아니다
                if (!known && (l.Contains(":") || !Regex.IsMatch(l, @"\d"))) continue;
                it.AddMod(l, it.IsWeapon);
            }
            return it;
        }

        // ---- Path of Building 저장 파일의 아이템 글(영문)
        public static Item FromPob(string text)
        {
            Item it = new Item(); it.Raw = text; it.Format = "pob";
            List<string> lines = new List<string>();
            foreach (string raw in text.Replace("\r", "").Split('\n')) { string l = raw.Trim(); if (l.Length > 0) lines.Add(l); }
            int i = 0;
            if (i < lines.Count && lines[i].StartsWith("Rarity:")) { it.Rarity = Rar(After(lines[i])); i++; }
            List<string> head = new List<string>();
            while (i < lines.Count && !Regex.IsMatch(lines[i], @"^[A-Za-z ]+: ") && head.Count < 2) { head.Add(lines[i]); i++; }
            if (head.Count > 0) it.Name = head[0];
            it.Base = head.Count > 1 ? head[1] : it.Name;
            bool inMods = false; List<string> mods = new List<string>();
            for (; i < lines.Count; i++)
            {
                string l = lines[i];
                if (!inMods)
                {
                    if (l.StartsWith("Implicits:")) { inMods = true; continue; }
                    if (l.StartsWith("Item Level:")) it.ItemLevel = (int)Db.D(After(l));
                    else if (l.StartsWith("Quality:")) it.Quality = (int)Db.D(After(l));
                    continue;
                }
                if (l == "Corrupted" || l == "Mirrored" || l == "Sanctified" || l == "Twice Corrupted") continue;
                mods.Add(l);
            }
            it.Resolve(null);
            BaseInfo b = Db.FindBase(it.Base);
            Weapon wb;
            if (b != null && Db.WeaponBases.TryGetValue(b.En, out wb))
            {
                // 기본 수치에 무기 자체 옵션을 적용해 표시 수치를 만든다
                it.IsWeapon = true;
                double addMin = 0, addMax = 0, pp = 0, ele = 0, was = 0, critAdd = 0;
                foreach (string l in mods)
                {
                    double v; StatHit h = Db.Match(l, true, out v);
                    if (h == null) continue;
                    List<double> nums; Db.Norm(l, out nums);
                    string r = h.E.Ref;
                    if (r == "Adds # to # Physical Damage" && nums.Count >= 2) { addMin += nums[0]; addMax += nums[1]; }
                    else if (r == "Adds # to # Fire Damage" || r == "Adds # to # Cold Damage" || r == "Adds # to # Lightning Damage") ele += v;
                    else if (r == "#% increased Physical Damage") pp += v;
                    else if (r == "#% increased Attack Speed" && h.E.Local) was += v;
                    else if (r == "#% to Critical Hit Chance") critAdd += v;
                }
                double m = 1 + (pp + it.Quality) / 100.0;
                it.W = new Weapon();
                it.W.PMin = (wb.PMin + addMin) * m; it.W.PMax = (wb.PMax + addMax) * m; it.W.Aps = wb.Aps * (1 + was / 100); it.W.Crit = wb.Crit + critAdd; it.W.Ele = wb.Ele + ele;
            }
            foreach (string l in mods) it.AddMod(l, it.IsWeapon);
            return it;
        }

        // ---- 공식 거래 API fetch 응답의 item 객체
        static string Strip(string s) { return Regex.Replace(s ?? "", @"\[(?:[^\]\|]*\|)?([^\]]*)\]", "$1"); }
        public static Item FromTrade(Dictionary<string, object> j)
        {
            Item it = new Item(); it.Format = "trade";
            object o;
            it.Name = j.TryGetValue("name", out o) ? Strip(o as string) : "";
            it.Base = j.TryGetValue("baseType", out o) ? Strip(o as string) : (j.TryGetValue("typeLine", out o) ? Strip(o as string) : "");
            if (it.Name.Length == 0) it.Name = j.TryGetValue("typeLine", out o) ? Strip(o as string) : it.Base;
            it.Rarity = j.TryGetValue("rarity", out o) ? Rar(o as string ?? "") : "rare";
            if (j.TryGetValue("ilvl", out o)) it.ItemLevel = Convert.ToInt32(o);
            it.Resolve(null);
            double pmin = 0, pmax = 0, ele = 0, aps = 0, crit = 0;
            if (j.TryGetValue("properties", out o) && o is ArrayList)
                foreach (object po in (ArrayList)o)
                {
                    Dictionary<string, object> p = po as Dictionary<string, object>; if (p == null) continue;
                    string n = Strip(p["name"] as string); ArrayList vals = p.ContainsKey("values") ? p["values"] as ArrayList : null;
                    if (vals == null || vals.Count == 0) continue;
                    List<string> vs = new List<string>();
                    foreach (object vo in vals) { ArrayList pair = vo as ArrayList; if (pair != null && pair.Count > 0) vs.Add(Convert.ToString(pair[0], CultureInfo.InvariantCulture)); }
                    string all = string.Join(", ", vs.ToArray());
                    if (n.Contains("Physical Damage") || n.Contains("물리 피해")) { Match m = RxPair.Match(all); if (m.Success) { pmin = Db.D(m.Groups[1].Value); pmax = Db.D(m.Groups[2].Value); } }
                    else if (n.Contains("Elemental Damage") || n.Contains("Fire Damage") || n.Contains("Cold Damage") || n.Contains("Lightning Damage") || n.Contains("원소 피해") || n.Contains("화염 피해") || n.Contains("냉기 피해") || n.Contains("번개 피해"))
                    { foreach (Match m in RxPair.Matches(all)) ele += (Db.D(m.Groups[1].Value) + Db.D(m.Groups[2].Value)) / 2; }
                    else if (n.Contains("Attacks per Second") || n.Contains("초당 공격 횟수")) { Match m = RxOne.Match(all); if (m.Success) aps = Db.D(m.Groups[1].Value); }
                    else if (n.Contains("Critical Hit Chance") || n.Contains("치명타")) { Match m = RxOne.Match(all); if (m.Success) crit = Db.D(m.Groups[1].Value); }
                    else if (n.Contains("Quality") || n.Contains("퀄리티")) { Match m = RxOne.Match(all); if (m.Success) it.Quality = (int)Db.D(m.Groups[1].Value); }
                }
            it.IsWeapon = aps > 0;
            if (it.IsWeapon) { it.W = new Weapon(); it.W.PMin = pmin; it.W.PMax = pmax; it.W.Ele = ele; it.W.Aps = aps; it.W.Crit = crit; }
            foreach (string grp in new string[] { "enchantMods", "runeMods", "implicitMods", "explicitMods", "fracturedMods", "desecratedMods", "craftedMods" })
                if (j.TryGetValue(grp, out o) && o is ArrayList)
                    foreach (object mo in (ArrayList)o)
                    {
                        // 1.0 응답은 옵션이 {description, hash, mods} 객체로 온다. 예전 형식(글)도 받는다.
                        Dictionary<string, object> md = mo as Dictionary<string, object>;
                        string l = md != null ? (md.ContainsKey("description") ? md["description"] as string : "") : mo as string;
                        l = Strip(l).Replace("\n", " ").Trim();
                        if (l.Length > 0) it.AddMod(l, it.IsWeapon);
                    }
            StringBuilder sb = new StringBuilder();
            sb.Append(it.Name).Append('\n').Append(it.Base).Append('\n');
            foreach (ModLine m in it.Lines) sb.Append(m.Text).Append('\n');
            it.Raw = sb.ToString();
            return it;
        }

        public static Item Reparse(string format, string raw)
        {
            if (format == "pob") return FromPob(raw);
            return FromClipboard(raw);
        }
    }

    // Path of Building 저장 파일(xml)에서 현재 장비 세트를 읽는다
    static class PobFile
    {
        static readonly Dictionary<string, string> SlotMap = new Dictionary<string, string> {
            { "Weapon 1", "weapon1" }, { "Weapon 2", "weapon2" }, { "Helmet", "helmet" }, { "Body Armour", "body" }, { "Gloves", "gloves" }, { "Boots", "boots" },
            { "Amulet", "amulet" }, { "Ring 1", "ring1" }, { "Ring 2", "ring2" }, { "Belt", "belt" } };

        public static Dictionary<string, Item> Read(string path, out string info)
        {
            XmlDocument doc = new XmlDocument();
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) doc.Load(fs);
            XmlNode build = doc.SelectSingleNode("//Build");
            info = "";
            if (build != null && build.Attributes != null)
            {
                XmlAttribute a = build.Attributes["ascendClassName"], c = build.Attributes["className"], lv = build.Attributes["level"];
                info = (a != null && a.Value.Length > 0 && a.Value != "None" ? a.Value : (c != null ? c.Value : "")) + (lv != null ? " 레벨 " + lv.Value : "");
            }
            XmlNode items = doc.SelectSingleNode("//Items");
            if (items == null) throw new Exception("이 파일에는 장비 정보가 없습니다.");
            Dictionary<string, string> raw = new Dictionary<string, string>();
            foreach (XmlNode n in items.SelectNodes("Item")) if (n.Attributes["id"] != null) raw[n.Attributes["id"].Value] = n.InnerText;
            string active = items.Attributes["activeItemSet"] != null ? items.Attributes["activeItemSet"].Value : "1";
            XmlNode set = items.SelectSingleNode("ItemSet[@id='" + active + "']") ?? items.SelectSingleNode("ItemSet");
            Dictionary<string, Item> res = new Dictionary<string, Item>();
            XmlNodeList slots = set != null ? set.SelectNodes("Slot") : items.SelectNodes("Slot");
            foreach (XmlNode s in slots)
            {
                string name = s.Attributes["name"] != null ? s.Attributes["name"].Value : "", id = s.Attributes["itemId"] != null ? s.Attributes["itemId"].Value : "0";
                string slot; string text;
                if (!SlotMap.TryGetValue(name, out slot) || id == "0" || !raw.TryGetValue(id, out text)) continue;
                res[slot] = Item.FromPob(text);
            }
            return res;
        }

        public static string DefaultFolder()
        {
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            return Path.Combine(Path.Combine(docs, "Path of Building (PoE2)"), "Builds");
        }
        public static string Newest(string folder)
        {
            if (!Directory.Exists(folder)) return null;
            string best = null; DateTime bt = DateTime.MinValue;
            foreach (string f in Directory.GetFiles(folder, "*.xml", SearchOption.AllDirectories))
            {
                DateTime t = File.GetLastWriteTimeUtc(f);
                if (t > bt) { bt = t; best = f; }
            }
            return best;
        }
    }
}
