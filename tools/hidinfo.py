"""Lists the HID collections of a device. python hidinfo.py vid_6d80"""
# Read-only: opens HID paths with access=0, never sends reports.
import ctypes as C, sys
from ctypes import wintypes as W
want=[w.lower() for w in sys.argv[1:]]
hid=C.WinDLL('hid'); sa=C.WinDLL('setupapi',use_last_error=True); k=C.WinDLL('kernel32',use_last_error=True)
class GUID(C.Structure): _fields_=[('a',W.DWORD),('b',W.WORD),('c',W.WORD),('d',C.c_ubyte*8)]
class DID(C.Structure): _fields_=[('cb',W.DWORD),('g',GUID),('f',W.DWORD),('r',C.c_void_p)]
class ATTR(C.Structure): _fields_=[('s',W.ULONG),('vid',W.USHORT),('pid',W.USHORT),('ver',W.USHORT)]
class CAPS(C.Structure): _fields_=[(n,W.USHORT) for n in 'usage page inlen outlen featlen'.split()]+[('res',W.USHORT*17)]+[(n,W.USHORT) for n in 'nodes ib iv id ob ov od fb fv fd'.split()]
class RNG(C.Structure): _fields_=[(n,W.USHORT) for n in 'umin umax smin smax dmin dmax dimin dimax'.split()]
class BC(C.Structure): _fields_=[('page',W.USHORT),('rid',C.c_ubyte),('alias',C.c_ubyte),('bf',W.USHORT),('lc',W.USHORT),('lu',W.USHORT),('lup',W.USHORT),('isr',C.c_ubyte),('issr',C.c_ubyte),('isdr',C.c_ubyte),('isabs',C.c_ubyte),('rc',W.USHORT),('r2',W.USHORT),('res',W.ULONG*9),('r',RNG)]
class VC(C.Structure): _fields_=[('page',W.USHORT),('rid',C.c_ubyte),('alias',C.c_ubyte),('bf',W.USHORT),('lc',W.USHORT),('lu',W.USHORT),('lup',W.USHORT),('isr',C.c_ubyte),('issr',C.c_ubyte),('isdr',C.c_ubyte),('isabs',C.c_ubyte),('hasnull',C.c_ubyte),('rsv',C.c_ubyte),('bits',W.USHORT),('rc',W.USHORT),('r2',W.USHORT*5),('ue',W.ULONG),('u',W.ULONG),('lmin',W.LONG),('lmax',W.LONG),('pmin',W.LONG),('pmax',W.LONG),('r',RNG)]
assert C.sizeof(BC)==72 and C.sizeof(VC)==72 and C.sizeof(CAPS)==64
g=GUID(); hid.HidD_GetHidGuid(C.byref(g))
sa.SetupDiGetClassDevsW.restype=C.c_void_p; k.CreateFileW.restype=C.c_void_p
h=C.c_void_p(sa.SetupDiGetClassDevsW(C.byref(g),None,None,0x12))
i=0
while True:
    d=DID(); d.cb=C.sizeof(DID)
    if not sa.SetupDiEnumDeviceInterfaces(h,None,C.byref(g),i,C.byref(d)): break
    i+=1; n=W.DWORD(); sa.SetupDiGetDeviceInterfaceDetailW(h,C.byref(d),None,0,C.byref(n),None)
    b=C.create_string_buffer(n.value); C.cast(b,C.POINTER(W.DWORD))[0]=8
    if not sa.SetupDiGetDeviceInterfaceDetailW(h,C.byref(d),b,n,None,None): continue
    p=C.wstring_at(C.addressof(b)+4)
    if not any(w in p.lower() for w in want): continue
    print('\n'+p); f=C.c_void_p(k.CreateFileW(p,0,3,None,3,0,None))
    if f.value==C.c_void_p(-1).value: print('  open err',C.get_last_error()); continue
    a=ATTR(); a.s=C.sizeof(a); hid.HidD_GetAttributes(f,C.byref(a)); s=[]
    for fn in ('Manufacturer','Product','SerialNumber'):
        t=C.create_unicode_buffer(127); s.append(t.value if getattr(hid,f'HidD_Get{fn}String')(f,t,254) else None)
    print('  ver %04x strings %s'%(a.ver,s)); pp=C.c_void_p(); 
    if not hid.HidD_GetPreparsedData(f,C.byref(pp)): print('  no ppd'); continue
    c=CAPS(); hid.HidP_GetCaps(pp,C.byref(c))
    print('  usage %04x:%04x in=%d out=%d feat=%d'%(c.page,c.usage,c.inlen,c.outlen,c.featlen))
    for t,nm,nb,nv in((0,'IN',c.ib,c.iv),(1,'OUT',c.ob,c.ov),(2,'FEAT',c.fb,c.fv)):
        if nb:
            A=(BC*nb)(); m=W.USHORT(nb); hid.HidP_GetButtonCaps(t,A,C.byref(m),pp)
            for x in A[:m.value]: print('   %s btn rid=%d page=%04x usage=%04x-%04x count=%d'%(nm,x.rid,x.page,x.r.umin,x.r.umax if x.isr else x.r.umin,x.rc))
        if nv:
            A=(VC*nv)(); m=W.USHORT(nv); hid.HidP_GetValueCaps(t,A,C.byref(m),pp)
            for x in A[:m.value]: print('   %s val rid=%d page=%04x usage=%04x-%04x %dbit x%d'%(nm,x.rid,x.page,x.r.umin,x.r.umax if x.isr else x.r.umin,x.bits,x.rc))
    hid.HidD_FreePreparsedData(pp); k.CloseHandle(f)
