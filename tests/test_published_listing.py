import copy,hashlib,json,pathlib,sys,tempfile,unittest,zipfile
ROOT=pathlib.Path(__file__).resolve().parents[1]
sys.path.insert(0,str(ROOT/'tools'))
import verify_published_listing as v
from prepare_release import REPOSITORY,PREVIEW_LISTING,LISTING
from build_vpm import make_listing

class PublishedListingTests(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.tag='v0.21.0'
        self.manifest={'name':v.PACKAGE_ID,'version':'0.21.0','displayName':'TP-MCP','author':{'name':'TimingPlanet'}}
        self.archive=pathlib.Path(self.tmp.name)/(v.PACKAGE_ID+'-0.21.0.zip')
        self.email='maintainer@example.invalid'
        self.write_zip()
    def write_zip(self, extra=None):
        with zipfile.ZipFile(self.archive,'w') as z:
            z.writestr('package.json',json.dumps(self.manifest))
            if extra: z.writestr(extra,'data')
        self.digest=hashlib.sha256(self.archive.read_bytes()).hexdigest()
        self.metadata={'tag_name':self.tag,'draft':False,'prerelease':True,'assets':[{
            'name':self.archive.name,'state':'uploaded','size':self.archive.stat().st_size,
            'digest':'sha256:'+self.digest,'browser_download_url':REPOSITORY+'/releases/download/'+self.tag+'/'+self.archive.name}]}
    def propose(self, previous=None):
        return v.proposal(self.archive,self.metadata,self.tag,'preview',self.email,previous)
    def test_published_bytes_and_idempotence(self):
        result=self.propose()
        row=result['packages'][v.PACKAGE_ID]['versions']['0.21.0']
        self.assertEqual(row['zipSHA256'],self.digest)
        self.assertEqual(result['url'],PREVIEW_LISTING)
        self.assertEqual(self.propose(result),result)
    def test_rejects_draft_wrong_tag_flag_size_hash_and_url(self):
        baseline=copy.deepcopy(self.metadata)
        for key,value in [('draft',True),('tag_name','v0.20.1'),('prerelease',False)]:
            self.metadata=copy.deepcopy(baseline);self.metadata[key]=value
            with self.subTest(key=key), self.assertRaises(ValueError):self.propose()
        for key,value in [('digest',None),('digest','sha256:'+'f'*64),('size',1),('state','new'),('browser_download_url','https://example.invalid/evil.zip'),('browser_download_url',baseline['assets'][0]['browser_download_url']+'?token=x')]:
            self.metadata=copy.deepcopy(baseline);self.metadata['assets'][0][key]=value
            with self.subTest(key=key), self.assertRaises(ValueError):self.propose()
    def test_rejects_wrong_manifest_and_traversal(self):
        self.manifest['version']='0.20.1';self.write_zip()
        with self.assertRaises(ValueError):self.propose()
        self.manifest['version']='0.21.0';self.write_zip('../escape')
        with self.assertRaises(ValueError):self.propose()
    def test_rejects_windows_aliases_and_nonregular_entries(self):
        invalid = ['Editor/CON.cs', 'Editor/LPT¹.txt', 'Editor/bad?.cs',
                   'Editor/trailing. ', 'Editor//x.cs', 'Editor/./x.cs',
                   '/absolute.cs', 'Editor\\x.cs', 'Editor/bad\x01.cs']
        for name in invalid:
            with self.subTest(name=name), self.assertRaises(ValueError):
                v.validate_entries([zipfile.ZipInfo(name)])
        symlink=zipfile.ZipInfo('Editor/link')
        symlink.external_attr=0o120777 << 16
        with self.assertRaises(ValueError):v.validate_entries([symlink])

    def test_rejects_cross_platform_collisions_in_both_orders(self):
        pairs=[('Editor/X.cs','editor/x.cs'), ('Editor/X.cs','editor/Y.cs'),
               ('Editor','Editor/X.cs'), ('Editor/caf\u00e9.cs','Editor/cafe\u0301.cs')]
        for pair in pairs:
            for names in (pair,pair[::-1]):
                with self.subTest(names=names), self.assertRaises(ValueError):
                    v.validate_entries([zipfile.ZipInfo(n) for n in names])
        v.validate_entries([zipfile.ZipInfo(n) for n in ('package.json','Editor/X.cs','Editor/Y.cs')])
        self.write_zip('Package.json')
        with self.assertRaises(ValueError):self.propose()

    def test_preserves_previous_and_rejects_pollution(self):
        old=dict(self.manifest,version='0.20.1')
        url=REPOSITORY+'/releases/download/v0.20.1/'+v.PACKAGE_ID+'-0.20.1.zip'
        first=make_listing(old,'a'*64,PREVIEW_LISTING,url,self.email,channel='preview')
        result=self.propose(first)
        self.assertEqual(result['packages'][v.PACKAGE_ID]['versions']['0.20.1'],first['packages'][v.PACKAGE_ID]['versions']['0.20.1'])
        polluted=copy.deepcopy(first)
        polluted['packages'][v.PACKAGE_ID]['versions']['1.0.0']=dict(old,version='1.0.0')
        with self.assertRaises(ValueError):self.propose(polluted)
        with self.assertRaises(ValueError):v.proposal(self.archive,self.metadata,self.tag,'stable',self.email)
    def test_batch_tag_validation(self):
        tags='v0.20.1 v0.21.0 v0.22.3'
        self.assertEqual(v.parse_tags(tags,'preview'),tags.split())
        self.assertEqual(v.parse_tags('v1.0.0','stable'),['v1.0.0'])
        self.assertEqual(v.parse_tags('v1.0.0-rc.1','preview'),['v1.0.0-rc.1'])
        for value,channel in [('', 'preview'), ('v0.21.0 v0.21.0','preview'),
                              ('v0.21.0 v1.0.0','preview'), ('v0.22.3','stable'),
                              ('v1.0.0-rc.1','stable'), ('v0.22.3;echo','preview'),
                              ('v0.22.3','other'), (' '.join('v0.0.'+str(i) for i in range(13)),'preview')]:
            with self.subTest(value=value,channel=channel), self.assertRaises(ValueError):
                v.parse_tags(value,channel)
    def test_rejects_noncanonical_tag(self):
        for tag in ['0.21.0','v00.21.0','v1.0.0-01','v1.0.0+build','v1.0']:
            with self.subTest(tag=tag), self.assertRaises(ValueError):v.version_from_tag(tag)

if __name__=='__main__':unittest.main()
