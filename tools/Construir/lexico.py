"""Paso 1 del modelo: cruza wordfreq con Hunspell. Lee es_ES/en_US (.dic/.aff) de ./data y las listas de $MODELO; escribe data/lexico_bruto.tsv."""
import re,sys,os
from concurrent.futures import ProcessPoolExecutor
from wordfreq import iter_wordlist, zipf_frequency
W=re.compile(r"^[a-záéíóúüñç]+(?:'[a-z]+)?$")
H=None
def init():
    global H
    from spylls.hunspell import Dictionary
    H={'es':Dictionary.from_files('data/es_ES'),'en':Dictionary.from_files('data/en_US')}
def chk(ws):
    r=[]
    for w in ws:
        f=0
        if re.fullmatch(r"[a-záéíóúüñ]+",w):
            if H['es'].lookup(w): f|=1
            elif H['es'].lookup(w.capitalize()): f|=4
        if re.fullmatch(r"[a-z]+(?:'[a-z]+)?",w):
            if H['en'].lookup(w): f|=2
            elif H['en'].lookup(w.capitalize()): f|=4
        r.append(f)
    return r
def lines(p): return [l.strip() for l in open(p,encoding='utf8') if l.strip() and l[0]!='#']
if __name__=='__main__':
    words={}
    for lang in('es','en'):
        for w in iter_wordlist(lang,'large'):
            if W.match(w) and len(w)<=24:
                z=zipf_frequency(w,lang,'large')
                if z>=1.0: words.setdefault(w,None)
    M=os.environ['MODELO']+'/'
    tec={t.lower():t for t in lines(M+'tecnico.txt')}; col=set(lines(M+'coloquial.txt')); vul=set(lines(M+'vulgar.txt'))
    for t in list(tec)+list(col): words.setdefault(t,None)
    ws=[w for w in words if W.match(w)]
    ch=[ws[i:i+2000] for i in range(0,len(ws),2000)]
    with ProcessPoolExecutor(12,initializer=init) as ex: fl=[f for r in ex.map(chk,ch) for f in r]
    with open('data/lexico_bruto.tsv','w',encoding='utf8',newline='\n') as o:
        for w,f in zip(ws,fl):
            if w in tec: f|=8
            if w in col: f|=16
            if w in vul: f|=32
            c=tec.get(w,''); c='' if c==w else c
            o.write(f"{w}\t{zipf_frequency(w,'es','large'):.2f}\t{zipf_frequency(w,'en','large'):.2f}\t{f}\t{c}\n")
    print(len(ws),{b:sum(1 for f in fl if f&b) for b in(1,2,4)}, sum(1 for f in fl if f==0))
