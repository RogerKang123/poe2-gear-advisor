// 캐릭터 자동 분석: Path of Building 저장 파일에서 레벨·방어 수치·젬·트리·장비를 읽어 약점과 개선 순서를 낸다.
// PoB 파일이 없으면 Ctrl+C 로 읽은 장비만으로 볼 수 있는 항목만 판정한다.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;

namespace GearAdvisor
{
    class GemInfo { public string Name = "", SkillId = ""; public int Level; public bool Enabled = true; public bool Support { get { return SkillId.IndexOf("Support", StringComparison.OrdinalIgnoreCase) >= 0; } } }
    class SkillGroup { public List<GemInfo> Gems = new List<GemInfo>(); public bool Enabled = true; }

    class Character
    {
        public string File = "", ClassName = "", Ascend = "", League = "", TreeVersion = "";
        public int Level; public DateTime Saved;
        public Dictionary<string, double> Stats = new Dictionary<string, double>();
        public List<SkillGroup> Skills = new List<SkillGroup>();
        public HashSet<int> Nodes = new HashSet<int>();
        public Dictionary<string, Item> Items = new Dictionary<string, Item>();
        public double St(string k) { double v; return Stats.TryGetValue(k, out v) ? v : 0; }
        public bool Has(string k) { return Stats.ContainsKey(k); }

        static string At(XmlNode n, string a) { return n != null && n.Attributes != null && n.Attributes[a] != null ? n.Attributes[a].Value : ""; }

        public static Character Read(string path)
        {
            Character c = new Character(); c.File = path; c.Saved = System.IO.File.GetLastWriteTime(path);
            XmlDocument doc = new XmlDocument();
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) doc.Load(fs);
            XmlNode b = doc.SelectSingleNode("//Build");
            c.ClassName = At(b, "className"); c.Ascend = At(b, "ascendClassName"); if (c.Ascend == "None") c.Ascend = "";
            int.TryParse(At(b, "level"), out c.Level);
            if (b != null) foreach (XmlNode s in b.SelectNodes("PlayerStat"))
                {
                    double v; if (double.TryParse(At(s, "value"), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) c.Stats[At(s, "stat")] = v;
                }
            c.League = At(doc.SelectSingleNode("//Import"), "lastLeague");
            XmlNode skills = doc.SelectSingleNode("//Skills");
            if (skills != null)
            {
                string act = At(skills, "activeSkillSet"); if (act.Length == 0) act = "1";
                XmlNode set = skills.SelectSingleNode("SkillSet[@id='" + act + "']") ?? skills.SelectSingleNode("SkillSet") ?? skills;
                foreach (XmlNode sk in set.SelectNodes("Skill"))
                {
                    SkillGroup g = new SkillGroup(); g.Enabled = At(sk, "enabled") != "false";
                    foreach (XmlNode gm in sk.SelectNodes("Gem"))
                    {
                        GemInfo gi = new GemInfo(); gi.Name = At(gm, "nameSpec"); gi.SkillId = At(gm, "skillId"); int.TryParse(At(gm, "level"), out gi.Level); gi.Enabled = At(gm, "enabled") != "false";
                        g.Gems.Add(gi);
                    }
                    if (g.Gems.Count > 0) c.Skills.Add(g);
                }
            }
            XmlNode tree = doc.SelectSingleNode("//Tree");
            if (tree != null)
            {
                string act = At(tree, "activeSpec"); int idx = 1; int.TryParse(act, out idx);
                XmlNodeList specs = tree.SelectNodes("Spec");
                XmlNode spec = specs.Count >= idx && idx >= 1 ? specs[idx - 1] : (specs.Count > 0 ? specs[0] : null);
                c.TreeVersion = At(spec, "treeVersion");
                foreach (string t in At(spec, "nodes").Split(',')) { int id; if (int.TryParse(t, out id)) c.Nodes.Add(id); }
            }
            string info; try { c.Items = PobFile.Read(path, out info); } catch { }
            return c;
        }
    }

    class Finding
    {
        public int Sev;            // 0 치명, 1 주의, 2 양호, 3 참고
        public string Title, Detail;
        public Finding(int sev, string title, string detail) { Sev = sev; Title = title; Detail = detail; }
        public string Mark { get { return Sev == 0 ? "[치명]" : Sev == 1 ? "[주의]" : Sev == 2 ? "[양호]" : "[참고]"; } }
    }

    static class Analyzer
    {
        // 캐릭터 레벨에서 쓸 수 있는 스킬 젬 레벨(요구 레벨 표, 대략값)
        static readonly int[] GemReq = { 0, 1, 3, 6, 10, 14, 18, 22, 26, 31, 36, 41, 46, 52, 58, 64, 66, 72, 78, 84, 90 };
        static int UsableGem(int charLevel) { int g = 1; for (int i = 1; i < GemReq.Length; i++) if (GemReq[i] <= charLevel) g = i; return g; }
        static string F0(double v) { return v.ToString("0", CultureInfo.InvariantCulture); }
        static string Pct(double v) { return (v >= 0 ? "+" : "") + (v * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%"; }

        public static List<Finding> Run(Profile p, Advisor adv, Dictionary<string, Item> items, Character c)
        {
            List<Finding> f = new List<Finding>();
            Tier low = p.Tiers[0], hi = p.Tiers[p.Tiers.Count - 1];
            Result cur = adv.Current(), rl = adv.TierResult(low), rh = adv.TierResult(hi);
            int level = c != null ? c.Level : 0;

            if (c != null)
            {
                bool asc = false; foreach (string a in p.Ascends) if (c.Ascend.IndexOf(a, StringComparison.OrdinalIgnoreCase) >= 0) asc = true;
                if (!asc) f.Add(new Finding(1, "이 파일의 캐릭터는 " + c.ClassName + (c.Ascend.Length > 0 ? " / " + c.Ascend : "") + " 입니다",
                    "기준 빌드(" + p.Name + ")와 전직이 다릅니다. PoB에서 지금 키우는 캐릭터를 가져와 저장했는지 확인하세요. 아래 방어 판정은 그대로 유효하지만 화력·젬·트리 판정은 맞지 않을 수 있습니다."));

                // ---- 방어
                string[] rk = { "FireResist", "ColdResist", "LightningResist" }; string[] rn = { "화염", "냉기", "번개" };
                if (c.Has("FireResist"))
                {
                    List<string> bad = new List<string>(); double miss = 0; StringBuilder all = new StringBuilder();
                    for (int i = 0; i < 3; i++) { double v = c.St(rk[i]); all.Append(rn[i] + " " + F0(v) + "%  "); if (v < 75) { bad.Add(rn[i] + " " + F0(v) + "% (" + F0(75 - v) + "%p 부족)"); miss += 75 - v; } }
                    if (bad.Count > 0) f.Add(new Finding(miss >= 30 ? 0 : 1, "원소 저항이 75%에 못 미칩니다: " + string.Join(", ", bad.ToArray()),
                        "맵에서는 원소 저항 75%가 기본 전제입니다. 저항이 50%면 75%일 때보다 원소 피해를 2배로 받습니다. 합계 " + F0(miss) + "%p 를 반지·허리띠·장화·갑옷 접미어나 룬으로 먼저 채우세요. 이 프로그램의 거래 검색은 부족한 저항만큼을 조건에 넣습니다."));
                    else f.Add(new Finding(2, "원소 저항 양호", all.ToString().Trim()));
                    double ch = c.St("ChaosResist");
                    if (ch < 0) f.Add(new Finding(1, "카오스 저항 " + F0(ch) + "%", "음수면 카오스 피해를 더 받습니다. 1단계 맵에서 급한 문제는 아니지만 0% 이상이 좋습니다."));
                }
                if (c.Has("Life"))
                {
                    double life = c.St("Life"), es = c.St("EnergyShield"), pool = life + es;
                    double crit = level * 22, warn = level * 30;
                    string d = "생명력 " + F0(life) + " + 에너지 보호막 " + F0(es) + " = " + F0(pool) + " (레벨 " + level + "). ";
                    if (pool < crit) f.Add(new Finding(0, "생명력 총량이 너무 낮습니다: " + F0(pool), d + "이 레벨에서 " + F0(warn) + " 안팎이 무난한 선이고 " + F0(crit) + " 밑이면 맵 몬스터의 한두 방에 죽습니다(내 경험칙 기준선: 레벨×22, 레벨×30). 갑옷·투구·허리띠·장화·목걸이·반지에 생명력 최대치 접두어를 채우세요."));
                    else if (pool < warn) f.Add(new Finding(1, "생명력 총량이 다소 낮습니다: " + F0(pool), d + "무난한 선은 " + F0(warn) + " 안팎입니다(경험칙: 레벨×30)."));
                    else f.Add(new Finding(2, "생명력 총량 양호: " + F0(pool), d));
                    if (c.Has("PhysicalMaximumHitTaken"))
                        f.Add(new Finding(3, "한 방에 버티는 최대 피해 (PoB 계산)", "물리 " + F0(c.St("PhysicalMaximumHitTaken")) + ", 화염 " + F0(c.St("FireMaximumHitTaken")) + ", 냉기 " + F0(c.St("ColdMaximumHitTaken")) + ", 번개 " + F0(c.St("LightningMaximumHitTaken")) + ", 카오스 " + F0(c.St("ChaosMaximumHitTaken"))
                            + ". 회피 확률 " + F0(c.St("EvadeChance")) + "%, 튕겨내기 " + F0(c.St("DeflectChance")) + "%, 방어도 " + F0(c.St("Armour")) + ", 회피 " + F0(c.St("Evasion")) + "."));
                }
                if (c.Has("HitChance") && c.St("HitChance") > 0 && c.St("HitChance") < 90)
                    f.Add(new Finding(1, "명중 확률 " + F0(c.St("HitChance")) + "%", "공격이 빗나가는 만큼 화력이 그대로 깎입니다. 정확도 옵션(장갑·투구·반지)이나 민첩으로 90% 이상을 맞추세요."));

                // ---- 젬
                int usable = UsableGem(level); bool anyMain = false;
                // PoB 캐릭터 가져오기가 스킬을 일부만 넣는 경우가 있다. 액티브 젬이 3개 미만이면 "없음"으로 단정하지 않는다.
                int actives = 0; foreach (SkillGroup sg0 in c.Skills) foreach (GemInfo gi0 in sg0.Gems) if (!gi0.Support) actives++;
                bool sparse = actives < 3;
                if (sparse) f.Add(new Finding(1, "스킬 젬 정보가 불완전합니다 (액티브 젬 " + actives + "개만 읽힘)", "PoB 가져오기가 스킬을 빠뜨렸을 수 있어 아래 젬 판정은 '확인 불가'로 표시합니다. PoB의 Skills 탭에 실제 스킬이 다 들어 있는지 확인하거나, 게임에서 직접 대조하세요."));
                foreach (GemDef g in p.Gems)
                {
                    GemInfo found = null; SkillGroup grp = null;
                    foreach (SkillGroup sg in c.Skills) foreach (GemInfo gi in sg.Gems) if (string.Equals(gi.Name, g.En, StringComparison.OrdinalIgnoreCase) && (found == null || gi.Level > found.Level)) { found = gi; grp = sg; }
                    if (found == null)
                    {
                        if (sparse) f.Add(new Finding(3, g.Ko + ": 확인 불가 (가져오기 누락 가능)", g.Role + ". 파일의 스킬 목록에 없지만 가져오기가 빠뜨렸을 수 있습니다. 게임에서 이 젬을 쓰고 있는지 확인하세요."));
                        else f.Add(new Finding(g.Need >= 2 ? 0 : 1, g.Ko + " 젬이 없습니다", g.Role + ". 가이드 구성의 일부인데 이 캐릭터의 스킬 목록에 없습니다."));
                        continue;
                    }
                    if (g.Need >= 2 && g.Supports.Count > 0) anyMain = true;
                    if (!found.Support && g.Supports.Count > 0)
                    {
                        if (found.Level + 3 <= usable) f.Add(new Finding(1, g.Ko + " 젬 레벨이 낮습니다: " + found.Level + "레벨", "레벨 " + level + " 캐릭터는 " + usable + "레벨 젬까지 쓸 수 있습니다(요구 레벨 표 대략값). 미가공 스킬 젬으로 올리면 스킬 기본 피해가 레벨당 5% 안팎씩 오릅니다."));
                        List<string> have = new List<string>(), miss = new List<string>(); int sup = 0;
                        foreach (GemInfo gi in grp.Gems) if (gi != found && gi.Support) { sup++; have.Add(gi.Name); }
                        foreach (GemName s in g.Supports) { bool ok = false; foreach (string h in have) if (string.Equals(h, s.En, StringComparison.OrdinalIgnoreCase) || h.StartsWith(s.En.Replace(" II", "").Replace(" III", ""), StringComparison.OrdinalIgnoreCase)) ok = true; if (!ok) miss.Add(s.Ko); }
                        if (miss.Count > 0) f.Add(new Finding(sup < 3 ? 1 : 3, g.Ko + ": 가이드 보조 젬 중 " + miss.Count + "개가 다릅니다", "빠진 것: " + string.Join(", ", miss.ToArray()) + ". 지금 끼운 보조 젬 " + sup + "개: " + (have.Count > 0 ? string.Join(", ", have.ToArray()) : "없음") + "."));
                        else f.Add(new Finding(2, g.Ko + " " + found.Level + "레벨, 보조 젬 가이드와 같음", ""));
                    }
                    else f.Add(new Finding(2, g.Ko + " 있음" + (found.Level > 0 ? " (" + found.Level + "레벨)" : ""), g.Role));
                }
                if (!anyMain && c.Skills.Count > 0)
                {
                    StringBuilder sb = new StringBuilder();
                    foreach (SkillGroup sg in c.Skills) foreach (GemInfo gi in sg.Gems) if (!gi.Support) sb.Append(gi.Name + " " + gi.Level + ", ");
                    f.Add(new Finding(3, "이 캐릭터의 스킬 젬", sb.ToString().TrimEnd(',', ' ')));
                }

                // ---- 트리
                if (c.Nodes.Count > 0 && p.TreeNodes.Count > 0)
                {
                    int on = 0; foreach (int n in p.TreeNodes) if (c.Nodes.Contains(n)) on++;
                    int off = c.Nodes.Count - on;
                    string d = "찍은 노드 " + c.Nodes.Count + "개(시작·전직 노드 포함) 중 가이드 경로와 겹치는 것 " + on + "개, 가이드 밖 " + off + "개. 가이드 경로는 " + p.TreeNodes.Count + "개입니다.";
                    if (on < p.TreeNodes.Count * 0.5 && asc) f.Add(new Finding(1, "패시브가 가이드 경로와 절반 넘게 다릅니다", d + " 이 프로그램의 화력 %는 가이드 트리를 전제로 하므로 실제와 차이가 날 수 있습니다."));
                    else f.Add(new Finding(3, "패시브 트리", d));
                }
                if (c.Has("Spirit")) f.Add(new Finding(3, "정신력 " + F0(c.St("Spirit")) + " (남은 " + F0(c.St("SpiritUnreserved")) + ")", "가이드 버프 순서: 전쟁 깃발 30 → 소모 30 → 음울한 협상 60 → 원소 융합 60 (합 180). PoB Config의 퀘스트 보상이 체크되지 않았으면 이 값은 실제보다 낮게 나옵니다."));
            }
            else
            {
                f.Add(new Finding(3, "장비만으로 분석했습니다", "레벨·실제 저항·생명력·젬·트리는 Path of Building 저장 파일이 있어야 판정할 수 있습니다. PoB에서 Import/Export Build → 캐릭터 가져오기 → Ctrl+S 로 저장한 뒤 'PoB에서 장비 불러오기'를 누르세요."));
                if (items.Count >= 8)
                {
                    if (cur.Res < 225) f.Add(new Finding(0, "장비의 원소 저항 합이 " + F0(cur.Res) + "% 입니다", "세 저항을 각각 75%로 만들려면 장비에서 최소 225%(맵 진입 후 저항 감소가 있으면 그만큼 더)가 필요합니다. 가이드 기준은 405%입니다."));
                    else if (cur.Res < low.Res) f.Add(new Finding(1, "장비의 원소 저항 합 " + F0(cur.Res) + "% (가이드 기준 " + F0(low.Res) + "%)", "종류별 분배는 장비만으로는 알 수 없습니다. 게임 캐릭터 창에서 세 저항이 모두 75%인지 확인하세요."));
                    if (cur.Life < low.Life * 0.6) f.Add(new Finding(1, "장비의 생명력 합 " + F0(cur.Life) + " (저예산 목표 " + F0(low.Life) + ")", "생명력 최대치 접두어가 없는 부위를 먼저 바꾸세요."));
                }
            }

            // ---- 무기와 장비 화력 (모델)
            foreach (string slot in new string[] { "weapon1", "weapon2" })
            {
                Item it; Piece tg;
                if (!low.Slots.TryGetValue(slot, out tg) || tg.W == null) continue;
                double tdps = tg.W.PDps + tg.W.EDps;
                if (!items.TryGetValue(slot, out it) || it.W == null) { f.Add(new Finding(1, Profile.SlotName(slot) + " 정보가 없습니다", "쌍단검 빌드는 단검 두 자루가 화력의 대부분입니다.")); continue; }
                double dps = it.W.PDps + it.W.EDps, r = dps / tdps;
                string d = it.Title + ": 물리 DPS " + F0(it.W.PDps) + " + 원소 DPS " + F0(it.W.EDps) + " = " + F0(dps) + ", 치명타 " + it.W.Crit.ToString("0.#", CultureInfo.InvariantCulture) + "%. 저예산 목표 단검은 DPS " + F0(tdps) + ", 치명타 " + tg.W.Crit.ToString("0.#", CultureInfo.InvariantCulture) + "%.";
                if (r < 0.5) f.Add(new Finding(0, Profile.SlotName(slot) + " 피해가 저예산 목표의 " + F0(r * 100) + "% 입니다", d + " 무기 피해는 모든 공격에 그대로 곱해지므로 가장 먼저 바꿀 부위입니다."));
                else if (r < 0.85) f.Add(new Finding(1, Profile.SlotName(slot) + " 피해가 저예산 목표의 " + F0(r * 100) + "% 입니다", d));
                else f.Add(new Finding(2, Profile.SlotName(slot) + " 피해 양호 (저예산 목표의 " + F0(r * 100) + "%)", d));
            }
            if (items.Count > 0)
            {
                double m = cur.Map / rl.Map, b = cur.Boss / rl.Boss;
                string d = "가이드 트리·젬을 전제로 장비만 비교한 값입니다. 저예산 목표 구성 = 100% 일 때 맵 " + F0(m * 100) + "%, 보스 " + F0(b * 100) + "% (고예산 목표 대비 맵 " + F0(cur.Map / rh.Map * 100) + "%, 보스 " + F0(cur.Boss / rh.Boss * 100) + "%).";
                f.Add(new Finding(m < 0.4 ? 0 : m < 0.75 ? 1 : 2, "장비 화력: 저예산 목표의 맵 " + F0(m * 100) + "% · 보스 " + F0(b * 100) + "%", d));
                List<SlotAdvice> pr = adv.Priorities(low); StringBuilder sb = new StringBuilder(); int n = 0;
                foreach (SlotAdvice a in pr) { if (a.Gain < 0.03 || n >= 4) break; sb.Append((n + 1) + ") " + Profile.SlotName(a.Slot) + " " + Pct(a.Gain) + "  "); n++; }
                if (n > 0) f.Add(new Finding(3, "저예산 목표로 바꿀 때 화력이 크게 오르는 부위", sb.ToString().Trim() + "  — 왼쪽 표에서 부위를 골라 '거래소 검색 열기'를 누르세요."));
                if (items.Count < 10) f.Add(new Finding(3, "읽은 장비 " + items.Count + "/10", "비어 있는 부위는 맨몸으로 계산했습니다."));
            }
            f.Sort(delegate(Finding a, Finding b) { return a.Sev.CompareTo(b.Sev); });
            return f;
        }

        // 다른 사람(또는 Claude)에게 그대로 붙여 줄 수 있는 전체 보고서
        public static string Report(Profile p, Advisor adv, Dictionary<string, Item> items, Character c, List<Finding> fs)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("=== PoE2 장비 도우미 캐릭터 분석 (v" + Program.Version + ", 기준 " + p.Name + " " + p.Version + ") ===");
            sb.AppendLine("만든 시각: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            if (c != null) sb.AppendLine("캐릭터: " + c.ClassName + " / " + c.Ascend + ", 레벨 " + c.Level + ", 리그 " + c.League + ", 트리 " + c.TreeVersion + ", PoB 저장 " + c.Saved.ToString("yyyy-MM-dd HH:mm"));
            sb.AppendLine(); sb.AppendLine("[진단]");
            foreach (Finding x in fs) { sb.AppendLine(x.Mark + " " + x.Title); if (x.Detail.Length > 0) sb.AppendLine("    " + x.Detail); }
            Result cur = adv.Current();
            sb.AppendLine(); sb.AppendLine("[장비 합계] 생명력 " + F0(cur.Life) + ", 원소 저항 합 " + F0(cur.Res) + "%, 카오스 저항 " + F0(cur.Chaos) + "%");
            sb.AppendLine(); sb.AppendLine("[장비]");
            foreach (string slot in Profile.SlotOrder)
            {
                Item it; if (!items.TryGetValue(slot, out it)) { sb.AppendLine(Profile.SlotName(slot) + ": (없음)"); continue; }
                sb.AppendLine(Profile.SlotName(slot) + ": " + it.Title + " [" + it.Rarity + ", 아이템 레벨 " + it.ItemLevel + "]");
                if (it.W != null) sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "    물리 {0:0.#}-{1:0.#}, 원소 평균 {2:0.#}, 초당 공격 {3:0.##}, 치명타 {4:0.##}%, 물리 DPS {5:0}, 원소 DPS {6:0}", it.W.PMin, it.W.PMax, it.W.Ele, it.W.Aps, it.W.Crit, it.W.PDps, it.W.EDps));
                foreach (ModLine m in it.Lines) sb.AppendLine("    " + m.Text);
            }
            if (c != null)
            {
                sb.AppendLine(); sb.AppendLine("[스킬]");
                foreach (SkillGroup g in c.Skills)
                {
                    List<string> l = new List<string>(); foreach (GemInfo gi in g.Gems) l.Add(gi.Name + (gi.Support ? "" : " " + gi.Level) + (gi.Enabled ? "" : "(꺼짐)"));
                    sb.AppendLine("- " + string.Join(" + ", l.ToArray()));
                }
                sb.AppendLine(); sb.AppendLine("[PoB 계산 수치]");
                foreach (string k in new string[] { "Life", "EnergyShield", "Mana", "Spirit", "SpiritUnreserved", "FireResist", "ColdResist", "LightningResist", "ChaosResist", "Armour", "Evasion", "EvadeChance", "DeflectChance", "PhysicalDamageReduction", "TotalEHP",
                    "PhysicalMaximumHitTaken", "FireMaximumHitTaken", "ColdMaximumHitTaken", "LightningMaximumHitTaken", "ChaosMaximumHitTaken", "Str", "Dex", "Int", "HitChance", "CritChance", "CritMultiplier", "Speed", "TotalDPS", "CombinedDPS", "Darkness", "EffectiveMovementSpeedMod" })
                    if (c.Has(k)) sb.AppendLine(k + " = " + c.St(k).ToString("0.##", CultureInfo.InvariantCulture));
                sb.AppendLine(); sb.Append("[패시브 노드 " + c.Nodes.Count + "개] ");
                List<int> ns = new List<int>(c.Nodes); ns.Sort(); List<string> ss = new List<string>(); foreach (int n in ns) ss.Add(n.ToString());
                sb.AppendLine(string.Join(",", ss.ToArray()));
            }
            return sb.ToString();
        }
    }
}
