// 화면. 일반 창 프로그램이고 게임에는 아무 입력도 보내지 않는다.
// 읽는 것: 사용자가 Ctrl+C 로 복사한 아이템 글(클립보드), Path of Building 저장 파일. 접속: 공식 거래 사이트(버튼을 누를 때), GitHub(업데이트 확인).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace GearAdvisor
{
    // 아이템을 복사했을 때 마우스 근처에 잠깐 뜨는 결과 창. 포커스를 가져가지 않고 입력도 받지 않는다.
    class Toast : Form
    {
        static Toast cur;
        readonly string title, body; readonly bool good; readonly System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { CreateParams cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x00000008 | 0x00000080 | 0x00000020; return cp; } }   // NOACTIVATE, TOPMOST, TOOLWINDOW, TRANSPARENT(클릭 통과)
        Toast(string title, string body, bool good)
        {
            this.title = title; this.body = body; this.good = good;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; BackColor = Color.FromArgb(24, 26, 30); Opacity = 0.94;
            Font = new Font("Malgun Gothic", 10.5f);
            using (Graphics g = CreateGraphics())
            {
                SizeF a = g.MeasureString(title, new Font(Font, FontStyle.Bold)), b = g.MeasureString(body, Font);
                ClientSize = new Size((int)Math.Max(a.Width, b.Width) + 28, (int)(a.Height + b.Height) + 26);
            }
            Point c = Cursor.Position; Rectangle wa = Screen.FromPoint(c).WorkingArea;
            int x = c.X + 24, y = c.Y - Height - 16;
            if (x + Width > wa.Right) x = c.X - Width - 24; if (y < wa.Top) y = c.Y + 24;
            Location = new Point(Math.Max(wa.Left, x), Math.Max(wa.Top, y));
            t.Interval = 6000; t.Tick += delegate { t.Stop(); Close(); }; t.Start();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (Pen p = new Pen(good ? Color.FromArgb(70, 200, 120) : Color.FromArgb(220, 90, 80), 2)) g.DrawRectangle(p, 1, 1, Width - 3, Height - 3);
            using (Font fb = new Font(Font, FontStyle.Bold))
            {
                g.DrawString(title, fb, Brushes.Gainsboro, 14, 10);
                using (Brush br = new SolidBrush(good ? Color.FromArgb(120, 230, 160) : Color.FromArgb(240, 140, 130))) g.DrawString(body, Font, br, 14, 12 + g.MeasureString(title, fb).Height);
            }
        }
        public static void Show(string title, string body, bool good)
        {
            try { if (cur != null && !cur.IsDisposed) cur.Close(); cur = new Toast(title, body, good); cur.Show(); } catch { }
        }
    }

    class MainForm : Form
    {
        [DllImport("user32.dll")] static extern bool AddClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
        const int WM_CLIPBOARDUPDATE = 0x031D;

        Settings cfg; Profile prof; Advisor adv; TradeClient trade = new TradeClient();
        Dictionary<string, Item> items = new Dictionary<string, Item>();
        string selSlot = "weapon1"; Item clipItem; SearchResult lastSearch; string lastSearchSlot; int fetched;
        List<Listing> listings = new List<Listing>();
        DateTime pobStamp = DateTime.MinValue; string pobFile = "";
        bool loading = true, filling, forceToast;

        ComboBox cbBuild, cbTier, cbGain; Button btnPob, btnPobPick; CheckBox chkPob;
        Label lblSummary, lblDef, lblStatus;
        ListView lvSlots, lvList; TabControl tabs; TabPage tSlot, tClip, tAna; RichTextBox rtSlot, rtClip, rtHelp, rtAna; TextBox tbListing;
        Character chr; List<Finding> findings = new List<Finding>();
        NumericUpDown nuEx, nuChaos, nuDiv, nuRateDiv, nuRateChaos, nuLvl; ComboBox cbBudMode; CheckBox chkThrifty; bool lvlTouched, lvlSetting; Button btnBud, btnBudOpen; Label lblBud; ListView lvBud; TextBox tbBud; TabPage tBud; bool[] budCancel; bool budRunning;
        FlowLayoutPanel pnClipBtns; Button btnOpen, btnOpenW, btnFetch, btnMore, btnClear, btnRestart;
        StatusStrip status; ToolStripStatusLabel stUpdate, stVer;
        System.Windows.Forms.Timer timer;
        static readonly double[] Gains = { 0.03, 0.05, 0.10, 0.20 };
        Font fBold;
        readonly bool isWindows = Environment.OSVersion.Platform == PlatformID.Win32NT;

        public MainForm(string[] args)
        {
            Db.Load();
            cfg = Settings.Load();
            prof = Profile.Load(Db.Resource("assassin.json"));
            adv = new Advisor(prof);
            Text = Program.AppName + " v" + Program.Version;
            Font = new Font("Malgun Gothic", 9f);
            fBold = new Font(Font, FontStyle.Bold);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(Math.Max(900, cfg.W), Math.Max(560, cfg.H));
            MinimumSize = new Size(900, 560);
            if (cfg.X >= 0 && cfg.Y >= 0) { StartPosition = FormStartPosition.Manual; Location = new Point(cfg.X, cfg.Y); }
            else StartPosition = FormStartPosition.CenterScreen;
            Build();
            foreach (KeyValuePair<string, SavedItem> kv in cfg.Gear)
            {
                try { Item it = Item.Reparse(kv.Value.Format, kv.Value.Raw); it.Finish(prof); items[kv.Key] = it; } catch { }
            }
            trade.Host = cfg.Host; trade.League = cfg.League;
            if (cfg.PobLast.Length > 0 && File.Exists(cfg.PobLast)) { try { chr = Character.Read(cfg.PobLast); pobFile = cfg.PobLast; pobStamp = File.GetLastWriteTimeUtc(cfg.PobLast); } catch { } }
            loading = false;
            Recalc();
            Shown += delegate
            {
                foreach (string a in args)
                {
                    if (a == "--toast") forceToast = true;
                    if (a.StartsWith("--clip=")) { try { HandleClip(File.ReadAllText(a.Substring(7), Encoding.UTF8)); } catch (Exception ex) { Console.Error.WriteLine(ex); } }
                    if (a.StartsWith("--pob=")) ImportPob(a.Substring(6), true);
                    if (a.StartsWith("--tab=")) tabs.SelectedIndex = int.Parse(a.Substring(6));
                if (a.StartsWith("--export=")) File.WriteAllText(a.Substring(9), Analyzer.Report(prof, adv, items, chr, findings), new UTF8Encoding(false));
                    if (a.StartsWith("--slot=")) { selSlot = a.Substring(7); Recalc(); }
                }
            };
            Updater.CleanOld();
            if (cfg.AutoUpdate) CheckUpdate();
            timer = new System.Windows.Forms.Timer(); timer.Interval = 4000; timer.Tick += delegate { PollPob(); }; timer.Start();
        }

        string Repo { get { return cfg.Repo.Length > 0 ? cfg.Repo : Updater.DefaultRepo; } }

        // ---------- 화면 구성
        void Build()
        {
            Panel top = new Panel(); top.Dock = DockStyle.Top; top.Height = 130; top.Padding = new Padding(8, 6, 8, 0);
            FlowLayoutPanel row = new FlowLayoutPanel(); row.Dock = DockStyle.Top; row.Height = 66; row.WrapContents = true;
            row.Controls.Add(Lbl("빌드"));
            cbBuild = Combo(260); cbBuild.Items.Add(prof.Name); cbBuild.SelectedIndex = 0; row.Controls.Add(cbBuild);
            row.Controls.Add(Lbl("목표 장비"));
            cbTier = Combo(90); foreach (Tier t in prof.Tiers) cbTier.Items.Add(t.Name);
            cbTier.SelectedIndex = Math.Max(0, Math.Min(prof.Tiers.Count - 1, cfg.Tier)); cbTier.SelectedIndexChanged += delegate { if (!loading) { cfg.Tier = cbTier.SelectedIndex; Recalc(); } };
            row.Controls.Add(cbTier);
            row.Controls.Add(Lbl("검색할 최소 향상"));
            cbGain = Combo(70); foreach (double g in Gains) cbGain.Items.Add("+" + (g * 100).ToString("0") + "%");
            cbGain.SelectedIndex = Math.Max(0, Math.Min(Gains.Length - 1, cfg.GainIdx)); cbGain.SelectedIndexChanged += delegate { if (!loading) { cfg.GainIdx = cbGain.SelectedIndex; ShowSlot(); } };
            row.Controls.Add(cbGain);
            btnPob = Btn("PoB에서 장비 불러오기", delegate { ImportPob(null, true); }); row.Controls.Add(btnPob);
            btnPobPick = Btn("파일 고르기", delegate { PickPob(); }); row.Controls.Add(btnPobPick);
            chkPob = new CheckBox(); chkPob.Text = "PoB 저장 시 자동 반영"; chkPob.AutoSize = true; chkPob.Checked = cfg.PobAuto; chkPob.Margin = new Padding(6, 7, 3, 3);
            chkPob.CheckedChanged += delegate { cfg.PobAuto = chkPob.Checked; }; row.Controls.Add(chkPob);
            ComboBox cbLang = Combo(78); cbLang.Items.Add("원문"); cbLang.Items.Add("한글"); cbLang.Items.Add("English"); cbLang.SelectedIndex = Math.Max(0, Math.Min(2, cfg.Lang)); Db.Lang = cbLang.SelectedIndex;
            cbLang.SelectedIndexChanged += delegate { Db.Lang = cbLang.SelectedIndex; cfg.Lang = Db.Lang; if (!loading) { cfg.Save(); Recalc(); ShowListings(); if (lvBud != null) foreach (ListViewItem li in lvBud.Items) { Cand c = li.Tag as Cand; if (c != null) li.SubItems[8].Text = c.L.It.Title; } } };
            row.Controls.Add(Lbl("아이템 표시")); row.Controls.Add(cbLang);
            CheckBox chkToast = new CheckBox(); chkToast.Text = "복사하면 화면에 결과 띄우기"; chkToast.AutoSize = true; chkToast.Checked = cfg.Toast; chkToast.Margin = new Padding(6, 7, 3, 3);
            chkToast.CheckedChanged += delegate { cfg.Toast = chkToast.Checked; }; row.Controls.Add(chkToast);

            lblSummary = new Label(); lblSummary.Dock = DockStyle.Top; lblSummary.Height = 22; lblSummary.Font = fBold; lblSummary.TextAlign = ContentAlignment.MiddleLeft;
            lblDef = new Label(); lblDef.Dock = DockStyle.Top; lblDef.Height = 20; lblDef.TextAlign = ContentAlignment.MiddleLeft;
            lblStatus = new Label(); lblStatus.Dock = DockStyle.Top; lblStatus.Height = 18; lblStatus.ForeColor = Color.DimGray; lblStatus.TextAlign = ContentAlignment.MiddleLeft;
            top.Controls.Add(lblStatus); top.Controls.Add(lblDef); top.Controls.Add(lblSummary); top.Controls.Add(row);

            SplitContainer split = new SplitContainer(); split.Dock = DockStyle.Fill; split.FixedPanel = FixedPanel.Panel1;
            Load += delegate { try { split.Panel1MinSize = 300; split.SplitterDistance = 452; } catch { } };
            lvSlots = new ListView(); lvSlots.Dock = DockStyle.Fill; lvSlots.View = View.Details; lvSlots.FullRowSelect = true; lvSlots.HideSelection = false; lvSlots.MultiSelect = false; lvSlots.GridLines = true;
            lvSlots.Columns.Add("순위", 40); lvSlots.Columns.Add("부위", 58); lvSlots.Columns.Add("지금 장비", 150); lvSlots.Columns.Add("목표로 바꾸면", 92); lvSlots.Columns.Add("생명력", 52); lvSlots.Columns.Add("저항", 48);
            lvSlots.SelectedIndexChanged += delegate
            {
                if (filling || lvSlots.SelectedItems.Count == 0) return;
                string s = (string)lvSlots.SelectedItems[0].Tag;
                if (s != selSlot) { selSlot = s; listings.Clear(); lastSearch = null; ShowSlot(); }
                tabs.SelectedTab = tSlot;
            };
            split.Panel1.Controls.Add(lvSlots);

            tabs = new TabControl(); tabs.Dock = DockStyle.Fill;
            TabPage t1 = new TabPage("부위 상세와 거래"), t2 = new TabPage("복사한 아이템"), t3 = new TabPage("사용법과 가정"), t4 = new TabPage("캐릭터 분석");
            tSlot = t1; tClip = t2; tAna = t4;
            // 부위 상세
            rtSlot = Rich(); rtSlot.Dock = DockStyle.Fill;
            FlowLayoutPanel bar = new FlowLayoutPanel(); bar.Dock = DockStyle.Bottom; bar.Height = 34;
            btnOpen = Btn("거래소 검색 열기", delegate { OpenTrade(false); }); bar.Controls.Add(btnOpen);
            btnOpenW = Btn("정밀 검색 열기 (사이트 로그인 필요)", delegate { OpenTrade(true); }); bar.Controls.Add(btnOpenW);
            btnFetch = Btn("매물 불러와 평가", delegate { FetchListings(false); }); bar.Controls.Add(btnFetch);
            btnMore = Btn("다음 10개", delegate { FetchListings(true); }); btnMore.Enabled = false; bar.Controls.Add(btnMore);
            btnClear = Btn("이 부위 비우기", delegate { if (items.Remove(selSlot)) { SaveGear(); Recalc(); } }); bar.Controls.Add(btnClear);
            lvList = new ListView(); lvList.Dock = DockStyle.Bottom; lvList.Height = 170; lvList.View = View.Details; lvList.FullRowSelect = true; lvList.HideSelection = false; lvList.MultiSelect = false; lvList.GridLines = true;
            lvList.Columns.Add("향상", 62); lvList.Columns.Add("맵", 56); lvList.Columns.Add("보스", 56); lvList.Columns.Add("생명력", 52); lvList.Columns.Add("저항", 46); lvList.Columns.Add("가격", 88); lvList.Columns.Add("아이템", 190); lvList.Columns.Add("판매자", 110);
            lvList.SelectedIndexChanged += delegate { ShowListing(); };
            tbListing = new TextBox(); tbListing.Dock = DockStyle.Bottom; tbListing.Multiline = true; tbListing.ReadOnly = true; tbListing.Height = 96; tbListing.ScrollBars = ScrollBars.Vertical; tbListing.BackColor = SystemColors.Window;
            t1.Controls.Add(rtSlot); t1.Controls.Add(bar); t1.Controls.Add(lvList); t1.Controls.Add(tbListing);
            // 복사한 아이템
            rtClip = Rich(); rtClip.Dock = DockStyle.Fill;
            pnClipBtns = new FlowLayoutPanel(); pnClipBtns.Dock = DockStyle.Bottom; pnClipBtns.Height = 36;
            t2.Controls.Add(rtClip); t2.Controls.Add(pnClipBtns);
            rtClip.Text = "게임에서 아이템에 마우스를 올리고 Ctrl+C 를 누르면 여기에 평가가 나옵니다.\n\n처음에는 지금 끼고 있는 장비 10개를 하나씩 Ctrl+C 하세요. 비어 있는 부위에 자동으로 저장됩니다.\n그다음부터는 창고나 거래 창의 아이템을 Ctrl+C 하면 지금 장비와 비교해 줍니다.";
            // 안내
            rtHelp = Rich(); rtHelp.Dock = DockStyle.Fill; rtHelp.Text = HelpText();
            t3.Controls.Add(rtHelp);
            rtAna = Rich(); rtAna.Dock = DockStyle.Fill;
            FlowLayoutPanel abar = new FlowLayoutPanel(); abar.Dock = DockStyle.Bottom; abar.Height = 34;
            abar.Controls.Add(Btn("PoB 파일 다시 읽고 분석", delegate { ImportPob(null, true); tabs.SelectedTab = tAna; }));
            abar.Controls.Add(Btn("분석 내보내기 (복사 + 파일 저장)", delegate { ExportAnalysis(); }));
            t4.Controls.Add(rtAna); t4.Controls.Add(abar);
            // 예산 탐색
            tBud = new TabPage("예산 탐색");
            FlowLayoutPanel bb = new FlowLayoutPanel(); bb.Dock = DockStyle.Top; bb.Height = 172; bb.WrapContents = true;
            nuEx = Num(cfg.BudEx); nuChaos = Num(cfg.BudChaos); nuDiv = Num(cfg.BudDiv);
            nuRateDiv = Num(cfg.RateDiv); nuRateDiv.DecimalPlaces = 1; nuRateDiv.Minimum = 1; nuRateChaos = Num(cfg.RateChaos); nuRateChaos.DecimalPlaces = 2; nuRateChaos.Minimum = 0.01m; nuRateChaos.Increment = 0.1m;
            nuLvl = Num(chr != null ? chr.Level : 0); nuLvl.Maximum = 100; nuLvl.Width = 52; adv.LevelCap = (int)nuLvl.Value;
            nuLvl.ValueChanged += delegate { if (!lvlSetting) lvlTouched = true; adv.LevelCap = (int)nuLvl.Value; };
            chkThrifty = new CheckBox(); chkThrifty.Text = "가성비 우선"; chkThrifty.AutoSize = true; chkThrifty.Checked = cfg.Thrifty; chkThrifty.Margin = new Padding(8, 7, 3, 3);
            cbBudMode = new ComboBox(); cbBudMode.DropDownStyle = ComboBoxStyle.DropDownList; cbBudMode.Width = 150; cbBudMode.Margin = new Padding(3, 5, 8, 3);
            cbBudMode.Items.Add("전 부위 조합");
            foreach (string[] g in Budget.Groups()) cbBudMode.Items.Add((g[0].StartsWith("weapon") ? "무기" : g[0].StartsWith("ring") ? "반지" : Profile.SlotName(g[0])) + " 하나만");
            cbBudMode.SelectedIndex = 0;
            Label l1 = Lbl("가진 화폐:  엑잘티드"); bb.Controls.Add(l1); bb.Controls.Add(nuEx); bb.Controls.Add(Lbl("카오스")); bb.Controls.Add(nuChaos); bb.Controls.Add(Lbl("디바인")); bb.Controls.Add(nuDiv); bb.SetFlowBreak(nuDiv, true);
            bb.Controls.Add(Lbl("환율:  1 디바인 =")); bb.Controls.Add(nuRateDiv); bb.Controls.Add(Lbl("엑잘티드,  1 카오스 =")); bb.Controls.Add(nuRateChaos); bb.Controls.Add(Lbl("엑잘티드 (시작할 때 poe.ninja 시세로 갱신)")); bb.SetFlowBreak(bb.Controls[bb.Controls.Count - 1], true);
            bb.Controls.Add(Lbl("대상")); bb.Controls.Add(cbBudMode); bb.Controls.Add(Lbl("요구 레벨 상한 (0 = 제한 없음)")); bb.Controls.Add(nuLvl); bb.Controls.Add(chkThrifty); bb.SetFlowBreak(chkThrifty, true);
            btnBud = Btn("이 예산으로 최고 매물 찾기", delegate { RunBudget(); }); bb.Controls.Add(btnBud);
            btnBudOpen = Btn("이 매물의 검색 열기", delegate { if (lvBud.SelectedItems.Count > 0) { Cand c = lvBud.SelectedItems[0].Tag as Cand; if (c != null && c.Url.Length > 0) try { Process.Start(c.Url); } catch { } } }); bb.Controls.Add(btnBudOpen);
            lblBud = Lbl("가진 화폐를 환율로 합친 총예산 안에서, 엑잘티드·카오스·디바인으로 매겨진 매물을 모두 찾습니다. 전 부위는 4~5분, 부위 하나는 1분 안팎 걸립니다."); bb.SetFlowBreak(btnBudOpen, true); lblBud.MaximumSize = new Size(690, 0); bb.Controls.Add(lblBud);
            lvBud = new ListView(); lvBud.Dock = DockStyle.Fill; lvBud.View = View.Details; lvBud.FullRowSelect = true; lvBud.HideSelection = false; lvBud.MultiSelect = false; lvBud.GridLines = true;
            lvBud.Columns.Add("추천", 44); lvBud.Columns.Add("부위", 62); lvBud.Columns.Add("가격", 92); lvBud.Columns.Add("맵", 58); lvBud.Columns.Add("보스", 58); lvBud.Columns.Add("생명력", 54); lvBud.Columns.Add("저항", 48); lvBud.Columns.Add("버티는 양", 70); lvBud.Columns.Add("아이템", 200); lvBud.Columns.Add("판매자", 100);
            lvBud.SelectedIndexChanged += delegate { ShowBudItem(); };
            tbBud = new TextBox(); tbBud.Dock = DockStyle.Bottom; tbBud.Multiline = true; tbBud.ReadOnly = true; tbBud.Height = 190; tbBud.ScrollBars = ScrollBars.Vertical; tbBud.BackColor = SystemColors.Window;
            tBud.Controls.Add(lvBud); tBud.Controls.Add(tbBud); tBud.Controls.Add(bb);
            tabs.TabPages.Add(t1); tabs.TabPages.Add(tBud); tabs.TabPages.Add(t4); tabs.TabPages.Add(t2); tabs.TabPages.Add(t3);
            split.Panel2.Controls.Add(tabs);

            status = new StatusStrip();
            stUpdate = new ToolStripStatusLabel(""); stUpdate.Spring = true; stUpdate.TextAlign = ContentAlignment.MiddleLeft;
            ToolStripStatusLabel stChk = new ToolStripStatusLabel("업데이트 확인"); stChk.IsLink = true; stChk.Click += delegate { CheckUpdate(); };
            ToolStripStatusLabel stRepo = new ToolStripStatusLabel("업데이트 저장소 설정"); stRepo.IsLink = true; stRepo.Click += delegate { AskRepo(); };
            stVer = new ToolStripStatusLabel("기준: " + prof.Version);
            status.Items.Add(stUpdate); status.Items.Add(stChk); status.Items.Add(stRepo); status.Items.Add(stVer);

            Controls.Add(split); Controls.Add(top); Controls.Add(status);
        }
        Label Lbl(string t) { Label l = new Label(); l.Text = t; l.AutoSize = true; l.Margin = new Padding(6, 8, 0, 0); return l; }
        ComboBox Combo(int w) { ComboBox c = new ComboBox(); c.DropDownStyle = ComboBoxStyle.DropDownList; c.Width = w; c.Margin = new Padding(3, 4, 3, 3); return c; }
        Button Btn(string t, EventHandler h) { Button b = new Button(); b.Text = t; b.AutoSize = true; b.AutoSizeMode = AutoSizeMode.GrowAndShrink; b.Padding = new Padding(4, 1, 4, 1); b.Margin = new Padding(3, 3, 3, 3); b.Click += h; return b; }
        NumericUpDown Num(double v) { NumericUpDown n = new NumericUpDown(); n.Minimum = 0; n.Maximum = 100000; n.DecimalPlaces = 0; n.Width = 70; n.Value = (decimal)Math.Max(0, Math.Min(100000, v)); n.Margin = new Padding(3, 5, 8, 3); return n; }
        RichTextBox Rich() { RichTextBox r = new RichTextBox(); r.ReadOnly = true; r.BorderStyle = BorderStyle.None; r.BackColor = SystemColors.Window; r.DetectUrls = false; return r; }

        static string Pct(double v) { return (v >= 0 ? "+" : "") + (v * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%"; }
        static string Sg(double v) { return (v >= 0 ? "+" : "") + v.ToString("0", CultureInfo.InvariantCulture); }
        Tier CurTier { get { return prof.Tiers[Math.Max(0, Math.Min(prof.Tiers.Count - 1, cbTier.SelectedIndex))]; } }
        double MinGain { get { return Gains[Math.Max(0, cbGain.SelectedIndex)]; } }

        // ---------- 계산과 표시
        void Recalc()
        {
            adv.Gear.Clear();
            foreach (KeyValuePair<string, Item> kv in items) adv.Gear[kv.Key] = Piece.Of(kv.Value);
            Tier tier = CurTier; Tier hi = prof.Tiers[prof.Tiers.Count - 1];
            Result cur = adv.Current(), top = adv.TierResult(hi), tg = adv.TierResult(tier);
            int known = items.Count;
            lblSummary.Text = string.Format(CultureInfo.InvariantCulture, "화력(고예산 목표 = 100%)   맵 {0:0}%   보스 {1:0}%      {2} 목표 구성: 맵 {3:0}% · 보스 {4:0}%",
                cur.Map / top.Map * 100, cur.Boss / top.Boss * 100, tier.Name, tg.Map / top.Map * 100, tg.Boss / top.Boss * 100);
            string d = string.Format(CultureInfo.InvariantCulture, "장비 생명력 합 {0:0} (목표 {1:0}){2}      원소 저항 합 {3:0}% (필요 {4:0}%){5}      카오스 저항 {6:0}%",
                cur.Life, tier.Life, cur.Life < tier.Life ? " 부족" : "", cur.Res, tier.Res, cur.Res < tier.Res ? " 부족" : "", cur.Chaos);
            lblDef.Text = d; lblDef.ForeColor = (cur.Res < tier.Res || cur.Life < tier.Life) && known >= 8 ? Color.Firebrick : SystemColors.ControlText;
            if (known < 10) lblStatus.Text = "읽은 장비 " + known + "/10. 비어 있는 부위는 맨몸으로 계산됩니다. 게임에서 장비에 마우스를 올리고 Ctrl+C 하거나 PoB에서 불러오세요.";
            else if (lblStatus.Text.StartsWith("읽은 장비")) lblStatus.Text = "장비 10개를 모두 읽었습니다.";

            List<SlotAdvice> pr = adv.Priorities(tier);
            filling = true; lvSlots.BeginUpdate(); lvSlots.Items.Clear(); int rank = 1;
            foreach (SlotAdvice a in pr)
            {
                Item it; items.TryGetValue(a.Slot, out it);
                ListViewItem li = new ListViewItem(new string[] { rank.ToString(), Profile.SlotName(a.Slot), it != null ? it.Title : "(없음)", Pct(a.Gain), Sg(a.DLife), Sg(a.DRes) });
                li.Tag = a.Slot;
                if (it == null) li.ForeColor = Color.Gray;
                else if (a.Gain > 0.15) li.ForeColor = Color.Firebrick;
                else if (a.Gain <= 0.005) li.ForeColor = Color.DarkGreen;
                if (a.Slot == selSlot) li.Selected = true;
                lvSlots.Items.Add(li); rank++;
            }
            lvSlots.EndUpdate(); filling = false;
            ShowSlot();
            ShowAnalysis();
        }

        void Head(RichTextBox r, string t) { r.SelectionFont = fBold; r.SelectionColor = Color.Black; r.AppendText(t + "\n"); r.SelectionFont = Font; }
        void Line(RichTextBox r, string t, Color c) { r.SelectionColor = c; r.AppendText(t + "\n"); r.SelectionColor = Color.Black; }

        void DescribeItem(RichTextBox r, Item it)
        {
            Head(r, it.Title + "   ·   " + (it.Rarity == "unique" ? "고유" : it.Rarity == "rare" ? "희귀" : it.Rarity == "magic" ? "마법" : "일반") + (it.ItemLevel > 0 ? "   ·   아이템 레벨 " + it.ItemLevel : ""));
            if (it.W != null) Line(r, string.Format(CultureInfo.InvariantCulture, "물리 {0:0.#}~{1:0.#}   원소 평균 {2:0.#}   초당 공격 {3:0.##}   치명타 {4:0.##}%   →   물리 DPS {5:0}, 원소 DPS {6:0}", it.W.PMin, it.W.PMax, it.W.Ele, it.W.Aps, it.W.Crit, it.W.PDps, it.W.EDps), Color.Black);
            foreach (ModLine m in it.Lines)
            {
                if (m.Counted) Line(r, "  ●  " + Db.Show(m.Text), Color.FromArgb(0, 90, 160));
                else if (m.E != null && (m.E.Local || m.E.Key == "_local") && it.IsWeapon) Line(r, "  ○  " + Db.Show(m.Text) + "   (무기 수치에 이미 반영)", Color.Gray);
                else if (m.E != null && it.UniqueKnown && !m.E.Key.StartsWith("_")) Line(r, "  ○  " + Db.Show(m.Text) + "   (고유 가정값으로 대체)", Color.Gray);
                else if (m.E != null) Line(r, "  ○  " + Db.Show(m.Text) + "   (화력 계산 밖)", Color.Gray);
                else Line(r, "  ?  " + Db.Show(m.Text) + "   (계산에 넣지 못한 줄)", Color.Peru);
            }
            if (it.IsUnique && it.UniqueKnown) Line(r, "  고유 효과 가정: " + (string.IsNullOrEmpty(it.UniqueNote) ? "아이템 옵션 중간값" : it.UniqueNote), Color.FromArgb(0, 90, 160));
            else if (it.IsUnique) Line(r, "  이 고유 아이템의 특수 효과는 모델 표에 없어 일반 옵션만 계산했습니다. 실제보다 낮게 나올 수 있습니다.", Color.Firebrick);
        }

        void ShowSlot()
        {
            if (loading) return;
            Tier tier = CurTier;
            RichTextBox r = rtSlot; r.Clear();
            Item it; items.TryGetValue(selSlot, out it);
            Head(r, "[" + Profile.SlotName(selSlot) + "]");
            if (it == null) Line(r, "아직 읽은 장비가 없습니다. 게임에서 이 부위 장비에 마우스를 올리고 Ctrl+C 를 누르세요.", Color.Gray);
            else
            {
                DescribeItem(r, it);
                SlotAdvice off = adv.Compare(selSlot, null);
                Line(r, "이 장비를 빼면: 맵 " + Pct(off.GainMap) + ", 보스 " + Pct(off.GainBoss), Color.Black);
            }
            r.AppendText("\n");
            Piece tg;
            if (tier.Slots.TryGetValue(selSlot, out tg))
            {
                SlotAdvice a = adv.Compare(selSlot, tg);
                Head(r, tier.Name + " 목표: " + tg.Desc);
                Line(r, "목표로 바꾸면 종합 " + Pct(a.Gain) + " (맵 " + Pct(a.GainMap) + ", 보스 " + Pct(a.GainBoss) + "), 생명력 " + Sg(a.DLife) + ", 원소 저항 " + Sg(a.DRes) + "%", a.Gain > 0.005 ? Color.Firebrick : Color.DarkGreen);
                r.AppendText("\n");
            }
            bool weapon = selSlot.StartsWith("weapon");
            Head(r, "이 부위에서 옵션의 값어치 (지금 장비 상태 기준, 종합 점수)");
            if (weapon && it != null && it.W != null)
            {
                Piece p = Piece.Of(it);
                Func<Action<Weapon>, double> g = delegate(Action<Weapon> f) { Piece q = new Piece(); q.Map = p.Map; q.Boss = p.Boss; q.W = it.W.Clone(); f(q.W); return adv.Compare(selSlot, q).Gain; };
                Line(r, "  물리 피해 10% ↑  →  " + Pct(g(delegate(Weapon w) { w.PMin *= 1.1; w.PMax *= 1.1; })), Color.Black);
                Line(r, "  원소 피해 평균 +20  →  " + Pct(g(delegate(Weapon w) { w.Ele += 20; })), Color.Black);
                Line(r, "  초당 공격 횟수 5% ↑  →  " + Pct(g(delegate(Weapon w) { w.Aps *= 1.05; })), Color.Black);
                Line(r, "  치명타 명중 확률 +1%p  →  " + Pct(g(delegate(Weapon w) { w.Crit += 1; })), Color.Black);
            }
            HashSet<string> shown = new HashSet<string>(); int n = 0;
            foreach (WeightRow w in adv.Weights(selSlot))
            {
                if (!shown.Add(w.E.Ko) || n >= 14) continue;
                string unit = w.E.Ko.Replace("#~#", "평균 " + w.Unit.ToString("0")).Replace("#", w.Unit.ToString("0"));
                Line(r, "  " + unit + "  →  " + Pct(Math.Exp(w.PerUnit * w.Unit) - 1), Color.Black); n++;
            }
            if (n == 0 && !weapon) Line(r, "  (계산할 옵션이 없습니다)", Color.Gray);
            r.AppendText("\n");
            string sum; adv.TradeQuery(selSlot, it, tier, MinGain, false, out sum);
            Head(r, "거래소 검색 조건");
            Line(r, "  " + sum, Color.Black);
            Line(r, "  '매물 불러와 평가'는 싼 순서로 10개를 받아 이 빌드 모델로 다시 계산해 향상 순으로 보여 줍니다.", Color.Gray);
            r.SelectionStart = 0; r.ScrollToCaret();
            ShowListings();
        }

        void ShowAnalysis()
        {
            findings = Analyzer.Run(prof, adv, items, chr);
            RichTextBox r = rtAna; r.Clear();
            if (chr != null) Head(r, chr.ClassName + (chr.Ascend.Length > 0 ? " / " + chr.Ascend : "") + "   레벨 " + chr.Level + "   (" + Path.GetFileName(chr.File) + ", " + chr.Saved.ToString("MM-dd HH:mm") + " 저장)");
            else Head(r, "캐릭터 분석");
            int crit = 0, warn = 0; foreach (Finding x in findings) { if (x.Sev == 0) crit++; else if (x.Sev == 1) warn++; }
            Line(r, "치명 " + crit + "건, 주의 " + warn + "건. 위에서부터 고치는 순서입니다.", Color.Black); r.AppendText("\n");
            foreach (Finding x in findings)
            {
                Color c = x.Sev == 0 ? Color.Firebrick : x.Sev == 1 ? Color.FromArgb(180, 110, 0) : x.Sev == 2 ? Color.DarkGreen : Color.DimGray;
                r.SelectionFont = fBold; r.SelectionColor = c; r.AppendText(x.Mark + " " + x.Title + "\n"); r.SelectionFont = Font;
                if (x.Detail.Length > 0) Line(r, "      " + x.Detail, Color.Black);
            }
            r.SelectionStart = 0; r.ScrollToCaret();
        }
        void ExportAnalysis()
        {
            try
            {
                string rep = Analyzer.Report(prof, adv, items, chr, findings);
                Directory.CreateDirectory(Settings.Dir);
                string path = Path.Combine(Settings.Dir, "analysis.txt");
                File.WriteAllText(path, rep, new UTF8Encoding(true));
                try { Clipboard.SetText(rep); } catch { }
                lblStatus.Text = "분석을 클립보드에 복사하고 파일로 저장했습니다: " + path;
                MessageBox.Show(this, "분석 전체를 클립보드에 복사했습니다. 채팅에 그대로 붙여 넣으면 됩니다.\n\n파일: " + path, Program.AppName);
            }
            catch (Exception ex) { MessageBox.Show(this, "내보내기 실패: " + ex.Message, Program.AppName); }
        }

        void ShowListings()
        {
            lvList.BeginUpdate(); lvList.Items.Clear();
            foreach (Listing x in listings)
            {
                ListViewItem li = new ListViewItem(new string[] { Pct(x.Adv.Gain), Pct(x.Adv.GainMap), Pct(x.Adv.GainBoss), Sg(x.Adv.DLife), Sg(x.Adv.DRes), x.Price, x.It.Title, x.Seller });
                li.Tag = x; li.ForeColor = x.Adv.Gain > 0.005 ? Color.DarkGreen : Color.Gray;
                lvList.Items.Add(li);
            }
            lvList.EndUpdate(); tbListing.Text = listings.Count == 0 ? "" : "목록에서 매물을 고르면 옵션이 여기에 나옵니다. 구매는 '거래소 검색 열기'로 연 거래 사이트에서 직접 하세요.";
            btnMore.Enabled = lastSearch != null && lastSearchSlot == selSlot && fetched < lastSearch.Ids.Count;
        }
        void ShowListing()
        {
            if (lvList.SelectedItems.Count == 0) return;
            Listing x = (Listing)lvList.SelectedItems[0].Tag; StringBuilder sb = new StringBuilder();
            sb.Append(x.It.Title + "   " + x.Price + "\r\n");
            if (x.It.W != null) sb.Append(string.Format(CultureInfo.InvariantCulture, "물리 DPS {0:0}, 원소 DPS {1:0}, 초당 공격 {2:0.##}, 치명타 {3:0.##}%\r\n", x.It.W.PDps, x.It.W.EDps, x.It.W.Aps, x.It.W.Crit));
            foreach (ModLine m in x.It.Lines) sb.Append((m.Counted ? "● " : m.E == null ? "? " : "○ ") + Db.Show(m.Text) + "\r\n");
            tbListing.Text = sb.ToString();
        }

        // ---------- 클립보드(사용자가 직접 Ctrl+C 한 아이템 글만)
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (isWindows) { try { AddClipboardFormatListener(Handle); } catch { } }
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_CLIPBOARDUPDATE) { try { if (Clipboard.ContainsText()) HandleClip(Clipboard.GetText()); } catch { } }
            base.WndProc(ref m);
        }
        void HandleClip(string text)
        {
            if (!Item.LooksLikeItem(text)) return;
            Item it = Item.FromClipboard(text); it.Finish(prof);
            clipItem = it; pnClipBtns.Controls.Clear();
            RichTextBox r = rtClip; r.Clear();
            DescribeItem(r, it); r.AppendText("\n");
            string[] slots = prof.SlotsFor(it.Cat);
            if (slots.Length == 0) { Line(r, "이 빌드에서 장착하지 않는 종류입니다" + (it.Cat.Length > 0 ? " (" + it.Cat + ")" : "") + ".", Color.Gray); tabs.SelectedTab = tClip; return; }
            foreach (string s in slots) { Item cur; if (items.TryGetValue(s, out cur) && cur.Raw.Trim() == it.Raw.Trim()) { Line(r, Profile.SlotName(s) + "에 저장되어 있는 장비입니다.", Color.DarkGreen); selSlot = s; Recalc(); tabs.SelectedTab = tClip; return; } }
            foreach (string s in slots)
                if (!items.ContainsKey(s))
                {
                    items[s] = it; selSlot = s; SaveGear(); Recalc();
                    Line(r, "비어 있던 " + Profile.SlotName(s) + "에 지금 장비로 저장했습니다. 장착 중인 것이 아니라면 '부위 상세' 탭에서 '이 부위 비우기'를 누르세요.", Color.DarkGreen);
                    tabs.SelectedTab = tClip; return;
                }
            Piece pc = Piece.Of(it);
            List<string> toast = new List<string>(); double bestGain = -9;
            foreach (string s in slots)
            {
                SlotAdvice a = adv.Compare(s, pc); Item cur = items[s];
                toast.Add(Profile.SlotName(s) + " 대신:  종합 " + Pct(a.Gain) + "   맵 " + Pct(a.GainMap) + "   보스 " + Pct(a.GainBoss) + "\n          생명력 " + Sg(a.DLife) + "   원소 저항 " + Sg(a.DRes) + "%");
                bestGain = Math.Max(bestGain, a.Gain);
                Head(r, Profile.SlotName(s) + "의 " + cur.Title + " 대신 끼면");
                Line(r, "  종합 " + Pct(a.Gain) + "   (맵 " + Pct(a.GainMap) + ", 보스 " + Pct(a.GainBoss) + ")   생명력 " + Sg(a.DLife) + "   원소 저항 " + Sg(a.DRes) + "%", a.Gain > 0.005 ? Color.DarkGreen : Color.Firebrick);
                string slot = s;
                pnClipBtns.Controls.Add(Btn(Profile.SlotName(s) + "에 장착한 것으로 저장", delegate { items[slot] = clipItem; selSlot = slot; SaveGear(); Recalc(); pnClipBtns.Controls.Clear(); Line(rtClip, "\n" + Profile.SlotName(slot) + "에 저장했습니다.", Color.DarkGreen); }));
            }
            tabs.SelectedTab = tClip;
            if (cfg.Toast && (isWindows || forceToast)) Toast.Show(it.Title, string.Join("\n", toast.ToArray()), bestGain > 0.005);
        }

        void SaveGear()
        {
            cfg.Gear.Clear();
            foreach (KeyValuePair<string, Item> kv in items)
            {
                if (kv.Value.Format == "trade") continue;
                SavedItem si = new SavedItem(); si.Format = kv.Value.Format; si.Raw = kv.Value.Raw; cfg.Gear[kv.Key] = si;
            }
            cfg.Save();
        }

        // ---------- Path of Building 저장 파일
        void PickPob()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Filter = "Path of Building 빌드 (*.xml)|*.xml"; string dir = PobFile.DefaultFolder(); if (Directory.Exists(dir)) d.InitialDirectory = dir;
                if (d.ShowDialog(this) == DialogResult.OK) { cfg.PobPath = d.FileName; ImportPob(d.FileName, true); }
            }
        }
        string PobTarget()
        {
            if (cfg.PobPath.Length > 0 && File.Exists(cfg.PobPath)) return cfg.PobPath;
            return PobFile.Newest(PobFile.DefaultFolder());
        }
        void ImportPob(string path, bool manual)
        {
            try
            {
                if (path == null) path = PobTarget();
                if (path == null) { if (manual) MessageBox.Show(this, "Path of Building (PoE2) 저장 파일을 찾지 못했습니다.\n\nPoB에서 Import/Export Build → 캐릭터 가져오기 후 저장(Ctrl+S)한 다음 다시 누르거나, '파일 고르기'로 직접 지정하세요.\n\n찾은 위치: " + PobFile.DefaultFolder(), Program.AppName); return; }
                string info; Dictionary<string, Item> g = PobFile.Read(path, out info);
                if (g.Count == 0) { if (manual) MessageBox.Show(this, "이 파일에서 장착한 장비를 찾지 못했습니다:\n" + path, Program.AppName); return; }
                items.Clear();
                foreach (KeyValuePair<string, Item> kv in g) { kv.Value.Finish(prof); items[kv.Key] = kv.Value; }
                pobFile = path; pobStamp = File.GetLastWriteTimeUtc(path);
                try { chr = Character.Read(path); } catch { chr = null; }
                if (chr != null && chr.Level > 0 && nuLvl != null && !lvlTouched) { lvlSetting = true; nuLvl.Value = Math.Min(100, chr.Level); lvlSetting = false; }
                cfg.PobLast = path;
                SaveGear(); Recalc();
                lblStatus.Text = "PoB에서 장비 " + g.Count + "개를 불러왔습니다: " + Path.GetFileName(path) + (info.Length > 0 ? " (" + info + ")" : "") + "  ·  " + DateTime.Now.ToString("HH:mm");
            }
            catch (Exception ex) { if (manual) MessageBox.Show(this, "PoB 파일을 읽지 못했습니다: " + ex.Message, Program.AppName); }
        }
        void PollPob()
        {
            if (!cfg.PobAuto) return;
            try
            {
                string p = PobTarget(); if (p == null) return;
                DateTime t = File.GetLastWriteTimeUtc(p);
                if (pobFile.Length == 0) { pobFile = p; pobStamp = t; return; }      // 시작할 때 있던 파일은 건드리지 않고, 그 뒤에 저장되면 반영
                if (p != pobFile || t > pobStamp) ImportPob(p, false);
            }
            catch { }
        }

        // ---------- 거래
        void OpenTrade(bool weighted)
        {
            Item it; items.TryGetValue(selSlot, out it);
            string sum; string q = adv.TradeQuery(selSlot, it, CurTier, MinGain, weighted, out sum);
            string url = (!weighted && lastSearch != null && lastSearchSlot == selSlot && lastSearch.Query == q) ? trade.UrlFor(lastSearch) : trade.UrlFor(q, cfg.League.Length > 0 ? cfg.League : "Conquerors of Wraeclast");
            try { Process.Start(url); } catch (Exception ex) { MessageBox.Show(this, "브라우저를 열지 못했습니다: " + ex.Message, Program.AppName); }
        }
        void FetchListings(bool more)
        {
            Item it; items.TryGetValue(selSlot, out it);
            string slot = selSlot; string sum; string q = adv.TradeQuery(slot, it, CurTier, MinGain, false, out sum);
            btnFetch.Enabled = false; btnMore.Enabled = false; tbListing.Text = "거래 사이트에 조회하는 중...";
            SearchResult prev = more && lastSearch != null && lastSearchSlot == slot ? lastSearch : null; int off = prev != null ? fetched : 0;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = null; SearchResult sr = prev; List<Listing> got = new List<Listing>();
                try
                {
                    if (sr == null) { sr = trade.Search(q); Thread.Sleep(1200); }
                    got = trade.Fetch(sr, off, 10);
                }
                catch (Exception ex) { err = ex.Message; }
                BeginInvoke((MethodInvoker)delegate
                {
                    btnFetch.Enabled = true;
                    if (err != null) { tbListing.Text = "조회 실패: " + err + "\r\n'거래소 검색 열기'로 브라우저에서 같은 조건을 볼 수 있습니다."; return; }
                    if (cfg.League != trade.League) { cfg.League = trade.League; cfg.Save(); }
                    if (slot != selSlot) return;
                    if (prev == null) listings.Clear();
                    foreach (Listing x in got) { x.It.Finish(prof); x.Adv = adv.Compare(slot, Piece.Of(x.It)); listings.Add(x); }
                    listings.Sort(delegate(Listing a, Listing b) { return b.Adv.Gain.CompareTo(a.Adv.Gain); });
                    lastSearch = sr; lastSearchSlot = slot; fetched = off + got.Count;
                    ShowListings();
                    tbListing.Text = "조건에 맞는 매물 " + sr.Total + "개 중 싼 순서로 " + fetched + "개를 평가했습니다 (" + trade.League + "). 초록색이 지금 장비보다 나은 매물입니다.";
                });
            });
        }

        // ---------- 예산 탐색
        string budPlanText = "";
        void RunBudget()
        {
            if (budRunning) { if (budCancel != null) budCancel[0] = true; btnBud.Enabled = false; return; }
            double hEx = (double)nuEx.Value, hCh = (double)nuChaos.Value, hDiv = (double)nuDiv.Value;
            if (hEx + hCh + hDiv <= 0) { lblBud.Text = "가진 화폐를 하나 이상 넣어 주세요."; return; }
            if (adv.Gear.Count == 0) { lblBud.Text = "먼저 지금 장비를 넣어 주세요 (PoB에서 불러오기 또는 게임에서 Ctrl+C)."; return; }
            cfg.BudEx = hEx; cfg.BudChaos = hCh; cfg.BudDiv = hDiv; cfg.Thrifty = chkThrifty.Checked; cfg.Save();
            SurvCtx sc = SurvCtx.From(chr, adv.Current(), CurTier);
            int mode = cbBudMode.SelectedIndex; bool single = mode > 0; bool thrifty = chkThrifty.Checked; int lvl = (int)nuLvl.Value;
            List<string[]> groups = Budget.Groups(); if (single) { string[] g1 = groups[mode - 1]; groups = new List<string[]>(); groups.Add(g1); }
            Dictionary<string, double> rate = new Dictionary<string, double>(); rate["exalted"] = 1; rate["divine"] = (double)nuRateDiv.Value; rate["chaos"] = (double)nuRateChaos.Value;
            string league = cfg.League.Length > 0 ? cfg.League : "Conquerors of Wraeclast";
            budRunning = true; budCancel = new bool[1]; bool[] cancel = budCancel; btnBud.Text = "중지"; lvBud.Items.Clear(); tbBud.Text = "";
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<string> errs = new List<string>(); List<Cand> cands = new List<Cand>(); BudgetPlan plan = null; string fatal = null; double totalEx = 0; string rateNote = "";
                try
                {
                    string rerr;
                    if (Budget.FetchRates(league, rate, out rerr)) rateNote = "환율은 방금 poe.ninja 시세에서 가져왔습니다.";
                    else rateNote = "시세를 가져오지 못해(" + rerr + ") 화면에 적힌 환율을 썼습니다. 맞지 않으면 고쳐서 다시 실행하세요.";
                    totalEx = hEx + hCh * rate["chaos"] + hDiv * rate["divine"];
                    cands = Budget.Run(adv, prof, trade, totalEx, rate, groups, sc, lvl, single ? 4 : 3, delegate(string m) { try { BeginInvoke((MethodInvoker)delegate { lblBud.Text = m; }); } catch { } }, cancel, errs);
                    Budget.Score(adv, cands, sc);
                    Dictionary<string, double> wallet = new Dictionary<string, double>(); wallet["eq"] = totalEx;
                    plan = Budget.Plan(adv, cands, wallet, sc, thrifty, single ? groups[0][0] : null);
                }
                catch (Exception ex) { fatal = ex.Message; }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        budRunning = false; btnBud.Text = "이 예산으로 최고 매물 찾기"; btnBud.Enabled = true;
                        nuRateDiv.Value = (decimal)Math.Max(1, Math.Min(100000, rate["divine"])); nuRateChaos.Value = (decimal)Math.Max(0.01, Math.Min(100000, rate["chaos"]));
                        cfg.RateDiv = rate["divine"]; cfg.RateChaos = rate["chaos"];
                        if (cfg.League != trade.League && trade.League.Length > 0) cfg.League = trade.League;
                        cfg.Save();
                        if (fatal != null) { lblBud.Text = "실패: " + fatal; return; }
                        ShowBudget(cands, plan, totalEx, rate, sc, errs, cancel[0], single, thrifty, rateNote, lvl);
                    });
                }
                catch { }
            });
        }
        void ShowBudget(List<Cand> cands, BudgetPlan plan, double totalEx, Dictionary<string, double> rate, SurvCtx sc, List<string> errs, bool cancelled, bool single, bool thrifty, string rateNote, int lvl)
        {
            HashSet<Cand> picked = new HashSet<Cand>(); Dictionary<Cand, string> pickSlot = new Dictionary<Cand, string>();
            foreach (Pick k in plan.Picks) { picked.Add(k.C); pickSlot[k.C] = k.Slot; }
            lvBud.BeginUpdate(); lvBud.Items.Clear();
            List<Cand> order = new List<Cand>(); foreach (Pick k in plan.Picks) order.Add(k.C);
            foreach (Cand c in cands) if (!picked.Contains(c) && c.U > 0.005) order.Add(c);
            foreach (Cand c in order)
            {
                if (c.Adv == null) continue;
                bool pk = picked.Contains(c);
                string price = c.L.Price + (c.L.Currency == "exalted" ? "" : " (≈" + c.Amount.ToString("0.#", CultureInfo.InvariantCulture) + "엑)");
                ListViewItem li = new ListViewItem(new string[] { pk ? "★" : "", Profile.SlotName(pk ? pickSlot[c] : c.BestSlot), price, Pct(c.Adv.GainMap), Pct(c.Adv.GainBoss), Sg(c.Adv.DLife), Sg(c.Adv.DRes), Pct(c.EhpGain), c.L.It.Title, c.L.Seller });
                li.Tag = c; if (pk) { li.ForeColor = Color.DarkGreen; li.Font = fBold; }
                lvBud.Items.Add(li);
                if (lvBud.Items.Count >= 150) break;
            }
            lvBud.EndUpdate();
            StringBuilder sb = new StringBuilder(Budget.Describe(plan, totalEx, rate, sc, cands.Count, single));
            sb.Append(rateNote + "\r\n");
            if (lvl > 0) sb.Append("요구 레벨 " + lvl + " 이하 매물만 봤습니다.\r\n");
            if (thrifty) sb.Append("가성비 우선: 예산의 10%를 쓸 때 종합 향상이 2.5%에 못 미치는 매물은 추천에서 뺐고, 남은 돈으로 더 비싼 매물로 올려 사지 않았습니다. 예산을 끝까지 쓰려면 체크를 끄세요.\r\n");
            if (errs.Count > 0) { sb.Append("조회하지 못한 부위: " + string.Join(" / ", errs.ToArray()) + "\r\n"); if (cands.Count == 0) sb.Append("프로그램의 접속이 막히면 '부위 상세와 거래' 탭의 '거래소 검색 열기'로 브라우저에서 보세요.\r\n"); }
            budPlanText = sb.ToString(); tbBud.Text = budPlanText;
            lblBud.Text = (cancelled ? "중지했습니다. " : "끝났습니다. ") + (single ? "★ 가 이 부위에서 예산 안 최고 매물이고" : "★ 가 예산을 나눠 산 추천 조합이고") + ", 나머지는 지금 장비보다 나은 매물입니다(위가 종합 향상이 큰 것). 각 줄의 수치는 그 매물 하나만 바꿨을 때입니다.";
        }
        void ShowBudItem()
        {
            if (lvBud.SelectedItems.Count == 0) return;
            Cand c = lvBud.SelectedItems[0].Tag as Cand; if (c == null) return; StringBuilder sb = new StringBuilder();
            sb.Append(c.L.It.Title + "   " + c.L.Price + "   판매자 " + c.L.Seller + "\r\n");
            if (c.L.It.W != null) sb.Append(string.Format(CultureInfo.InvariantCulture, "물리 DPS {0:0}, 원소 DPS {1:0}, 초당 공격 {2:0.##}, 치명타 {3:0.##}%\r\n", c.L.It.W.PDps, c.L.It.W.EDps, c.L.It.W.Aps, c.L.It.W.Crit));
            foreach (ModLine m in c.L.It.Lines) sb.Append((m.Counted ? "● " : m.E == null ? "? " : "○ ") + Db.Show(m.Text) + "\r\n");
            sb.Append("\r\n" + budPlanText);
            tbBud.Text = sb.ToString();
        }

        // ---------- 업데이트
        void CheckUpdate()
        {
            Updater.CheckAsync(Repo, delegate(string msg, bool restart)
            {
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        stUpdate.Text = msg;
                        if (restart && btnRestart == null)
                        {
                            ToolStripStatusLabel l = new ToolStripStatusLabel("지금 다시 시작"); l.IsLink = true; l.Click += delegate { Updater.Restart(); };
                            status.Items.Insert(1, l); btnRestart = new Button();
                        }
                    });
                }
                catch { }
            });
        }
        void AskRepo()
        {
            using (Form f = new Form())
            {
                f.Text = "업데이트 저장소"; f.FormBorderStyle = FormBorderStyle.FixedDialog; f.StartPosition = FormStartPosition.CenterParent; f.ClientSize = new Size(420, 120); f.MinimizeBox = false; f.MaximizeBox = false; f.Font = Font;
                Label l = new Label(); l.Text = "GitHub 공개 저장소 (소유자/저장소). 비우면 기본값을 씁니다."; l.SetBounds(12, 12, 400, 20);
                TextBox t = new TextBox(); t.Text = cfg.Repo; t.SetBounds(12, 38, 396, 24);
                CheckBox c = new CheckBox(); c.Text = "시작할 때 자동으로 확인"; c.Checked = cfg.AutoUpdate; c.SetBounds(12, 68, 220, 24);
                Button ok = new Button(); ok.Text = "확인"; ok.DialogResult = DialogResult.OK; ok.SetBounds(320, 84, 88, 28);
                f.Controls.Add(l); f.Controls.Add(t); f.Controls.Add(c); f.Controls.Add(ok); f.AcceptButton = ok;
                if (f.ShowDialog(this) == DialogResult.OK) { cfg.Repo = t.Text.Trim(); cfg.AutoUpdate = c.Checked; cfg.Save(); CheckUpdate(); }
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (isWindows) { try { RemoveClipboardFormatListener(Handle); } catch { } }
            if (WindowState == FormWindowState.Normal) { cfg.X = Left; cfg.Y = Top; cfg.W = ClientSize.Width; cfg.H = ClientSize.Height; }
            SaveGear();
            base.OnFormClosing(e);
        }

        string HelpText()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("■ 예산 탐색\n가진 화폐(엑잘티드·카오스·디바인)를 넣으면 부위 8종을 그 화폐로 살 수 있는 매물만 조회해 모델로 다시 계산하고, 예산을 여러 부위에 나눠 화력·생명력·원소 저항을 합친 종합 향상이 가장 큰 조합(★)을 고릅니다. 원소 저항이 75%에 못 미치거나 생명력이 낮으면 그쪽 매물을 먼저 찾습니다. 가진 화폐는 환율(시작할 때 poe.ninja 시세로 갱신, 직접 고칠 수 있음)로 합쳐 총예산으로 보고, 세 화폐로 매겨진 매물을 모두 찾습니다. 대상을 \"전 부위 조합\"으로 두면 예산을 나눈 조합을, 부위 하나를 고르면 그 부위에서 예산 안 최고 매물 하나를 줍니다. 요구 레벨 상한(기본값은 캐릭터 레벨)을 넘는 매물은 빼고, \"가성비 우선\"을 켜면 값 대비 향상이 작은 매물은 사지 않습니다. 부위와 화폐마다 30개 안팎만 평가하므로 시장 전체의 최적은 아닙니다. 저항은 속성별이 아니라 합계로 계산합니다.\n\n");
            sb.Append("■ 장비 읽기\n");
            sb.Append("1) 게임에서 아이템에 마우스를 올리고 Ctrl+C. 비어 있는 부위면 지금 장비로 저장하고, 이미 장비가 있으면 비교해서 보여 줍니다. 한글·영문 클라이언트 모두 됩니다.\n");
            sb.Append("2) Path of Building (PoE2)에서 Import/Export Build → 캐릭터 가져오기 → 저장(Ctrl+S). 'PoB 저장 시 자동 반영'이 켜져 있으면 저장할 때마다 장비 10개가 한 번에 갱신됩니다.\n");
            sb.Append("   공식 캐릭터 API는 GGG에 등록된 프로그램만 쓸 수 있고 지금은 신규 등록을 받지 않아, 등록된 PoB를 거치는 방법이 유일한 전체 자동 경로입니다.\n\n");
            sb.Append("■ 캐릭터 분석\nPoB 저장 파일에서 레벨, 저항, 생명력, 젬과 보조 젬, 패시브, 장비를 읽어 문제를 급한 순서로 보여 줍니다. PoB 파일이 없으면 장비만으로 볼 수 있는 항목만 나옵니다. '분석 내보내기'는 전체 내용을 클립보드와 파일로 내보냅니다.\n생명력 기준선(레벨×22, 레벨×30)과 젬 요구 레벨 표는 대략값입니다.\n\n");
            sb.Append("■ 우선순위\n왼쪽 표는 각 부위를 '목표 장비'로 바꿨을 때 종합 점수가 얼마나 오르는지 큰 순서입니다. 목표 장비는 가이드의 저예산·중간·고예산 희귀 6줄 구성입니다.\n\n");
            sb.Append("■ 거래\n'거래소 검색 열기'는 지금 장비보다 나은 매물이 나오도록 만든 조건으로 공식 거래 사이트를 브라우저에 엽니다. '정밀 검색'은 옵션 가중합 조건이라 더 정확하지만 거래 사이트에 로그인되어 있어야 합니다.\n");
            sb.Append("'매물 불러와 평가'는 싼 매물 10개를 받아 이 빌드 모델로 향상 폭을 다시 계산합니다. 구매(귓속말·즉시 구매)는 직접 하셔야 합니다.\n\n");
            sb.Append("■ 이 프로그램이 하는 일과 하지 않는 일\n읽는 것은 직접 복사한 아이템 글과 PoB 저장 파일뿐입니다. 게임 메모리·화면·파일을 읽지 않고, 게임에 키나 마우스 입력을 보내지 않습니다.\n");
            sb.Append("인터넷 접속은 공식 거래 사이트(버튼을 누를 때만, 속도 제한 준수)와 GitHub(업데이트 확인)뿐입니다. GGG가 승인한 프로그램은 아닙니다.\n\n");
            sb.Append("■ 계산 가정 (" + prof.Name + ", " + prof.Version + ")\n");
            foreach (string n in prof.Notes) sb.Append("· " + n + "\n");
            sb.Append("\n■ 고유 아이템 가정\n");
            foreach (UniqueDef u in prof.Uniques) sb.Append("· " + u.Ko + (u.Note.Length > 0 ? ": " + u.Note : "") + "\n");
            sb.Append("표에 없는 고유는 일반 옵션만 계산합니다.\n\n데이터: 옵션 문구와 거래 조건 id 는 Exiled Exchange 2 공개 데이터, 무기 기본 수치는 Path of Building PoE2.\n이 프로그램은 Grinding Gear Games 와 관련이 없고 승인받지 않았습니다.");
            return sb.ToString();
        }
    }
}
