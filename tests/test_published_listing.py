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
    def test_rejects_noncanonical_tag(self):
        for tag in ['0.21.0','v00.21.0','v1.0.0-01','v1.0.0+build','v1.0']:
            with self.subTest(tag=tag), self.assertRaises(ValueError):v.version_from_tag(tag)

if __name__=='__main__':unittest.main()
