"""Settings channel of the factory firmware (6D80:DC81). Read commands only.
python pad.py   prints version, lighting, key table and colour table"""
import ctypes as C, sys, time
from ctypes import wintypes as W
MATCH=('vid_6d80&pid_dc81&mi_00&col02',)
hid=C.WinDLL('hid'); sa=C.WinDLL('setupapi',use_last_error=True); k=C.WinDLL('kernel32',use_last_error=True)
class GUID(C.Structure): _fields_=[('a',W.DWORD),('b',W.WORD),('c',W.WORD),('d',C.c_ubyte*8)]
class DID(C.Structure): _fields_=[('cb',W.DWORD),('g',GUID),('f',W.DWORD),('r',C.c_void_p)]
class ATTR(C.Structure): _fields_=[('s',W.ULONG),('vid',W.USHORT),('pid',W.USHORT),('ver',W.USHORT)]
class OV(C.Structure): _fields_=[('i',C.c_void_p),('ih',C.c_void_p),('o',W.DWORD),('oh',W.DWORD),('e',C.c_void_p)]
sa.SetupDiGetClassDevsW.restype=C.c_void_p
k.CreateFileW.restype=C.c_void_p; k.CreateEventW.restype=C.c_void_p
for f in ('ReadFile','WriteFile'): getattr(k,f).argtypes=[C.c_void_p,C.c_void_p,W.DWORD,C.c_void_p,C.c_void_p]
k.GetOverlappedResult.argtypes=[C.c_void_p,C.c_void_p,C.POINTER(W.DWORD),W.BOOL]
k.WaitForSingleObject.argtypes=[C.c_void_p,W.DWORD]; k.CancelIoEx.argtypes=[C.c_void_p,C.c_void_p]; k.ResetEvent.argtypes=[C.c_void_p]
def paths():
    g=GUID(); hid.HidD_GetHidGuid(C.byref(g)); h=C.c_void_p(sa.SetupDiGetClassDevsW(C.byref(g),None,None,0x12)); i=0; r=[]
    while True:
        d=DID(); d.cb=C.sizeof(DID)
        if not sa.SetupDiEnumDeviceInterfaces(h,None,C.byref(g),i,C.byref(d)): return r
        i+=1; n=W.DWORD(); sa.SetupDiGetDeviceInterfaceDetailW(h,C.byref(d),None,0,C.byref(n),None)
        b=C.create_string_buffer(n.value); C.cast(b,C.POINTER(W.DWORD))[0]=8
        if sa.SetupDiGetDeviceInterfaceDetailW(h,C.byref(d),b,n,None,None):
            p=C.wstring_at(C.addressof(b)+4)
            if any(m in p.lower() for m in MATCH): r.append(p)
class Pad:
    ALLOWED={0x01,0x02,0x03,0x04,0x07}
    def __init__(s):
        p=paths(); assert len(p)==1,p
        s.f=k.CreateFileW(p[0],0xC0000000,3,None,3,0x40000000,None)
        assert s.f!=C.c_void_p(-1).value, C.get_last_error()
        a=ATTR(); a.s=C.sizeof(a); hid.HidD_GetAttributes(C.c_void_p(s.f),C.byref(a)); assert (a.vid,a.pid)==(0x6D80,0xDC81)
        s.ev=k.CreateEventW(None,True,False,None)
    def _io(s,fn,buf,ms):
        o=OV(); o.e=s.ev; k.ResetEvent(s.ev)
        if not fn(s.f,buf,len(buf),None,C.byref(o)) and C.get_last_error()!=997: raise OSError(C.get_last_error())
        n=W.DWORD()
        if k.WaitForSingleObject(s.ev,ms)!=0:
            k.CancelIoEx(s.f,C.byref(o)); k.GetOverlappedResult(s.f,C.byref(o),C.byref(n),True); return None
        if not k.GetOverlappedResult(s.f,C.byref(o),C.byref(n),False): raise OSError(C.get_last_error())
        return n.value
    def read(s,ms=500):
        b=C.create_string_buffer(32); n=s._io(k.ReadFile,b,ms); return None if n is None else b.raw[:n]
    def send(s,*p):
        assert p[0] in s.ALLOWED,'read commands only'
        b=C.create_string_buffer(bytes([2,*p]).ljust(32,b'\0'),32); assert s._io(k.WriteFile,b,1000)==32
    def query(s,*p,frames=1):
        while s.read(30): pass
        s.send(*p); r=[]
        while True:
            x=s.read(500)
            if x is None: return r
            r.append(x)
            if len(r)>frames+3: return r
if __name__=='__main__':
    p=Pad()
    for q,n in (((1,),1),((3,),1),((7,),1),((2,0,4,0,0,0,0x36),3),((4,0,4,0,0,0,0x2D),3)):
        print('>',bytes(q).hex(' '))
        for x in p.query(*q,frames=n): print('  <',x.hex(' '))
