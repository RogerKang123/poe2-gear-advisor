#!/bin/sh
# 리눅스에서 mono mcs + .NET Framework 4.8 참조 dll로 빌드 (윈도우 .NET Framework 4.x에서 실행됨)
R=${REFASM:-/tmp/refasm}
cd "$(dirname "$0")"
mcs -target:${1:-winexe} -platform:anycpu -optimize+ -codepage:utf8 -langversion:5 -nostdlib -noconfig \
 -r:$R/mscorlib.dll -r:$R/System.dll -r:$R/System.Core.dll -r:$R/System.Drawing.dll -r:$R/System.Windows.Forms.dll -r:$R/System.Web.Extensions.dll -r:$R/System.Xml.dll \
 -out:${2:-Poe2GearAdvisor.exe} -resource:../data/stats.tsv,stats.tsv -resource:../data/items.tsv,items.tsv -resource:../data/assassin.json,assassin.json -resource:../data/trans.tsv,trans.tsv \
 $(ls *.cs)
