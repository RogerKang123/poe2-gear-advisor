# 장비 도우미 데이터 생성: 옵션 표(stats.tsv), 아이템 이름 표(items.tsv), 어쌔신 빌드 프로필(assassin.json)
# 출처: Exiled Exchange 2 data(옵션 한글·영문 문구와 거래 stat id), PoB-PoE2 dagger.lua(기본 수치), 프로젝트 어쌔신 모델(am.py, agear.py)
import json,re,sys
sys.path.insert(0,'/home/user/asn'); sys.path.insert(0,'/home/user/rc')
EE='/tmp/ee2/'; OUT='/home/user/ga/data/'
def load(f): return [json.loads(l) for l in open(EE+f,encoding='utf8') if l.strip()]
def flat(recs):
    out=[]
    for r in recs:
        if 'stats' in r:
            for s in r['stats']:
                if s: out.append(s)
        elif 'ref' in r: out.append(r)
    return out
ko=flat(load('ko_stats.ndjson')); en=flat(load('en_stats.ndjson'))
enm={}
for s in en: enm.setdefault((s['ref'],s.get('id')),s)
# ---- 옵션 → 모델 키. (ref, 키, 배수). 키 앞의 _ 는 표시 전용
MAP=[
('# to maximum Life','life',1),
('#% to Fire Resistance','res',1),('#% to Cold Resistance','res',1),('#% to Lightning Resistance','res',1),('#% to all Elemental Resistances','res',3),
('#% to Fire and Cold Resistances','res',2),('#% to Fire and Lightning Resistances','res',2),('#% to Cold and Lightning Resistances','res',2),
('#% to Fire and Chaos Resistances','res',1),('#% to Cold and Chaos Resistances','res',1),('#% to Lightning and Chaos Resistances','res',1),
('#% to Chaos Resistance','_chaos',1),
('Adds # to # Physical Damage to Attacks','ap',1),('Adds # to # Fire damage to Attacks','ae',1),('Adds # to # Cold damage to Attacks','ae',1),('Adds # to # Lightning damage to Attacks','ae',1),
('#% increased Attack Speed','spd',1),('#% increased Skill Speed','spd',1),
('#% increased Critical Hit Chance','cc',1),('#% increased Critical Hit Chance for Attacks','cc',1),
('#% increased Critical Damage Bonus','cb',1),('#% increased Critical Damage Bonus for Attack Damage','cb',1),
('#% to Critical Damage Bonus','wcb',1),
('# to Level of all Melee Skills','lvm',1),('# to Level of all Projectile Skills','lvp',1),
('# to Maximum Darkness','dark',1),('# to Shade Limit','shade',1),
('#% increased Damage','inc',1),('#% increased Attack Damage','inc',1),
('#% increased Elemental Damage','incel',1),('#% increased Elemental Damage with Attacks','incel',1),
('#% increased Fire Damage','incel',0.33),('#% increased Cold Damage','incel',0.33),('#% increased Lightning Damage','incel',0.33),
('#% increased Global Physical Damage','incph',1),('#% increased Melee Damage','incme',1),('#% increased Projectile Damage','incp',1),
('#% increased damage with Shades','incs',1),('#% increased Damage with Ambushing Skills','inca',1),
('Damage Penetrates #% Elemental Resistances','pen',1),('Damage Penetrates #% Fire Resistance','pen',0.33),('Damage Penetrates #% Cold Resistance','pen',0.33),('Damage Penetrates #% Lightning Resistance','pen',0.33),
('Gain #% of Damage as Extra Fire Damage','ex',0.01),('Gain #% of Damage as Extra Cold Damage','ex',0.01),('Gain #% of Damage as Extra Lightning Damage','ex',0.01),
('Attacks Gain #% of Damage as Extra Fire Damage','ex',0.01),('Attacks Gain #% of Damage as Extra Cold Damage','ex',0.01),
('Gain #% of Damage as Extra Chaos Damage','exch',0.01),('Gain #% of Damage as Extra Physical Damage','exph',0.01),
('#% increased Glory generation','glory',1),
('#% increased Movement Speed','_ms',1),('# to Spirit','_spirit',1),('# to Strength','_str',1),('# to Dexterity','_dex',1),('# to Intelligence','_int',1),('# to all Attributes','_attr',1),
('# to Accuracy Rating','_acc',1),('#% increased Rarity of Items found','_rarity',1),('# to maximum Mana','_mana',1),
# 무기 자체 수치에 들어가는 옵션(무기에서만): 표시된 피해·공격 속도·치명타에 이미 반영됨
('Adds # to # Physical Damage','_local',1),('Adds # to # Fire Damage','_local',1),('Adds # to # Cold Damage','_local',1),('Adds # to # Lightning Damage','_local',1),
('#% increased Physical Damage','_local',1),('#% to Critical Hit Chance','_local',1),
]
want={}
for r,k,m in MAP: want[r]=(k,m)
rows=[]; seen=set()
for s in ko:
    r=s['ref']
    if r not in want: continue
    ids=(s.get('trade') or {}).get('ids') or {}
    ex=(ids.get('explicit') or [''])[0]
    sid=s.get('id') or ''
    if (r,sid) in seen: continue
    seen.add((r,sid))
    e=enm.get((r,sid)) or [x for x in en if x['ref']==r][0]
    def ms(x): return ';;'.join(('-' if m.get('negate') else '+')+m['string'].replace('\n',' ') for m in x['matchers'] if 'value' not in m)
    local=1 if sid.startswith('local_') else 0
    k,m=want[r]
    kinds=','.join(sorted(ids.keys()))
    rows.append('\t'.join([r,k,str(m),str(local),ex,kinds,ms(s),ms(e)]))
missing=[r for r in want if not any(x.split('\t')[0]==r for x in rows)]
print('stats rows',len(rows),'missing',missing)
open(OUT+'stats.tsv','w',encoding='utf8').write('\n'.join(rows)+'\n')
# ---- 아이템 이름
its=[i for i in load('ko_items.ndjson') if 'name' in i and 'refName' in i]
CAT={'Body Armour':'body','Helmet':'helmet','Gloves':'gloves','Boots':'boots','Ring':'ring','Amulet':'amulet','Belt':'belt','Dagger':'weapon.dagger','Bow':'weapon.bow','Spear':'weapon.spear','Quiver':'quiver',
     'Shield':'offhand','Buckler':'offhand','Focus':'offhand','Targe':'offhand','One Hand Mace':'weapon.onemace','Two Hand Mace':'weapon.twomace','Warstaff':'weapon.warstaff','Crossbow':'weapon.crossbow',
     'Two Hand Sword':'weapon.twosword','One Hand Sword':'weapon.onesword','Staff':'weapon.staff','Wand':'weapon.wand','Flail':'weapon.flail','Two Hand Axe':'weapon.twoaxe','One Hand Axe':'weapon.oneaxe','Sceptre':'weapon.sceptre','Talisman':'weapon.talisman'}
basecat={}; lines=[]
for i in its:
    if i.get('namespace')!='ITEM': continue
    c=CAT.get((i.get('craftable') or {}).get('category'))
    if not c: continue
    basecat[i['refName']]=c; lines.append('\t'.join(['B',i['name'],i['refName'],c]))
us=set()
for i in its:
    if i.get('namespace')!='UNIQUE': continue
    b=(i.get('unique') or {}).get('base'); c=basecat.get(b)
    if not c or (i['name'],c) in us: continue
    us.add((i['name'],c)); lines.append('\t'.join(['U',i['name'],i['refName'],c]))
# 무기 기본 수치 (단검)
src=open('/tmp/pob/dagger.lua').read()
for m in re.finditer(r'name = "([^"]+)",.*?weapon = \{([^}]*)\}',src,re.S):
    w=dict((a,float(b)) for a,b in re.findall(r'(\w+) = ([\d.]+)',m.group(2)))
    ele=sum((w.get(e+'Min',0)+w.get(e+'Max',0))/2 for e in ('Fire','Cold','Lightning'))
    lines.append('\t'.join(['W',m.group(1),str(w.get('PhysicalMin',0)),str(w.get('PhysicalMax',0)),str(w['AttackRateBase']),str(w['CritChanceBase']),str(ele)]))
open(OUT+'items.tsv','w',encoding='utf8').write('\n'.join(lines)+'\n')
print('items',len(lines))
# ---- 어쌔신 프로필
import agear,am
from agear import *
def nz(v): return {k:round(float(x),4) for k,x in v.items() if x}
base=add(agear.TREE,agear.ASC)
def finals(b,dg):
    m=1+(dg['pp']+20)/100
    pmin=(b[0]+dg['pflat']*0.74)*m; pmax=(b[1]+dg['pflat']*1.26)*m
    return dict(pmin=round(pmin,2),pmax=round(pmax,2),aps=round(b[2]*(1+dg['was']/100),4),crit=round(b[3]*(1+dg['wcc']/100),3),ele=round(dg['eflat']+b[4],2))
tiers=[]
for name,d in (('저예산',3),('중간',1),('고예산',0)):
    r=solve(d,[],twoset=False); T=r['T']; O=options(T,[])
    sl={}
    key={'gloves':'gloves','ring1':'ring','ring2':'ring','amulet':'amulet','helmet':'helmet','belt':'belt','body':'body'}
    for s,o in key.items():
        v=[x for x in O[o] if x[0]==r['pick'][s]][0][1]; sl[s]=dict(stats=nz(v),desc=r['pick'][s].replace('희귀: ','').replace(' + ',' / '))
    sl['boots']=dict(stats=nz(Z(life=T['bt_life'],res=3*T['R'])),desc='생명력 / 저항 3 / 이동 속도')
    dg=r['dgb'][2]; b=DAG[BASEN]
    g={k:dg[k]/2 for k in ('wlv','wshade','dark') if dg[k]}; g['wcb']=dg['wcb']
    w=dict(fin=finals(b,dg),stats=nz({('lvm' if k=='wlv' else 'shade' if k=='wshade' else k):v for k,v in g.items()}),desc=BASEN+': '+' / '.join(r['dgb'][0]+r['dgb'][1]))
    sl['weapon1']=w; sl['weapon2']=w
    tiers.append(dict(name=name,slots=sl,life=round(r['rm']['life'],1),res=405,map=r['map'],boss=r['boss']))
    # 검증: 프로필 표현으로 다시 계산한 값이 원래 모델과 같아야 함
    print(name,round(r['map']),round(r['boss']))
UNIQ=[
 ("Leopold's Applause",Z(pen=10,floor=-50),None,'원소 저항을 -50%까지 관통'),
 ("Maligaro's Virtuosity",Z(malig=1,cc=25,spd=5),None,'치명타 피해 보너스가 250%로 고정'),
 ("Killjoy",Z(cb=25),None,''),
 ("Ming's Heart",Z(exch=0.35),None,'피해의 35%를 추가 카오스 피해로 (평균값)'),
 ("Death Rush",Z(ons=0.9),Z(),'처치 시 맹공: 맵 가동률 90%, 보스 0% 가정'),
 ("The Taming",Z(incb=15,incm=10.5),None,'상태 이상 종류당 피해 증가: 평균 가정'),
 ("Whisper of the Brotherhood",Z(spd=7.5),None,''),
 ("Rondel of Fragility",Z(spd=10,cc=13.5,inc=25),None,''),
 ("The Vile Knight",Z(),Z(incb=117),'보스 60초 전투 평균 피해 117% 증가 가정'),
 ("Sandstorm Visage",Z(cw=10),None,'주변 적 치명타 약화 10중첩 가정'),
 ("Thrillsteel",Z(ons=1),None,'맹공 상시'),
 ("Crown of the Victor",Z(lvm=1,lvp=1),None,''),
 ("Atsak's Sight",Z(cc=35),None,''),
 ("Starkonja's Head",Z(cc=20),None,''),
 ("Ryslatha's Coil",Z(rys=1),None,'물리 최소 30% 감폭·최대 35% 증폭'),
 ("Mageblood",Z(spd=30,inc=60,cc=75),None,'유산: 은·유황·다이아몬드·비스무트 가정 (비스무트 저항 +135는 아이템 글에 없으면 계산에서 빠짐)'),
 ("Headhunter",Z(hh=0.5*(1.2*1.1)**2-0.5),Z(),'맵에서 가동률 50%, 속성 2개(피해 20%·속도 10%) 가정. 보스 0'),
 ("Hyrri's Ire",Z(ex=0.20),Z(ex=0.10),'추가 원소 피해: 맵 20%, 보스 10% 가정'),
 ("Perfidy",Z(dmul=0.10),None,'주변 적 위협: 받는 피해 10% 증가 가정'),
]
konm={i['refName']:i['name'] for i in its if i.get('namespace')=='UNIQUE'}
uq=[dict(en=e,ko=konm.get(e,e),map=nz(m),boss=nz(b if b is not None else m),note=n) for e,m,b,n in UNIQ]
prof=dict(id='assassin-dagger',name='어쌔신 쌍단검 (칼날 선회 + 그림자 공격)',model='assassin',version='가이드 v5a (2026-12-14)',
  weaponCat='weapon.dagger',offhand='weapon',base=nz(base),tiers=tiers,uniques=uq,
  refWeapon=dict(pmin=DAG[BASEN][0],pmax=DAG[BASEN][1],aps=DAG[BASEN][2],crit=DAG[BASEN][3],ele=DAG[BASEN][4]),
  notes=['패시브 113포인트·전직·주얼·보조 젬·정신력 버프는 가이드 v5 완성 상태로 고정하고 장비만 바꿔 비교합니다.',
         '단검 두 자루는 평균 수치로 계산합니다. 근접 스킬 레벨·음영 제한·어둠 최대치는 두 자루 합산입니다.',
         '점수는 맵(칼날 선회)과 보스(그림자 공격) 화력의 기하 평균입니다.',
         '화염·냉기·번개 한 종류만 올리는 옵션(피해 증가, 관통)은 원소 피해의 3분의 1에만 적용되는 것으로 계산합니다.',
         '정확도, 방어도·회피·에너지 보호막, 능력치 요구는 계산에 넣지 않습니다. 저항과 생명력은 합계와 목표 미달 여부로만 봅니다.'])
# ---- 캐릭터 분석용: 가이드 트리 노드, 필수 젬과 보조 젬
gk={}
for i in its:
    if i.get('namespace')=='GEM': gk.setdefault(i['refName'],i['name'])
def G(en,role,need,sup=()): return dict(en=en,ko=gk.get(en,en),role=role,need=need,supports=[dict(en=x,ko=gk.get(x,x)) for x in sup])
prof['treeNodes']=[x[0] for x in json.load(open('/mnt/project-files/assassin/src/v5a/order_v5.json'))['common']]
prof['gems']=[
 G('Whirling Blades','맵핑 주력',2,am.P['sup_wb']),
 G('Shadow Assault','보스 주력',2,am.P['sup_sa']),
 G('Eclipse','일식: 모델상 없으면 맵 화력 0.27배·보스 0.35배',2),
 G('Grim Bargain','어둠 공급(정신력 60): 맵 +69%, 보스 +50%',1),
 G('War Banner','정신력 30 버프',1),
 G('Attrition','정신력 30 버프(보스)',1),
 G('Elemental Conflux','정신력 60 버프',1),
 G('Shroud','연막: 은신 → 매복',1),
]
prof['ascend']=['Assassin']
json.dump(prof,open(OUT+'assassin.json','w',encoding='utf8'),ensure_ascii=False,indent=1)
# ---- C# 이식 검증용 벡터
import numpy as np
rng=np.random.default_rng(7); tv=[]
hi=json.load(open('/home/user/asn/hi.json'))
for i in range(300):
    s=add(base,hi['rm'] if i%2 else hi['rb'],hi['dg'])
    for k in ('ae','ap','spd','cc','cb','lvm','lvp','inc','incel','incph','incme','incp','incs','inca','pen','dark','shade','glory','wcb','life','res','incb','incm','cw','eflat','pflat','pp','was','wcc'):
        if rng.random()<0.5: s[k]+=float(rng.uniform(0,60 if k not in('lvm','lvp','shade') else 3))
    for k,hi_ in (('ex',0.3),('exch',0.3),('exph',0.2),('hh',0.5),('dmul',0.2)):
        if rng.random()<0.3: s[k]+=float(rng.uniform(0,hi_))
    for k in ('malig','rys','ons'):
        if rng.random()<0.15: s[k]=1.0
    if rng.random()<0.2: s['floor']=-50.0
    b=(float(rng.uniform(10,120)),float(rng.uniform(120,400)),float(rng.uniform(1.2,2.2)),float(rng.uniform(10,25)),float(rng.uniform(0,300)))
    s=Z(**nz(s)); tv.append(dict(s=nz(s),b=b,map=float(am.dps(s,'map',b)),boss=float(am.dps(s,'boss',b))))
json.dump(tv,open('/home/user/ga/tools/testvec.json','w'))
print('ok')
