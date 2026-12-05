import hashlib,json,pathlib,sys,tempfile,unittest
ROOT=pathlib.Path(__file__).resolve().parents[1]
sys.path.insert(0,str(ROOT/'tools'))
import prepare_release as release
from build_vpm import PACKAGE,make_listing

class PrepareReleaseTests(unittest.TestCase):
    def test_tag_and_checksum(self):
        m=json.loads((PACKAGE/'package.json').read_text());tag='v'+m['version']
        with tempfile.TemporaryDirectory() as d:
            out=pathlib.Path(d)
            with self.assertRaises(ValueError):release.prepare(out,'v99.99.99')
            self.assertFalse(list(out.iterdir()))
            z,h=release.prepare(out,tag)
            self.assertEqual(h,hashlib.sha256(z.read_bytes()).hexdigest())
            self.assertEqual((out/'SHA256SUMS.txt').read_text(),f'{h}  {z.name}\n')
            self.assertFalse((out/'index.proposed.json').exists())
    def test_listing_keeps_previous_and_exact_url(self):
        m=json.loads((PACKAGE/'package.json').read_text());tag='v'+m['version'];email='maintainer@example.invalid'
        old=dict(m,version='0.8.0')
        with tempfile.TemporaryDirectory() as d:
            out=pathlib.Path(d);prev=out/'previous.json'
            first=make_listing(old,'a'*64,release.LISTING,release.REPOSITORY+'/releases/download/v0.8.0/old.zip',email)
            prev.write_text(json.dumps(first))
            z,h=release.prepare(out,tag,email,prev)
            result=json.loads((out/'index.proposed.json').read_text());versions=result['packages'][m['name']]['versions']
            self.assertEqual(versions['0.8.0'],first['packages'][m['name']]['versions']['0.8.0'])
            self.assertEqual(versions[m['version']]['url'],release.REPOSITORY+'/releases/download/'+tag+'/'+z.name)
            self.assertEqual(versions[m['version']]['zipSHA256'],h)
            with self.assertRaises(ValueError):release.prepare(out,tag,email)

if __name__=='__main__':unittest.main()
