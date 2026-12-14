using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace GearAdvisor
{
    class SavedItem { public string Format = "clip", Raw = ""; }

    class Settings
    {
        public int Tier = 2, GainIdx = 1;
        public string League = "", Host = "https://www.pathofexile.com", PobPath = "", PobLast = "", Repo = "";
        public bool PobAuto = true, AutoUpdate = true, Toast = true;
        public double BudEx = 10, BudChaos = 0, BudDiv = 0, RateDiv = 117, RateChaos = 5.6; public int LevelCap = 0, Lang = 0; public bool Thrifty = true;
        public int X = -1, Y = -1, W = 1180, H = 760;
        public Dictionary<string, SavedItem> Gear = new Dictionary<string, SavedItem>();

        public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Poe2GearAdvisor"); } }
        static string FilePath { get { return Path.Combine(Dir, "settings.json"); } }

        static string Str(Dictionary<string, object> d, string k, string def) { object o; return d.TryGetValue(k, out o) && o is string ? (string)o : def; }
        static int Int(Dictionary<string, object> d, string k, int def) { object o; try { return d.TryGetValue(k, out o) ? Convert.ToInt32(o) : def; } catch { return def; } }
        static bool Bool(Dictionary<string, object> d, string k, bool def) { object o; return d.TryGetValue(k, out o) && o is bool ? (bool)o : def; }

        public static Settings Load()
        {
            Settings s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                JavaScriptSerializer js = new JavaScriptSerializer(); js.MaxJsonLength = 50000000;
                Dictionary<string, object> d = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(FilePath, Encoding.UTF8));
                s.Tier = Int(d, "tier", 2); s.GainIdx = Int(d, "gain", 1);
                s.League = Str(d, "league", ""); s.Host = Str(d, "host", s.Host); s.PobPath = Str(d, "pobPath", ""); s.PobLast = Str(d, "pobLast", ""); s.Repo = Str(d, "repo", "");
                s.PobAuto = Bool(d, "pobAuto", true); s.AutoUpdate = Bool(d, "autoUpdate", true); s.Toast = Bool(d, "toast", true);
                s.X = Int(d, "x", -1); s.Y = Int(d, "y", -1); s.W = Int(d, "w", 1180); s.H = Int(d, "h", 760);
                object bo; double bv;
                if (d.TryGetValue("budEx", out bo) && double.TryParse(Convert.ToString(bo, System.Globalization.CultureInfo.InvariantCulture), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out bv)) s.BudEx = bv;
                if (d.TryGetValue("budChaos", out bo) && double.TryParse(Convert.ToString(bo, System.Globalization.CultureInfo.InvariantCulture), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out bv)) s.BudChaos = bv;
                if (d.TryGetValue("budDiv", out bo) && double.TryParse(Convert.ToString(bo, System.Globalization.CultureInfo.InvariantCulture), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out bv)) s.BudDiv = bv;
                if (d.TryGetValue("rateDiv", out bo) && double.TryParse(Convert.ToString(bo, System.Globalization.CultureInfo.InvariantCulture), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out bv) && bv > 0) s.RateDiv = bv;
                if (d.TryGetValue("rateChaos", out bo) && double.TryParse(Convert.ToString(bo, System.Globalization.CultureInfo.InvariantCulture), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out bv) && bv > 0) s.RateChaos = bv;
                s.LevelCap = Int(d, "levelCap", 0); s.Lang = Int(d, "lang", 0); s.Thrifty = Bool(d, "thrifty", true);
                object g;
                if (d.TryGetValue("gear", out g) && g is Dictionary<string, object>)
                    foreach (KeyValuePair<string, object> kv in (Dictionary<string, object>)g)
                    {
                        Dictionary<string, object> v = kv.Value as Dictionary<string, object>; if (v == null) continue;
                        SavedItem si = new SavedItem(); si.Format = Str(v, "format", "clip"); si.Raw = Str(v, "raw", "");
                        s.Gear[kv.Key] = si;
                    }
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["tier"] = Tier; d["gain"] = GainIdx; d["league"] = League; d["host"] = Host; d["pobPath"] = PobPath; d["pobLast"] = PobLast; d["repo"] = Repo;
                d["rateDiv"] = RateDiv; d["rateChaos"] = RateChaos; d["levelCap"] = LevelCap; d["lang"] = Lang; d["thrifty"] = Thrifty; d["budEx"] = BudEx; d["budChaos"] = BudChaos; d["budDiv"] = BudDiv;
                d["pobAuto"] = PobAuto; d["autoUpdate"] = AutoUpdate; d["toast"] = Toast; d["x"] = X; d["y"] = Y; d["w"] = W; d["h"] = H;
                Dictionary<string, object> g = new Dictionary<string, object>();
                foreach (KeyValuePair<string, SavedItem> kv in Gear)
                {
                    Dictionary<string, object> v = new Dictionary<string, object>(); v["format"] = kv.Value.Format; v["raw"] = kv.Value.Raw; g[kv.Key] = v;
                }
                d["gear"] = g;
                File.WriteAllText(FilePath, new JavaScriptSerializer().Serialize(d), Encoding.UTF8);
            }
            catch { }
        }
    }
}
