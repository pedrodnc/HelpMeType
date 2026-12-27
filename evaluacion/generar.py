"""Genera los conjuntos de evaluación (JSONL: conjunto, entrada[], esperado[]).
Uso: python generar.py <spa_sentences.tsv> <eng_sentences.tsv> <lexico_bruto.tsv>
Las frases de Tatoeba NO se usan para entrenar el modelo de lenguaje."""
import sys,random,re,json,unicodedata,os
AQUI=os.path.dirname(os.path.abspath(__file__))
# FILAS="azertyuiop,qsdfghjklm,wxcvbn" y SALIDA=<carpeta> permiten generar otra distribución.
FILAS=os.environ.get('FILAS','qwertyuiop,asdfghjklñ,zxcvbnm').split(',')
POS={c:(i+[0,.25,.75][j],j) for j,f in enumerate(FILAS) for i,c in enumerate(f) if c!=' '}
VEC={a:[b for b in POS if b!=a and abs(POS[a][1]-POS[b][1])<=1 and abs(POS[a][0]-POS[b][0])<=1.05] for a in POS}
def sin(s): return ''.join(c for c in unicodedata.normalize('NFD',s) if c!='\u0301')
def sint(s): return unicodedata.normalize('NFC',sin(s))
def error(w,r):
    n=r.choices([1,2,3],[75,20,5])[0]
    if len(w)<5: n=1
    for _ in range(n):
        t=r.choices(['ins','dup','sub','tra','omi'],[55,15,15,7,8])[0]; i=r.randrange(len(w)); c=sint(w[i].lower())
        if c not in VEC: continue
        if t=='ins': p=i+r.randint(0,1); w=w[:p]+r.choice(VEC[c])+w[p:]
        elif t=='dup': w=w[:i]+w[i].lower()+w[i:] if i else w[0]+w[0].lower()+w[1:]
        elif t=='sub': w=w[:i]+r.choice(VEC[c])+w[i+1:]
        elif t=='tra' and i+1<len(w): w=w[:i]+w[i+1]+w[i]+w[i+2:]
        elif t=='omi' and len(w)>3: w=w[:i]+w[i+1:]
    return w
def main():
    r=random.Random(20261227); ok={}
    for l in open(sys.argv[3],encoding='utf8'):
        p=l.rstrip('\n').split('\t'); ok[p[0]]=(float(p[1]),float(p[2]),int(p[3]))
    def frases(ruta,bit,n):
        v=[]; vistas=set()
        for l in open(ruta,encoding='utf8'):
            s=l.rstrip('\n').split('\t')[2]
            t=re.findall(r"[^\W\d_]+(?:'[a-z]+)?",s)
            k=' '.join(t).lower()
            if 4<=len(t)<=16 and k not in vistas and all((ok.get(x.lower(),(0,0,0))[2]&(bit|4)) for x in t): vistas.add(k); v.append(t)
        r.shuffle(v); return v[:n]
    es=frases(sys.argv[1],1,4000); en=frases(sys.argv[2],2,2000)
    tec=[l.split() for l in open(AQUI+'/frases_tecnicas.txt',encoding='utf8') if l.strip() and l[0]!='#']
    out={'dev':[],'test':[]}
    def add(part,c,a,b): out[part].append({'conjunto':c,'entrada':a,'esperado':b})
    def ruido(t): return [error(w,r) if len(w)>=3 and w.isalpha() and r.random()<.25 else w for w in t]
    for part,E,N in(('dev',es[:2000],en[:1000]),('test',es[2000:],en[1000:])):
        for t in E[:1000]: add(part,'es_erratas',ruido(t),t)
        for t in E[1000:]: add(part,'es_limpio',t,t)
        for t in E[1000:]:
            if any(sint(w)!=w for w in t): add(part,'es_sin_tildes',[sint(w) for w in t],t)
        for t in N[:500]: add(part,'en_erratas',ruido(t),t)
        for t in N[500:]: add(part,'en_limpio',t,t)
    # Frases técnicas: mitad para ajustar, mitad reservada.
    for i,t in enumerate(tec):
        part='dev' if i%2==0 else 'test'
        add(part,'tec_limpio',t,t)
        for _ in range(8): add(part,'tec_erratas',ruido(t),t)
    for k,v in out.items():
        with open(f"{os.environ.get('SALIDA',AQUI)}/{k}.jsonl",'w',encoding='utf8',newline='\n') as o:
            for x in v: o.write(json.dumps(x,ensure_ascii=False)+'\n')
        print(k,len(v),sum(len(x['entrada']) for x in v))
if __name__=='__main__': main()
