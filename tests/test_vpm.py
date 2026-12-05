import copy, hashlib, importlib.util, json, pathlib, tempfile, unittest, zipfile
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
