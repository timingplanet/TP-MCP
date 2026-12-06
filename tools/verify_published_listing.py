#!/usr/bin/env python3
"""Validate exact public release bytes, then generate a listing proposal. Never publishes."""
import argparse
import hashlib
import json
import pathlib
import re
import unicodedata
import zipfile
from urllib.parse import urlsplit
from build_vpm import make_listing
from prepare_release import LISTING, PREVIEW_LISTING, REPOSITORY

PACKAGE_ID = 'com.timingplanet.projectbridge'
MAX_ZIP = 128 * 1024 * 1024
MAX_EXPANDED = 256 * 1024 * 1024
TAG = re.compile(r'v(0|[1-9][0-9]{0,8})\.(0|[1-9][0-9]{0,8})\.(0|[1-9][0-9]{0,8})(?:-([0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?\Z')

def version_from_tag(tag):
    match = TAG.fullmatch(tag) if isinstance(tag, str) else None
    if not match or (match[4] and any(x.isdigit() and len(x)>1 and x[0]=='0' for x in match[4].split('.'))):
        raise ValueError('Expected canonical v-prefixed SemVer tag')
    return tag[1:]

def parse_tags(value, channel):
    """Accept one or several explicitly named, unique tags in a single channel."""
    if channel not in ('preview','stable') or not isinstance(value,str):
        raise ValueError('Unknown listing channel or invalid tags')
    tags=value.split()
    if not 1<=len(tags)<=12 or len(tags)!=len(set(tags)):
        raise ValueError('Provide 1–12 distinct space-separated release tags')
    for tag in tags:
        version=version_from_tag(tag)
        if (version.startswith('0.') or '-' in version)!=(channel=='preview'):
            raise ValueError('Release version does not belong to selected channel')
    return tags

def exact_url(actual, expected):
    if not isinstance(actual, str):
        return False
    a,b=urlsplit(actual),urlsplit(expected)
    # GitHub owner/repo case is insensitive; tag and filename must match exactly.
    aa,bb=a.path.split('/'),b.path.split('/')
    return (a.scheme=='https' and a.netloc.lower()=='github.com' and not a.query and not a.fragment
            and len(aa)==len(bb) and aa[:1]==bb[:1]
            and [x.lower() for x in aa[1:3]]==[x.lower() for x in bb[1:3]] and aa[3:]==bb[3:])

# A VPM package must extract consistently on case-insensitive Windows filesystems.
# Reject aliases rather than silently normalizing or rewriting published bytes.
WINDOWS_DEVICE = re.compile(r'(?:CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³])\Z', re.IGNORECASE)

def validate_entries(entries):
    files = set()
    directories = {}
    for entry in entries:
        name = entry.filename
        parts = name.split('/')
        if (entry.orig_filename != name or entry.is_dir()
                or ((entry.external_attr >> 16) & 0o170000) not in (0, 0o100000)
                or any(not part or part in ('.', '..') or part.endswith((' ', '.'))
                       or any(ord(c) < 32 or c in '<>:"\\|?*' for c in part)
                       or WINDOWS_DEVICE.fullmatch(part.split('.')[0].rstrip(' '))
                       for part in parts)):
            raise ValueError('Unexpected ZIP entry: '+repr(name))
        keys = [unicodedata.normalize('NFC', part).casefold() for part in parts]
        key = '/'.join(keys)
        if key in files or key in directories:
            raise ValueError('Conflicting ZIP entry: '+repr(name))
        for i in range(1, len(parts)):
            parent = '/'.join(keys[:i])
            spelling = '/'.join(parts[:i])
            if parent in files or (parent in directories and directories[parent] != spelling):
                raise ValueError('Conflicting ZIP directory: '+repr(name))
            directories[parent] = spelling
        files.add(key)

def verified_manifest(archive, metadata, tag, channel):
    version=version_from_tag(tag)
    if channel not in ('preview','stable'):
        raise ValueError('Unknown listing channel')
    preview=version.startswith('0.') or '-' in version
    if (channel=='preview')!=preview:
        raise ValueError('Release version does not belong to selected channel')
    if metadata.get('tag_name')!=tag or metadata.get('draft') is not False or not isinstance(metadata.get('prerelease'),bool):
        raise ValueError('Release metadata does not describe the requested published tag')
    if metadata['prerelease'] != preview:
        raise ValueError('GitHub prerelease flag must agree with the selected channel')
    name=PACKAGE_ID+'-'+version+'.zip'
    if archive.name!=name or not archive.is_file() or archive.is_symlink():
        raise ValueError('Expected exact package-root ZIP filename')
    expected=REPOSITORY+'/releases/download/'+tag+'/'+name
    assets=[x for x in metadata.get('assets',[]) if x.get('name')==name]
    if len(assets)!=1:
        raise ValueError('Expected exactly one matching uploaded release asset')
    asset=assets[0]
    if asset.get('state')!='uploaded' or not exact_url(asset.get('browser_download_url'),expected):
        raise ValueError('Release asset URL or upload state is invalid')
    size=archive.stat().st_size
    if not 0<size<=MAX_ZIP or asset.get('size')!=size:
        raise ValueError('Published asset size does not match local ZIP')
    digest=hashlib.sha256(archive.read_bytes()).hexdigest()
    if asset.get('digest')!='sha256:'+digest:
        raise ValueError('Published SHA-256 missing or mismatched')
    with zipfile.ZipFile(archive) as z:
        entries=z.infolist()
        names=[e.filename for e in entries]
        if len(names)!=len(set(names)) or names.count('package.json')!=1:
            raise ValueError('Duplicate entries or missing root package.json')
        if sum(e.file_size for e in entries)>MAX_EXPANDED:
            raise ValueError('Package expanded size exceeds limit')
        validate_entries(entries)
        if z.getinfo('package.json').file_size>65536 or z.testzip() is not None:
            raise ValueError('Invalid package archive')
        manifest=json.loads(z.read('package.json').decode('utf-8'))
    if manifest.get('name')!=PACKAGE_ID or manifest.get('version')!=version:
        raise ValueError('Package manifest identity differs from release')
    if not manifest.get('displayName') or not isinstance(manifest.get('author'),dict) or not manifest['author'].get('name'):
        raise ValueError('Missing required package metadata')
    return manifest,digest,expected

def proposal(archive, metadata, tag, channel, email, previous=None):
    manifest,digest,url=verified_manifest(archive,metadata,tag,channel)
    listing_url=PREVIEW_LISTING if channel=='preview' else LISTING
    if previous is not None:
        # A corrupted previous feed must not silently carry other packages or cross-channel versions.
        for package,entry in previous.get('packages',{}).items():
            if package!=PACKAGE_ID:
                raise ValueError('Unexpected package in TP-MCP listing')
            for version,row in entry['versions'].items():
                version_from_tag('v'+version)
                if (version.startswith('0.') or '-' in version)!=(channel=='preview'):
                    raise ValueError('Existing entry belongs to a different channel')
                expected=REPOSITORY+'/releases/download/v'+version+'/'+PACKAGE_ID+'-'+version+'.zip'
                if row.get('name')!=package or row.get('version')!=version or not exact_url(row.get('url'),expected) or not re.fullmatch(r'[0-9a-f]{64}',row.get('zipSHA256','')):
                    raise ValueError('Invalid existing listing entry')
    return make_listing(manifest,digest,listing_url,url,email,previous,channel=channel)

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--archive',type=pathlib.Path,required=True)
    p.add_argument('--metadata',type=pathlib.Path,required=True)
    p.add_argument('--tag',required=True)
    p.add_argument('--channel',choices=['preview','stable'],required=True)
    p.add_argument('--author-email',required=True)
    p.add_argument('--previous-listing',type=pathlib.Path)
    p.add_argument('--output',type=pathlib.Path,required=True)
    a=p.parse_args()
    try:
        if a.output.exists():
            raise ValueError('Use a new output path; existing listings are not overwritten')
        previous=json.loads(a.previous_listing.read_text(encoding='utf-8')) if a.previous_listing else None
        result=proposal(a.archive,json.loads(a.metadata.read_text(encoding='utf-8')),a.tag,a.channel,a.author_email,previous)
        a.output.parent.mkdir(parents=True,exist_ok=True)
        with a.output.open('x',encoding='utf-8',newline='\n') as f:
            json.dump(result,f,indent=2,ensure_ascii=False)
            f.write('\n')
        print('Verified published package bytes; proposal only: '+str(a.output))
    except (ValueError,OSError,KeyError,TypeError,zipfile.BadZipFile) as e:
        p.error(str(e))

if __name__=='__main__': main()
