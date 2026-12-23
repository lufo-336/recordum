#!/usr/bin/env python3
"""Aggiunge, cambia o toglie stringhe nei tre file delle risorse, tutti insieme.

    python3 tools/strings.py <file.tsv>     righe: chiave<TAB>inglese<TAB>italiano   ·   "-chiave" la toglie   ·   "#" commento

L'accessor in Strings.Designer.cs e' la chiave coi punti cambiati in "_"; se la chiave ne ha gia' uno, resta quello."""
import os, re, sys
from xml.sax.saxutils import escape
R=os.path.join(os.path.dirname(os.path.abspath(__file__)),'..','src','Recordum.Presentation','Resources','')
FILES={'en':R+'Strings.resx','it':R+'Strings.it.resx'}
DES=R+'Strings.Designer.cs'
def rd(p):
    b=open(p,'rb').read(); bom=b.startswith(b'\xef\xbb\xbf'); t=b.decode('utf-8-sig'); return t,bom,('\r\n' if '\r\n' in t else '\n')
def wr(p,t,bom): open(p,'wb').write((b'\xef\xbb\xbf' if bom else b'')+t.encode('utf-8'))
if len(sys.argv)!=2: sys.exit(__doc__)
rows=[l.rstrip('\n') for l in open(sys.argv[1],encoding='utf-8') if l.strip() and not l.startswith('#')]
adds=[r.split('\t') for r in rows if not r.startswith('-')]; dels=[r[1:].strip() for r in rows if r.startswith('-')]
for a in adds:
    if len(a)!=3: sys.exit(f'riga malformata: {a}')
esc=lambda s: escape(s,{'"':'&quot;'})
for lang,p in FILES.items():
    t,bom,nl=rd(p); n=c=d=0
    for a in adds:
        v=esc(a[1] if lang=='en' else a[2]); k=re.escape(a[0])
        pat=re.compile(r'(<data name="'+k+r'"[^>]*>\s*<value>)(.*?)(</value>)',re.S)
        if pat.search(t): t=pat.sub(lambda m:m.group(1)+v+m.group(3),t,count=1); c+=1
        else:
            t=t.replace('</root>',f'  <data name="{a[0]}" xml:space="preserve">{nl}    <value>{v}</value>{nl}  </data>{nl}</root>'); n+=1
    for k in dels:
        t,x=re.subn(r'[ \t]*<data name="'+re.escape(k)+r'"[^>]*>.*?</data>\r?\n','',t,flags=re.S); d+=x
        if x!=1: sys.exit(f'{p}: {k} tolta {x} volte')
    wr(p,t,bom); print(os.path.basename(p),f'+{n} ~{c} -{d}')
t,bom,nl=rd(DES); n=d=0
anchor='    private static string Get(string name)'
for a in adds:
    prop=a[0].replace('.','_')
    if f'Get("{a[0]}")' not in t:
        t=t.replace(anchor,f'    public static string {prop} => Get("{a[0]}");{nl}{anchor}'); n+=1
for k in dels:
    t,x=re.subn(r'    public static string \w+ => Get\("'+re.escape(k)+r'"\);\r?\n','',t); d+=x
    if x!=1: sys.exit(f'Designer: {k} tolto {x} volte')
wr(DES,t,bom); print('Strings.Designer.cs',f'+{n} -{d}')
