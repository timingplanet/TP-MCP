#!/usr/bin/env python3
"""Verify a CI candidate against the checked-out package; no publishing."""
import argparse
import hashlib
import json
import pathlib
import zipfile
from build_vpm import PACKAGE
from verify_published_listing import MAX_ZIP, MAX_EXPANDED, validate_entries, version_from_tag

def verify(directory, package=PACKAGE):
    manifest = json.loads((package/'package.json').read_text(encoding='utf-8'))
    version = manifest['version']
    tag = 'v'+version
    version_from_tag(tag)
    if tag != 'v0.22.3':
        raise ValueError('Update and review the preview draft workflow and notes for this version')
    if not (version.startswith('0.') or '-' in version):
        raise ValueError('This workflow prepares previews only')
    if manifest['name'] != 'com.timingplanet.projectbridge':
        raise ValueError('Unexpected package identity')
    name = manifest['name']+'-'+version+'.zip'
    archive = directory/name
    checksum = directory/'SHA256SUMS.txt'
    if set(p.name for p in directory.iterdir()) != {name, checksum.name}:
        raise ValueError('Unexpected artifact contents')
    if any(p.is_symlink() or not p.is_file() for p in (archive, checksum)):
        raise ValueError('Expected regular artifact files')
    if not 0 < archive.stat().st_size <= MAX_ZIP or checksum.stat().st_size > 1024:
        raise ValueError('Unexpected artifact size')
    digest = hashlib.sha256(archive.read_bytes()).hexdigest()
    if checksum.read_bytes() != (digest+'  '+name+'\n').encode('ascii'):
        raise ValueError('Checksum mismatch')
    expected = {p.relative_to(package).as_posix():p for p in package.rglob('*') if p.is_file()}
    with zipfile.ZipFile(archive) as z:
        entries = z.infolist()
        validate_entries(entries)
        if sum(e.file_size for e in entries) > MAX_EXPANDED:
            raise ValueError('Expanded package too large')
        if set(z.namelist()) != set(expected):
            raise ValueError('Package file inventory differs from source')
        for entry in entries:
            source = expected[entry.filename]
            if source.is_symlink() or entry.file_size != source.stat().st_size or z.read(entry) != source.read_bytes():
                raise ValueError('Package differs from source: '+entry.filename)
    return tag

def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--directory', type=pathlib.Path, required=True)
    p.add_argument('--output', type=pathlib.Path, required=True)
    a = p.parse_args()
    try:
        tag = verify(a.directory)
        a.output.write_text(tag+'\n', encoding='ascii')
        print('Verified exact candidate for '+tag)
    except (ValueError, OSError, KeyError, TypeError, zipfile.BadZipFile) as e:
        p.error(str(e))

if __name__ == '__main__':
    main()
