// 빌드 피해 모델. 빌드마다 IBuildModel 구현 하나와 프로필(json) 하나를 둔다.
// 어쌔신 모델은 프로젝트의 파이썬 모델(assassin/src/am.py, 가이드 v5)을 그대로 옮긴 것이고,
// --selftest 로 파이썬이 만든 검증 벡터와 값이 같은지 확인한다.
using System;
using System.Collections.Generic;

namespace GearAdvisor
{
    // 스탯 묶음: 이름 → 값. 없는 키는 0
    class S
    {
        public readonly Dictionary<string, double> D = new Dictionary<string, double>();
        public double this[string k]
        {
            get { double v; return D.TryGetValue(k, out v) ? v : 0.0; }
            set { D[k] = value; }
        }
        public S Add(S o, double f = 1.0)
        {
            if (o != null) foreach (KeyValuePair<string, double> kv in o.D) this[kv.Key] = this[kv.Key] + kv.Value * f;
            return this;
        }
        public S Clone() { S r = new S(); r.Add(this); return r; }
        public static S From(Dictionary<string, object> d)
        {
            S r = new S();
            if (d != null) foreach (KeyValuePair<string, object> kv in d) r[kv.Key] = Convert.ToDouble(kv.Value, System.Globalization.CultureInfo.InvariantCulture);
            return r;
        }
    }

    // 무기에 표시되는 최종 수치(품질·자체 옵션 반영 후)
    class Weapon
    {
        public double PMin, PMax, Aps, Crit, Ele;
        public double PDps { get { return (PMin + PMax) / 2 * Aps; } }
        public double EDps { get { return Ele * Aps; } }
        public Weapon Clone() { return (Weapon)MemberwiseClone(); }
        public static Weapon Avg(Weapon a, Weapon b)
        {
            if (a == null) return b; if (b == null) return a;
            Weapon w = new Weapon();
            w.PMin = (a.PMin + b.PMin) / 2; w.PMax = (a.PMax + b.PMax) / 2; w.Aps = (a.Aps + b.Aps) / 2; w.Crit = (a.Crit + b.Crit) / 2; w.Ele = (a.Ele + b.Ele) / 2;
            return w;
        }
    }

    interface IBuildModel
    {
        // s: 트리·전직·장비 합산 스탯, w: 무기 최종 수치
        double Dps(S s, Weapon w, bool boss);
    }

    static class Models
    {
        public static IBuildModel Get(string id)
        {
            if (id == "assassin") return new AssassinModel();
            throw new Exception("알 수 없는 모델: " + id);
        }
    }

    // 어쌔신 쌍단검: 맵 = 칼날 선회, 보스 = 그림자 공격. 가정값은 am.py 의 P 와 같다.
    class AssassinModel : IBuildModel
    {
        const double WB20 = 0.87, SA20 = 1.25, SD20 = 2.81;
        static readonly double WBL = Math.Pow(0.98 / 0.87, 1.0 / 3), SAL = Math.Pow(1.76 / 1.25, 1.0 / 7), SDL = Math.Pow(3.95 / 2.81, 1.0 / 7);
        // 가정
        const double ResMap = 20, ResBoss = 30, Knives = 20 * 1.35, MapHits = 8, AmbMap = 0.10, ShadeUp = 0.8, U = 0.10, Rt = 1.15;
        const double DarkRegen = 3, GbRegen = 3, GbCons = 0.22, Conceal = 10, Cyc = 9, NAmb = 1.5, EclD0 = 7.3, EclFree = 3, EclGain = 0.2, GloryNeed = 100, GloryKeep = 0.10, Kps = 2;
        const double Conflux = 0.59 / 3, BannerMore = 0.25, BannerSpd = 25, BannerBoss = 0.85, BannerMap = 0.15, AttrBoss = 0.12, FWb = 0.35, CloseMap = 0.5, RageUp = 0.9;

        static double EclTime(double d0, double regen)
        {
            double t = EclFree, d = d0; int k = 1;
            while (k < 60)
            {
                double net = EclD0 * k - regen * EclGain;
                if (net <= 0) { t += 1; k++; continue; }
                if (d <= net) return t + d / net;
                d -= net; t += 1; k++;
            }
            return t;
        }

        public double Dps(S s, Weapon w, bool boss)
        {
            bool wb = !boss;
            // 보조 젬 효과 (맵: 가속·극기 II·초임계·원소 병기 II·원소 집중 / 보스: 근접전 II·원소 병기 II·라키아타의 흐름·집중 효과·초임계)
            double fMore, fEle, fInv, fCcm = 0.8, fCbase = 75;
            if (wb) { fMore = 1.40 * (1 + 0.30 * 0.8); fEle = 1.25 * 1.25; fInv = 0; }
            else { fMore = (boss ? 1.30 : 1.15) * 1.30; fEle = 1.25; fInv = 1; }

            bool r = s["rys"] > 0;
            double m = 1 + (s["pp"] + 20) / 100;
            double pmin = (w.PMin + s["pflat"] * 0.74) * m * (r ? 0.7 : 1.0), pmax = (w.PMax + s["pflat"] * 1.26) * m * (r ? 1.35 : 1.0);
            double hp = (pmin + pmax) / 2 + s["ap"] * (r ? 1.12 : 1.0), he = s["eflat"] + w.Ele + s["ae"];
            double tot = hp + he;
            double res = boss ? ResBoss : ResMap;
            double eff = Math.Min(res, Math.Max(res - s["pen"], s["floor"]));
            double invc = Math.Min(1.0, s["invc"] / 100 + fInv);
            double inv = s["floor"] < 0 ? Math.Max(-res - s["pen"], s["floor"]) : -res;
            double fe = (1 - eff / 100) * (1 - invc) + (1 - inv / 100) * invc;
            double crit = Math.Min(100, w.Crit * (1 + s["wcc"] / 100) * (1 + s["cc"] / 100) * fCcm + s["cw"]) / 100;
            double cbx = s["cb"] + (boss ? s["cbu"] : s["cbu"] * 0.1) + (wb ? s["cbpc"] * (boss ? 1.0 : CloseMap) : 0);
            bool malig = s["malig"] > 0;
            Func<double, double> crf = delegate(double x) { return malig ? 1 + crit * 2.5 : 1 + crit * ((100 + s["wcb"] + fCbase) / 100 * (1 + (cbx + x) / 100)); };
            double critf = crf(0), cra = crf(s["cba"]) / critf;

            // 어둠·영광 흐름과 일식 가동률
            double cf = (1 + GbCons) * (1 + s["darkc"] / 100);
            double dmax = 30 + s["dark"];
            double regen = DarkRegen + GbRegen, supply = Cyc * regen + Conceal;
            double da = Math.Min(dmax, supply / NAmb), g = NAmb * da;
            double gm = 1 + s["glory"] / 100;
            double rate = (g / Cyc + s["gps"] * (boss ? 1.0 : 0.3) + (boss ? 0.0 : Kps * (1.0 + s["gkill"]))) * gm;
            double need = GloryNeed * (1 - GloryKeep) * (1 - s["gnc"] / 100);
            double tE = EclTime(Math.Min(dmax, supply), regen);
            double ecl = tE / (tE + need / rate);
            double amN = 0.02 * da * cf, amE = 0.02 * dmax * cf;
            double thr = tE > 0 ? s["thrill"] * Math.Min(6.0, tE) / tE : 0.0;

            double bup = boss ? BannerBoss : BannerMap;
            double bm = (1 + BannerMore * bup) * (1 + (boss ? AttrBoss : 0.0));
            double cfx = 1 + Conflux;
            double spd = s["spd"] + 20 * Math.Min(1, s["ons"]) + (wb ? 0 : s["spdme"]) + BannerSpd * bup;
            double aps = w.Aps * (1 + s["was"] / 100) * (1 + spd / 100);
            double lucky = 1 + 0.33 * s["lucky"] / 100 * 0.6;
            Func<double, double> hit = delegate(double extra)
            {
                double inc = s["inc"] + (boss ? s["incb"] : s["incm"]) + extra + s["incshock"] * 0.5;
                double ex = s["ex"];
                return (hp * (1 + s["exph"]) * (1 + (inc + s["incph"]) / 100) + (he + tot * ex) * fe * fEle * cfx * (1 + (inc + s["incel"]) / 100) + (tot * s["exch"]) * (1 + inc / 100))
                    * critf * (1 + s["dmul"]) * fMore * lucky * bm;
            };
            double wbk = WB20 * Math.Pow(WBL, s["lvp"]);
            double lm = s["lvm"] + s["wlv"];
            double sa = SA20 * Math.Pow(SAL, lm), sd = SD20 * Math.Pow(SDL, lm);
            double up = s["spectral"] > 0 ? 1.0 : ShadeUp;
            double nl = 3 + s["shade"] + s["wshade"], n = nl * up;
            double rage = 1 + 0.01 * (30 + s["maxrage"]) * RageUp * Math.Min(1, s["rage"]);

            if (wb)
            {
                double mv = s["incmov"] * 0.5 + s["incpc"] * (boss ? 1.0 : CloseMap);
                double h0 = hit(s["incp"] + mv);
                Func<double, double, double> A = delegate(double d, double x) { return (1 + d / 20.0) * (1 + 0.02 * d) * hit(s["incp"] + mv + s["inca"] + x) / h0 * cra - 1; };
                double af = 1 + (1 - ecl) * AmbMap * A(da * cf, 0) + ecl * A(dmax * cf, thr);
                return h0 * wbk * aps * MapHits * af * (1 + s["hh"]);
            }
            else
            {
                Func<double, double, double, double, double> vsa1 = delegate(double u, double amb, double nn, double xi)
                {
                    double st = hit(s["incme"] + xi), sh = hit(s["incme"] + s["incs"] + xi);
                    double sta = hit(s["incme"] + s["inca"] + xi) * (1 + amb) * cra, sha = hit(s["incme"] + s["incs"] + s["inca"] + xi) * (1 + amb) * cra;
                    double norm = (5 * st * sa + 2 * nn * sh * sd) / 3;
                    return aps * 1.1 * (u * (2 * sta * sa + 2 * nn * sha * sd) + (1 - u) * norm) * rage;
                };
                return ((1 - ecl) * vsa1(U, amN, n, 0) + ecl * vsa1(1.0, amE, nl, thr)) * Rt;
            }
        }
    }
}
