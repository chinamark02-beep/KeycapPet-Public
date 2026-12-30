"""Build the offline, per-user Keycap Pet installer. Requires 32/64-bit Windows Python 3.12."""
import argparse
import ctypes
import hashlib
import json
import os
from pathlib import Path
import re
import struct
import subprocess
import uuid
import warnings

warnings.filterwarnings('ignore', category=DeprecationWarning, module=__name__)
import msilib as m
from msilib import schema, sequence

HERE = Path(__file__).resolve().parent
FAMILY = uuid.UUID('0d1893be-dcd6-49f7-aed5-c697d018cd43')
DEFAULT_VERSION = '1.16.1'


def guid(namespace, name):
    return '{'+str(uuid.uuid5(namespace, name)).upper()+'}'


def token(name):
    return hashlib.sha256(name.encode('utf8')).hexdigest()[:24]


def short_name(name, scope):
    if re.fullmatch(r'[A-Za-z0-9_]{1,8}(\.[A-Za-z0-9_]{1,3})?',name):
        return name
    stem='K'+token(scope)[:7].upper()
    suffix=Path(name).suffix.upper()[1:4]
    if suffix.isascii() and suffix.isalnum():
        stem+='.'+suffix
    return stem+'|'+name


def execute(db, sql):
    view=db.OpenView(sql)
    view.Execute(None)
    view.Close()


def msi_file_hash(path):
    # MsiFileHash stores the four signed 32-bit integers returned by this API.
    data=(ctypes.c_uint32*5)(20,0,0,0,0)
    err=ctypes.windll.msi.MsiGetFileHashW(str(path),0,ctypes.byref(data))
    if err:
        raise OSError(err,str(path))
    return struct.unpack('4i',bytes(data)[4:])


def msi_file_version(path):
    # CostFinalize compares the installed key file's actual PE version with
    # File.Version before RemoveExistingProducts removes the previous program.
    version=ctypes.create_unicode_buffer(32)
    size=ctypes.c_uint32(len(version))
    err=ctypes.windll.msi.MsiGetFileVersionW(str(path),version,ctypes.byref(size),None,None)
    if err==1006:  # ERROR_FILE_INVALID: the file has no version resource
        return None
    if err:
        raise OSError(err,str(path))
    return version.value or None


def set_codepage(path, outdir):
    dll=ctypes.windll.msi
    handle=ctypes.c_uint()
    err=dll.MsiOpenDatabaseW(str(path),ctypes.c_void_p(1),ctypes.byref(handle))
    if err: raise OSError(err,'MsiOpenDatabaseW')
    try:
        err=dll.MsiDatabaseImportW(handle,str(outdir),'codepage.idt')
        if err: raise OSError(err,'MsiDatabaseImportW')
        err=dll.MsiDatabaseCommit(handle)
        if err: raise OSError(err,'MsiDatabaseCommit')
    finally: dll.MsiCloseHandle(handle)


def build(payload, outdir, version=DEFAULT_VERSION):
    payload=payload.resolve()
    outdir=outdir.resolve()
    outdir.mkdir(parents=True,exist_ok=True)
    fields=version.split('.')
    if len(fields)!=3 or not all(x.isdigit() for x in fields) or any(int(x)>cap for x,cap in zip(fields,(255,255,65535))):
        raise ValueError('MSI version must be major.minor.build')
    if not (payload/'KeycapPet.exe').is_file():
        raise FileNotFoundError(payload/'KeycapPet.exe')
    family=FAMILY
    product=guid(family,'product:'+version)
    upgrade='{'+str(family).upper()+'}'
    product_name='键盘桌宠'
    msi=outdir/'KeycapPet.msi'
    db=m.init_database(str(msi),schema,'Keycap Pet',product,version,'Keycap Pet')
    # CP936 is explicit so the Chinese ARP entries and link names round-trip on English builds.
    (outdir/'codepage.idt').write_bytes(b'\r\n\r\n936\t_ForceCodepage\r\n')
    del db
    set_codepage(msi,outdir)
    db=m.OpenDatabase(str(msi),m.MSIDBOPEN_TRANSACT)
    execute(db,"UPDATE `Property` SET `Value` = '"+product_name+"' WHERE `Property` = 'ProductName'")
    execute(db,"UPDATE `Property` SET `Value` = '2052' WHERE `Property` = 'ProductLanguage'")
    si=db.GetSummaryInformation(20)
    si.SetProperty(m.PID_TEMPLATE,'Intel;2052')
    si.SetProperty(m.PID_WORDCOUNT,10)  # compressed media, non-elevating package
    si.SetProperty(m.PID_PAGECOUNT,405)
    si.SetProperty(m.PID_APPNAME,'Keycap Pet')
    si.Persist()
    del si
    props=[('UpgradeCode',upgrade),('INSTALLLEVEL','1'),('ARPNOMODIFY','1'),('ARPPRODUCTICON','KeycapPet.exe'),
           ('SecureCustomProperties','UPGRADEFOUND;NEWERFOUND'),('REBOOT','ReallySuppress')]
    m.add_data(db,'Property',props)
    m.add_data(db,'Icon',[('KeycapPet.exe',m.Binary(str(payload/'KeycapPet.exe')))])
    m.add_data(db,'Upgrade',[(upgrade,None,version,None,0,None,'UPGRADEFOUND'),
                             (upgrade,version,None,None,2,None,'NEWERFOUND')])
    m.add_data(db,'LaunchCondition',[('NOT NEWERFOUND','已安装更高版本的键盘桌宠。')])
    m.add_data(db,'Feature',[('Main',None,product_name,None,1,1,'INSTALLROOT',0)])
    dirs=[('TARGETDIR',None,'SourceDir'),('LocalAppDataFolder','TARGETDIR','.'),
          ('UserPrograms','LocalAppDataFolder','Programs'),('INSTALLROOT','UserPrograms','KEYCAPP|KeycapPet'),
          ('ProgramMenuFolder','TARGETDIR','.'),('MENUDIR','ProgramMenuFolder','KEYCAPP|键盘桌宠'),
          ('DesktopFolder','TARGETDIR','.'),('DESKDEST','DesktopFolder','.'),
          ('DataParent','LocalAppDataFolder','KEYCAPP|KeycapPet'),('CACHEFOLDER','DataParent','INSTCACH|InstallerCache')]
    files=sorted((p for p in payload.rglob('*') if p.is_file()),key=lambda p:p.relative_to(payload).as_posix().casefold())
    ids={'.':'INSTALLROOT'}
    for p in sorted({a for f in files for a in f.relative_to(payload).parents if a!=Path('.')},key=lambda a:(len(a.parts),a.as_posix())):
        rel=p.as_posix()
        ids[rel]='D'+token(rel)
        dirs.append((ids[rel],ids[p.parent.as_posix()],short_name(p.name,rel)))
    m.add_data(db,'Directory',dirs)
    cab=m.CAB('Payload')
    component_rows=[]
    feature_rows=[]
    file_rows=[]
    hash_rows=[]
    names=set()
    for i,p in enumerate(files,1):
        rel=p.relative_to(payload).as_posix()
        if rel.casefold() in names: raise ValueError('Case-insensitive file collision: '+rel)
        names.add(rel.casefold())
        if p.is_symlink() or p.is_junction(): raise ValueError('Package accepts regular files only: '+str(p))
        if p.stat().st_size>0x7fffffff: raise ValueError('MSI file exceeds 2 GB: '+str(p))
        key='AppExecutable' if rel=='KeycapPet.exe' else 'F'+token(rel)
        directory=ids[Path(rel).parent.as_posix()]
        c='C'+token(rel)
        component_rows.append((c,guid(family,'file:'+rel.casefold()),directory,0,None,key))
        feature_rows.append(('Main',c))
        cab.append(str(p),p.name,key)
        file_version=msi_file_version(p)
        file_rows.append((key,c,short_name(p.name,rel),p.stat().st_size,file_version,None,512,i))
        if not file_version:
            hash_rows.append((key,0,*msi_file_hash(p)))
    marker_path=r'Software\KeycapPet\Installer'
    component_rows.append(('ShellLinks',guid(family,'shell-links'),'MENUDIR',4,None,'InstalledMarker'))
    feature_rows.append(('Main','ShellLinks'))
    m.add_data(db,'Component',component_rows)
    m.add_data(db,'FeatureComponents',feature_rows)
    m.add_data(db,'File',file_rows)
    m.add_data(db,'MsiFileHash',hash_rows)
    m.add_data(db,'Registry',[('InstalledMarker',1,marker_path,'InstalledVersion',version,'ShellLinks')])
    m.add_data(db,'Shortcut',[
        ('DesktopPet','DESKDEST','KEYCAPP|键盘桌宠','ShellLinks','[#AppExecutable]',None,'键盘桌宠',None,None,None,1,'INSTALLROOT'),
        ('MenuPet','MENUDIR','KEYCAPP|键盘桌宠','ShellLinks','[#AppExecutable]',None,'键盘桌宠',None,None,None,1,'INSTALLROOT'),
        ('MenuRemove','MENUDIR','REMOVE|卸载键盘桌宠','ShellLinks','[SystemFolder]msiexec.exe','/x '+product,'卸载键盘桌宠',None,None,None,1,'INSTALLROOT')])
    cache_name=product.strip('{}').lower()+'.msi'
    m.add_data(db,'RemoveFile',[('RemoveCache','ShellLinks',short_name(cache_name,cache_name),'CACHEFOLDER',2),
                               ('RemoveEmptyCache','ShellLinks',None,'CACHEFOLDER',2),
                               ('RemoveEmptyMenu','ShellLinks',None,'MENUDIR',2)])
    m.add_tables(db,sequence)
    # Remove the old version inside the new transaction, before installing
    # new unversioned SVG/PNG assets. Windows Installer rolls back both on failure.
    execute(db,"UPDATE `InstallExecuteSequence` SET `Sequence` = 1501 WHERE `Action` = 'RemoveExistingProducts'")
    execute(db,"UPDATE `InstallExecuteSequence` SET `Sequence` = 450 WHERE `Action` = 'LaunchConditions'")
    execute(db,"UPDATE `InstallUISequence` SET `Sequence` = 450 WHERE `Action` = 'LaunchConditions'")
    cab.commit(db)
    db.Commit()
    del db
    cache_override=''
    settings={'Product':product,'Version':version,'CacheName':cache_name,'CacheOverride':cache_override,
              'MsiHash':hashlib.sha256(msi.read_bytes()).hexdigest()}
    cs='internal static class BuildInfo {\n'+''.join('internal const string '+k+' = '+json.dumps(v,ensure_ascii=True)+';\n' for k,v in settings.items())+'}\n'
    (outdir/'BuildInfo.cs').write_text(cs,encoding='utf8')
    compiler=Path(os.environ['WINDIR'])/'Microsoft.NET/Framework/v4.0.30319/csc.exe'
    exe=outdir/'KeycapPet-Setup.exe'
    cmd=[str(compiler),'/nologo','/utf8output','/codepage:65001','/platform:anycpu','/optimize+','/target:winexe',
         '/win32manifest:'+str(HERE/'setup.manifest'),'/out:'+str(exe),'/resource:'+str(msi)+',KeycapPet.msi',
         '/reference:System.Windows.Forms.dll','/reference:System.dll',str(HERE/'Setup.cs'),str(outdir/'BuildInfo.cs')]
    icon=payload/'keyboard.ico'
    if not icon.is_file(): icon=next(iter(payload.glob('*.ico')),None)
    if icon: cmd.insert(1,'/win32icon:'+str(icon))
    subprocess.run(cmd,check=True)
    return {'exe':str(exe),'msi':str(msi),'product':product,'files':len(files),'cache':cache_name}


if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--payload',type=Path,required=True)
    p.add_argument('--out',type=Path,default=HERE/'dist')
    p.add_argument('--version',default=DEFAULT_VERSION)
    a=p.parse_args()
    print(json.dumps(build(a.payload,a.out,a.version),ensure_ascii=False))
