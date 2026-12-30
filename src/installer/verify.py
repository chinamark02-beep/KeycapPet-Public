"""Check the setup executable, embedded MSI and application files without installing."""
import argparse
import ctypes
import hashlib
import json
import os
from pathlib import Path
import struct
import subprocess
import tempfile

from build import HERE, token


def anycpu_flags(path):
    data=path.read_bytes()
    pe=struct.unpack_from('<I',data,60)[0]
    machine,sections=struct.unpack_from('<HH',data,pe+4)
    optional_size=struct.unpack_from('<H',data,pe+20)[0]
    optional=pe+24
    magic=struct.unpack_from('<H',data,optional)[0]
    table=optional+(96 if magic==0x10b else 112)
    cli=struct.unpack_from('<I',data,table+14*8)[0]
    for i in range(sections):
        off=optional+optional_size+i*40
        virtual_len,rva,raw_len,raw=struct.unpack_from('<IIII',data,off+8)
        if rva<=cli<rva+max(virtual_len,raw_len):
            return machine,struct.unpack_from('<I',data,raw+cli-rva+16)[0]
    raise ValueError('Managed CLI header absent: '+str(path))


def verify_release(outdir,payload):
    """Read the actual embedded MSI cabinet and compare every packaged byte."""
    if not __debug__:
        raise RuntimeError('Installer verification requires Python assertions. Run without -O or PYTHONOPTIMIZE.')
    exe=outdir if outdir.is_file() else outdir/'KeycapPet-Setup.exe'
    binary=exe.read_bytes()
    # A manifest resource is a length-prefixed blob in the managed PE.
    signature=b'\xd0\xcf\x11\xe0\xa1\xb1\x1a\xe1'
    pos=binary.find(signature)
    candidates=[]
    while pos!=-1:
        if pos>=4:
            length=struct.unpack_from('<I',binary,pos-4)[0]
            if length>=512 and length%512==0 and pos+length<=len(binary):
                candidates.append(binary[pos:pos+length])
        pos=binary.find(signature,pos+1)
    assert len(candidates)==1,'Could not identify a unique embedded Windows Installer database'
    package=candidates[0]
    if outdir.is_dir():
        assert package==(outdir/'KeycapPet.msi').read_bytes(),'Installer does not embed its MSI intact'
    for path in (exe,payload/'KeycapPet.exe',payload/'KeycapPet.Gallery.exe'):
        machine,flags=anycpu_flags(path)
        assert machine==0x14c and flags & 1 and not flags & 0x20002,('Not a neutral AnyCPU IL binary',path,machine,flags)
    with tempfile.TemporaryDirectory(prefix='verify-cab-',dir=HERE) as scratch:
        area=Path(scratch)
        msi=area/'embedded.msi'
        msi.write_bytes(package)
        cab=area/'payload.cab'
        dll=ctypes.windll.msi
        db,view,record=ctypes.c_uint(),ctypes.c_uint(),ctypes.c_uint()
        def check(code):
            if code: raise OSError(code,'Windows Installer database read')
        try:
            check(dll.MsiOpenDatabaseW(str(msi),None,ctypes.byref(db)))
            check(dll.MsiDatabaseOpenViewW(db,"SELECT `Data` FROM `_Streams` WHERE `Name`='Payload'",ctypes.byref(view)))
            check(dll.MsiViewExecute(view,0))
            check(dll.MsiViewFetch(view,ctypes.byref(record)))
            chunk=ctypes.create_string_buffer(65536)
            with cab.open('wb') as output:
                while True:
                    size=ctypes.c_uint32(len(chunk))
                    check(dll.MsiRecordReadStream(record,1,chunk,ctypes.byref(size)))
                    if size.value==0: break
                    output.write(chunk.raw[:size.value])
        finally:
            for handle in (record,view,db):
                if handle.value: dll.MsiCloseHandle(handle)
        unpack=area/'unpacked'
        unpack.mkdir()
        assert cab.read_bytes()[:4]==b'MSCF','MSI cabinet header missing'
        expansion=subprocess.run([str(Path(os.environ['WINDIR'])/'System32/expand.exe'),'-R',str(cab),'-F:*',str(unpack)],
                                 capture_output=True,check=False)
        assert expansion.returncode==0,'Windows Cabinet extraction failed'
        expected={('AppExecutable' if f.relative_to(payload).as_posix()=='KeycapPet.exe' else
                   'F'+token(f.relative_to(payload).as_posix())).lower():f for f in payload.rglob('*') if f.is_file()}
        found={f.name.lower():f for f in unpack.iterdir() if f.is_file()}
        assert found.keys()==expected.keys(),('Cabinet file list differs from application payload',found.keys()-expected.keys(),expected.keys()-found.keys(),expansion.stdout.decode('mbcs',errors='replace'))
        for key,file in expected.items():
            assert hashlib.sha256(found[key].read_bytes()).digest()==hashlib.sha256(file.read_bytes()).digest(),str(file)
    print(json.dumps({'installer_sha256':hashlib.sha256(binary).hexdigest(),'embedded_msi_sha256':hashlib.sha256(package).hexdigest(),
                      'cab_files':len(expected),'payload_hashes':'matched','any_cpu':['setup','application','gallery']},ensure_ascii=False))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--release', type=Path, required=True)
    parser.add_argument('--payload', type=Path, required=True)
    args = parser.parse_args()
    verify_release(args.release, args.payload)
