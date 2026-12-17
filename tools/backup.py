"""Factory firmware: saves the settings page, the key table and the lighting. python backup.py <folder>"""
import sys,os,hashlib; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
from pad import Pad
p=Pad()
def stream(cmd,n):
    r=p.query(cmd,0,4,0,0,n>>8,n&255,frames=1+(n+30)//31)
    assert r and r[0][1]==cmd and (r[0][6]<<8|r[0][7])==n, r[:1]
    d=b''.join(x[1:] for x in r[1:]); assert len(d)>=n,(len(d),n,len(r)); return d[:n]
a=stream(4,0x200); b=stream(4,0x200); assert a==b
km=stream(2,0x80); light=p.query(3)[0]
out=sys.argv[1]
open(os.path.join(out,'factory-config-page-0x7600.bin'),'wb').write(a)
open(os.path.join(out,'factory-keymap-128.bin'),'wb').write(km)
open(os.path.join(out,'factory-lighting.bin'),'wb').write(light[4:14])
print('page matches keymap at 0x180:',a[0x180:]==km)
for i in range(0,512,16): print('%04x'%(0x7600+i),a[i:i+16].hex(' '))
print(hashlib.sha256(a).hexdigest())
