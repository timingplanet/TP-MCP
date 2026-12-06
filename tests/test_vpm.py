import copy, hashlib, importlib.util, json, os, pathlib, shutil, subprocess, tempfile, unittest, zipfile
root = pathlib.Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('build_vpm', root/'tools/build_vpm.py')
vpm = importlib.util.module_from_spec(spec); spec.loader.exec_module(vpm)

class ReleaseTests(unittest.TestCase):
    def test_package_root_and_determinism(self):
        with tempfile.TemporaryDirectory() as tmp:
            out = pathlib.Path(tmp)
            m,z,h = vpm.package_bytes(vpm.PACKAGE,out)
            self.assertEqual(h,hashlib.sha256(z.read_bytes()).hexdigest())
            with zipfile.ZipFile(z) as archive:
                self.assertIsNone(archive.testzip())
                self.assertEqual(json.loads(archive.read('package.json')),m)
                self.assertEqual(set(archive.namelist()),{f.relative_to(vpm.PACKAGE).as_posix() for f in vpm.PACKAGE.rglob('*') if f.is_file()})
            self.assertEqual(vpm.package_bytes(vpm.PACKAGE,out)[2],h)
            z.write_bytes(b'changed')
            with self.assertRaises(ValueError): vpm.package_bytes(vpm.PACKAGE,out)
            self.assertEqual(z.read_bytes(),b'changed')
    def test_equal_size_source_update_changes_archive_metadata(self):
        with tempfile.TemporaryDirectory() as tmp:
            work=pathlib.Path(tmp)
            package=work/'package'
            package.mkdir()
            source=package/'Version.cs'
            manifest=package/'package.json'
            source.write_text('const string Version = "1.0.1";',encoding='utf-8')
            manifest.write_text(json.dumps({'name':'com.timingplanet.projectbridge','version':'1.0.1'}),encoding='utf-8')
            _,before,_=vpm.package_bytes(package,work/'before')
            version=json.loads((vpm.PACKAGE/'package.json').read_text(encoding='utf-8'))['version']
            # The test uses equal-size changes even when the current version has more digits.
            source.write_text('const string Version = "1.0.2";',encoding='utf-8')
            manifest.write_text(json.dumps({'name':'com.timingplanet.projectbridge','version':version}),encoding='utf-8')
            _,after,digest=vpm.package_bytes(package,work/'after')
            with zipfile.ZipFile(before) as a, zipfile.ZipFile(after) as b:
                old,new=a.getinfo('Version.cs'),b.getinfo('Version.cs')
                self.assertEqual(old.file_size,new.file_size)
                self.assertNotEqual(a.read(old),b.read(new))
                self.assertNotEqual(old.date_time,new.date_time)
                self.assertEqual(new.date_time,vpm.archive_timestamp(version))
            self.assertEqual(vpm.package_bytes(package,work/'after')[2],digest)
            if os.name=='nt':
                # Windows .NET ZIP extraction (a representative timestamp-preserving extractor).
                # Exercise the actual extracted files, not just archive metadata.
                powershell=shutil.which('powershell.exe')
                self.assertIsNotNone(powershell)
                env=dict(os.environ,TP_BEFORE=str(before),TP_AFTER=str(after),
                         TP_DEST=str(work/'extracted'))
                script=(
                    "$ErrorActionPreference='Stop'; Add-Type -AssemblyName System.IO.Compression.FileSystem; "
                    "[IO.Compression.ZipFile]::ExtractToDirectory($env:TP_BEFORE,$env:TP_DEST); "
                    "$p=Join-Path $env:TP_DEST 'Version.cs'; $old=(Get-Item $p).LastWriteTimeUtc.Ticks; "
                    "$size=(Get-Item $p).Length; Remove-Item -LiteralPath $env:TP_DEST -Recurse -Force; "
                    "[IO.Compression.ZipFile]::ExtractToDirectory($env:TP_AFTER,$env:TP_DEST); "
                    "if ((Get-Item $p).LastWriteTimeUtc.Ticks -eq $old) {throw 'Identical extracted timestamps'}; "
                    "if ((Get-Item $p).Length -ne $size) {throw 'Expected same file size'}")
                subprocess.run([powershell,'-NoProfile','-NonInteractive','-Command',script],
                               env=env,check=True,capture_output=True,timeout=30)

    def test_new_versions_require_committed_archive_timestamp(self):
        with self.assertRaises(ValueError):
            vpm.archive_timestamp('999.0.0')
        stamps=json.loads((root/'tools/archive-stamps.json').read_text(encoding='utf-8'))
        self.assertEqual(len(stamps),len({vpm.archive_timestamp(v) for v in stamps}))

    def test_listing_and_preservation(self):
        m=json.loads((vpm.PACKAGE/'package.json').read_text(encoding='utf-8')); old=copy.deepcopy(m); old['version']='0.7.0'
        base='https://example.invalid/index.json'; dl='https://example.invalid/bridge.zip'; email='maintainer@example.invalid'
        first=vpm.make_listing(old,'a'*64,base,dl,email)
        second=vpm.make_listing(m,'b'*64,base,dl,email,first)
        versions=second['packages'][m['name']]['versions']
        self.assertEqual(versions['0.7.0'],first['packages'][m['name']]['versions']['0.7.0'])
        self.assertEqual(versions[m['version']]['zipSHA256'],'b'*64)
        self.assertEqual(vpm.make_listing(m,'b'*64,base,dl,email,second),second)
        self.assertNotIn(m['version'],first['packages'][m['name']]['versions'])
        with self.assertRaises(ValueError): vpm.make_listing(m,'c'*64,base,dl,email,second)
        with self.assertRaises(ValueError): vpm.make_listing(m,'b'*64,'http://example.invalid/index.json',dl,email)
        with self.assertRaises(ValueError): vpm.make_listing(m,'b'*64,base,'https://example.invalid/release',email)
        with self.assertRaises(ValueError): vpm.make_listing(m,'b'*64,base,dl,'invalid')

if __name__ == '__main__': unittest.main()
