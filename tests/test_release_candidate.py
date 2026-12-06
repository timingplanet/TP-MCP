import hashlib,json,pathlib,sys,tempfile,unittest,zipfile
ROOT=pathlib.Path(__file__).resolve().parents[1]
sys.path.insert(0,str(ROOT/'tools'))
from build_vpm import package_bytes
from verify_release_candidate import verify

class ReleaseCandidateTests(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.root=pathlib.Path(self.tmp.name)
        self.package=self.root/'package'
        self.package.mkdir()
        self.out=self.root/'out'
        (self.package/'package.json').write_text(json.dumps({'name':'com.timingplanet.projectbridge','version':'1.0.0'}),encoding='utf-8')
        (self.package/'README.md').write_text('original',encoding='utf-8')
        _,self.archive,_=package_bytes(self.package,self.out)
        self.checksum=self.out/'SHA256SUMS.txt'
        self.rehash()
    def rehash(self):
        self.checksum.write_bytes((hashlib.sha256(self.archive.read_bytes()).hexdigest()+'  '+self.archive.name+'\n').encode('ascii'))
    def test_exact_candidate(self):
        self.assertEqual(verify(self.out,self.package),'v1.0.0')
    def test_explicit_approved_tag(self):
        (self.package/'package.json').write_text(json.dumps({'name':'com.timingplanet.projectbridge','version':'1.0.1'}),encoding='utf-8')
        self.archive.unlink()
        _,self.archive,_=package_bytes(self.package,self.out)
        self.rehash()
        self.assertEqual(verify(self.out,self.package,expected_tag='v1.0.1'),'v1.0.1')
        with self.assertRaises(ValueError):verify(self.out,self.package)
    def test_bad_checksum_and_extra_file(self):
        self.checksum.write_bytes(b'wrong')
        with self.assertRaises(ValueError):verify(self.out,self.package)
        self.rehash()
        (self.out/'extra').write_text('unexpected')
        with self.assertRaises(ValueError):verify(self.out,self.package)
    def test_rehashed_modified_payload(self):
        with zipfile.ZipFile(self.archive,'w') as z:
            z.write(self.package/'package.json','package.json')
            z.writestr('README.md','modified')
        self.rehash()
        with self.assertRaises(ValueError):verify(self.out,self.package)
    def test_source_changed(self):
        (self.package/'README.md').write_text('changed',encoding='utf-8')
        with self.assertRaises(ValueError):verify(self.out,self.package)
    def test_other_preview_refused(self):
        (self.package/'package.json').write_text(json.dumps({'name':'com.timingplanet.projectbridge','version':'0.22.5'}),encoding='utf-8')
        with self.assertRaises(ValueError):verify(self.out,self.package)
    def test_other_stable_refused(self):
        (self.package/'package.json').write_text(json.dumps({'name':'com.timingplanet.projectbridge','version':'1.0.1'}),encoding='utf-8')
        with self.assertRaises(ValueError):verify(self.out,self.package)

if __name__=='__main__':unittest.main()
