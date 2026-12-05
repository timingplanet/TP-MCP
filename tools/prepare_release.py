#!/usr/bin/env python3
"""Prepare release assets and optional VPM listing proposal. Never publishes."""
import argparse
import json
import pathlib
import re
from build_vpm import PACKAGE, ROOT, package_bytes, make_listing

REPOSITORY = 'https://github.com/TimingPlanet/TP-MCP'
LISTING = 'https://timingplanet.github.io/TP-MCP/index.json'
PREVIEW_LISTING = 'https://timingplanet.github.io/TP-MCP/preview/index.json'


def prepare(output, tag, email=None, previous=None, channel='preview'):
    manifest = json.loads((PACKAGE/'package.json').read_text(encoding='utf-8'))
    if not re.fullmatch(r'v\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?', tag) or tag != 'v'+manifest['version']:
        raise ValueError('Release tag must equal v + package.json version')
    if channel not in ('preview','stable'):
        raise ValueError('Unknown listing channel')
    if email and channel=='stable' and (manifest['version'].startswith('0.') or '-' in manifest['version']):
        raise ValueError('Pre-1.0 and prerelease versions cannot enter the stable feed')
    if email and channel=='preview' and not (manifest['version'].startswith('0.') or '-' in manifest['version']):
        raise ValueError('Stable versions belong in the stable feed')
    if previous and not email:
        raise ValueError('A maintainer contact is required to prepare a listing')
    old = json.loads(previous.read_text(encoding='utf-8')) if previous else None
    manifest, archive, digest = package_bytes(PACKAGE, output)
    (output/'SHA256SUMS.txt').write_text(f'{digest}  {archive.name}\n', encoding='ascii')
    if email:
        listing = make_listing(manifest,digest,PREVIEW_LISTING if channel=='preview' else LISTING,REPOSITORY+'/releases/download/'+tag+'/'+archive.name,email,old,channel=channel)
        target=output/'index.proposed.json'
        if target.exists():
            existing=json.loads(target.read_text(encoding='utf-8'))
            for package,entry in existing['packages'].items():
                for version,release in entry['versions'].items():
                    if listing['packages'].get(package,{}).get('versions',{}).get(version)!=release:
                        raise ValueError('Refusing to remove or change a proposed listed version')
        target.write_text(json.dumps(listing,indent=2)+'\n',encoding='utf-8')
    return archive,digest


def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--tag',required=True);p.add_argument('--output',type=pathlib.Path,default=ROOT/'release-staging');p.add_argument('--author-email');p.add_argument('--previous-listing',type=pathlib.Path)
    p.add_argument('--channel',choices=['preview','stable'],default='preview')
    a=p.parse_args()
    try:
        archive,digest=prepare(a.output,a.tag,a.author_email,a.previous_listing,a.channel)
        print(f'{archive}\nSHA256 {digest}\nPrepared locally only. Review before publication.')
    except (ValueError,OSError,KeyError,TypeError) as e:p.error(str(e))

if __name__=='__main__':main()
