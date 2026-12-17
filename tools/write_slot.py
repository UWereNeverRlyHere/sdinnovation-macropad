"""Factory firmware: changes one key and compares the memory. python write_slot.py <slot> <3 bytes in hex>
Example, Win+Space on the bottom left key: python write_slot.py 0 02082c"""
import sys,os,time; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
from pad import Pad
from wide import wide
KM=0x180; N=72   # 15 keys + 3 dials x 3 actions, 3 bytes each
slot=int(sys.argv[1]); entry=bytes.fromhex(sys.argv[2]); assert 0<=slot<24 and len(entry)==3 and entry[0] in(1,2,3,4)
p=Pad(); before=wide(p); assert before==wide(p)
t=bytearray(before[KM:KM+N])
assert all(t[i] in(1,2,3,4,5) for i in range(0,N,3)),'table does not look right'
print('slot',slot,bytes(t[slot*3:slot*3+3]).hex(' '),'->',entry.hex(' ')); t[slot*3:slot*3+3]=entry
def raw(b):
    import ctypes as C
    from pad import k
    x=C.create_string_buffer(bytes([2,*b]).ljust(32,b'\0'),32); assert p._io(k.WriteFile,x,1000)==32
while p.read(30): pass
raw([0x82,0,4,0,0,N>>8,N&255]); r=p.read(400); print('hdr ack',r and r.hex(' '))
for i in range(0,N,31):
    raw(t[i:i+31]); r=p.read(1000); print('data ack',i,r and r.hex(' '))
time.sleep(.3)
while (x:=p.read(100)): print('extra',x.hex(' '))
after=wide(p); exp=bytearray(before); exp[KM:KM+N]=t
d=[i for i in range(len(after)) if after[i]!=exp[i]]
print('changed bytes:',[(hex(0x7600+i),before[i],after[i]) for i in range(len(after)) if after[i]!=before[i]][:20])
print('VERIFY','OK' if not d else 'MISMATCH %d bytes, first %s'%(len(d),hex(0x7600+d[0])))
