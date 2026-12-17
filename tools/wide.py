"""Factory firmware: reads the memory window 0x7600-0x7FFF. python wide.py <output.bin>"""
import sys,os; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
from pad import Pad
def wide(p,n=0xA00):
    r=p.query(4,0,4,0,0,n>>8,n&255,frames=1+(n+30)//31)
    assert r and r[0][1]==4 and (r[0][6]<<8|r[0][7])==n
    d=b''.join(x[1:] for x in r[1:]); assert len(d)>=n,(len(d),n); return d[:n]
if __name__=='__main__':
    p=Pad(); a=wide(p); assert a==wide(p),'two reads differ'
    open(sys.argv[1],'wb').write(a); print('saved',len(a),'bytes')
