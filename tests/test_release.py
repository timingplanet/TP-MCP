import hashlib,json,pathlib,sys,tempfile,unittest
ROOT=pathlib.Path(__file__).resolve().parents[1]
sys.path.insert(0,str(ROOT/'tools'))
import prepare_release as release
from build_vpm import PACKAGE,make_listing

class PrepareReleaseTests(unittest.TestCase):
    def test_tag_and_checksum(self):
        m=json.loads((PACKAGE/'package.json').read_text(encoding='utf-8'));tag='v'+m['version']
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
        preview=m['version'].startswith('0.') or '-' in m['version']
        channel='preview' if preview else 'stable'
        listing_url=release.PREVIEW_LISTING if preview else release.LISTING
        prior_version='0.8.0' if preview else ('1.0.1' if m['version']=='1.0.0' else '1.0.0')
        old=dict(m,version=prior_version)
        with tempfile.TemporaryDirectory() as d:
            out=pathlib.Path(d);prev=out/'previous.json'
            first=make_listing(old,'a'*64,listing_url,release.REPOSITORY+'/releases/download/v'+prior_version+'/old.zip',email,channel=channel)
            prev.write_text(json.dumps(first))
            z,h=release.prepare(out,tag,email,prev,channel=channel)
            result=json.loads((out/'index.proposed.json').read_text());versions=result['packages'][m['name']]['versions']
            self.assertEqual(versions[prior_version],first['packages'][m['name']]['versions'][prior_version])
            self.assertEqual(versions[m['version']]['url'],release.REPOSITORY+'/releases/download/'+tag+'/'+z.name)
            self.assertEqual(versions[m['version']]['zipSHA256'],h)
            self.assertEqual(result['url'],listing_url)
            self.assertEqual(result['id'].endswith('.preview'),preview)
            with self.assertRaises(ValueError):release.prepare(out,tag,email,channel=channel)

    def test_channel_guards(self):
        m=json.loads((PACKAGE/'package.json').read_text(encoding='utf-8'))
        email='maintainer@example.invalid'
        url=release.REPOSITORY+'/releases/download/v'+m['version']+'/package.zip'
        with tempfile.TemporaryDirectory() as d:
            out=pathlib.Path(d)
            with self.assertRaises(ValueError):
                release.prepare(out,'v'+m['version'],email,channel='stable' if (m['version'].startswith('0.') or '-' in m['version']) else 'preview')
            self.assertFalse(list(out.iterdir()))
            preview=dict(m,version='1.0.0-rc.1')
            stable=dict(m,version='1.0.0')
            listing=make_listing(stable,'a'*64,release.LISTING,url,email,channel='stable')
            with self.assertRaises(ValueError):
                make_listing(preview,'b'*64,release.LISTING,url,email,listing,channel='stable')
            with self.assertRaises(ValueError):
                make_listing(preview,'b'*64,release.PREVIEW_LISTING,url,email,listing,channel='preview')
            with self.assertRaises(ValueError):
                make_listing(stable,'a'*64,release.PREVIEW_LISTING,url,email,channel='preview')
            with self.assertRaises(ValueError):
                make_listing(preview,'wrong',release.PREVIEW_LISTING,url,email,channel='preview')

if __name__=='__main__':unittest.main()
