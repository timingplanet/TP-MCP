#!/usr/bin/env python3
"""Build a deterministic package-root ZIP and optionally a VPM listing. No publishing."""
import argparse, copy, datetime, hashlib, json, pathlib, re, zipfile
from urllib.parse import urlsplit

ROOT = pathlib.Path(__file__).resolve().parents[1]
PACKAGE = ROOT / 'com.timingplanet.projectbridge'
REPO_ID = 'com.timingplanet.projectbridge.repository'

def https_url(value):
    u = urlsplit(value)
    if u.scheme != 'https' or not u.hostname or u.username or u.password or u.fragment or u.query or any(c.isspace() for c in value):
        raise ValueError('Use a public HTTPS URL without credentials, query or fragment: ' + value)
    return value

def archive_timestamp(version):
    """Preserve historical archives; use an explicit unique release date for new ZIPs.

    VPM extractors can restore ZIP modification times. Identical timestamps and
    equal-size source edits can defeat incremental Unity change detection.
    Do not use wall-clock build time: the same source must rebuild identically.
    """
    match = re.fullmatch(r'(\d+)\.(\d+)\.(\d+)(?:-[0-9A-Za-z.-]+)?', version)
    if not match:
        raise ValueError('Invalid package version for archive timestamp')
    if tuple(map(int, match.groups())) <= (1, 0, 1):
        return (1980, 1, 1, 0, 0, 0)
    stamps = json.loads((ROOT/'tools/archive-stamps.json').read_text(encoding='utf-8'))
    if version not in stamps:
        raise ValueError('Assign a unique release timestamp in tools/archive-stamps.json for '+version)
    parsed = {}
    for key, value in stamps.items():
        dt = datetime.datetime.strptime(value, '%Y-%m-%dT%H:%M:%SZ')
        if not 2020 <= dt.year <= 2099 or dt.second % 2:
            raise ValueError('Archive timestamp must use an even ZIP second in 2020–2099')
        parsed[key] = tuple(dt.timetuple()[:6])
    if len(set(parsed.values())) != len(parsed):
        raise ValueError('Release archive timestamps must be unique')
    return parsed[version]

def package_bytes(package, output):
    manifest = json.loads((package / 'package.json').read_text(encoding='utf-8'))
    name, version = manifest['name'], manifest['version']
    if name != 'com.timingplanet.projectbridge' or not re.fullmatch(r'\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?', version):
        raise ValueError('Unexpected package name or version')
    if any(f.is_symlink() for f in package.rglob('*')):
        raise ValueError('Refusing symlinks in release package')
    stamp = archive_timestamp(version)
    files = sorted(f for f in package.rglob('*') if f.is_file())
    for f in files:
        rel = f.relative_to(package)
        if any(part.startswith('.') or part in {'Library','Temp','Logs','__pycache__'} for part in rel.parts):
            raise ValueError('Unexpected package artifact: ' + str(rel))
    output.mkdir(parents=True, exist_ok=True)
    dest = output / f'{name}-{version}.zip'
    tmp = dest.with_suffix('.zip.tmp')
    try:
        with zipfile.ZipFile(tmp, 'w', compression=zipfile.ZIP_DEFLATED, compresslevel=9) as z:
            for f in files:
                info = zipfile.ZipInfo(f.relative_to(package).as_posix(), stamp)
                info.compress_type = zipfile.ZIP_DEFLATED
                info.external_attr = 0o100644 << 16
                z.writestr(info, f.read_bytes(), compress_type=zipfile.ZIP_DEFLATED, compresslevel=9)
        if dest.exists() and dest.read_bytes() != tmp.read_bytes():
            raise ValueError('Release ZIP already exists with different contents. Use a new output folder or bump version.')
        tmp.replace(dest)
    finally:
        if tmp.exists(): tmp.unlink()
    return manifest, dest, hashlib.sha256(dest.read_bytes()).hexdigest()

def make_listing(manifest, digest, listing_url, download_url, email, previous=None, *, channel=None):
    https_url(listing_url); https_url(download_url)
    if not urlsplit(download_url).path.lower().endswith('.zip'):
        raise ValueError('Download URL must point directly to the package ZIP')
    if not re.fullmatch(r'[^\s@]+@[^\s@]+\.[^\s@]+', email):
        raise ValueError('Provide a real maintainer contact email for publication')
    if not re.fullmatch(r'[0-9a-f]{64}', digest):
        raise ValueError('Expected lowercase SHA-256 digest')
    version=manifest['version']
    preview=version.startswith('0.') or '-' in version
    if channel not in (None,'preview','stable'):
        raise ValueError('Unknown listing channel')
    if channel=='stable' and preview:
        raise ValueError('Pre-1.0 and prerelease versions cannot enter the stable feed')
    if channel=='preview' and not preview:
        raise ValueError('Stable versions belong in the stable feed')
    repo_id=REPO_ID+'.preview' if channel=='preview' else REPO_ID
    name='TimingPlanet - TP-MCP (Preview)' if channel=='preview' else 'TimingPlanet - TP-MCP'
    listing = copy.deepcopy(previous) if previous is not None else {'name':name,'id':repo_id,'url':listing_url,'author':email,'packages':{}}
    if listing.get('id') != repo_id or listing.get('url') != listing_url or not isinstance(listing.get('packages'), dict):
        raise ValueError('Existing listing identity or URL does not match')
    release = copy.deepcopy(manifest)
    release['author']['email'] = email
    release['url'] = download_url
    release['zipSHA256'] = digest
    if channel is not None:
        release['changelogUrl']='https://github.com/timingplanet/TP-MCP/releases/tag/v'+version
    versions = listing['packages'].setdefault(release['name'], {'versions':{}})['versions']
    if release['version'] in versions and versions[release['version']] != release:
        raise ValueError('Published version differs; never silently replace an existing version')
    versions[release['version']] = release
    return listing

def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--output', type=pathlib.Path, default=ROOT / 'dist')
    p.add_argument('--listing-url'); p.add_argument('--download-url'); p.add_argument('--author-email')
    p.add_argument('--previous-listing', type=pathlib.Path)
    p.add_argument('--channel', choices=['preview','stable'], default='preview')
    a = p.parse_args()
    try:
        opts = [a.listing_url, a.download_url, a.author_email]
        if (any(opts) or a.previous_listing) and not all(opts): raise ValueError('Listing requires --listing-url, --download-url and --author-email')
        manifest, dest, digest = package_bytes(PACKAGE, a.output)
        print(f'{dest}\nSHA256 {digest}')
        if all(opts):
            index = a.output / 'index.json'
            previous_path = a.previous_listing or (index if index.exists() else None)
            previous = json.loads(previous_path.read_text(encoding='utf-8')) if previous_path else None
            listing = make_listing(manifest, digest, *opts, previous=previous, channel=a.channel)
            if index.exists() and previous_path != index:
                existing = json.loads(index.read_text(encoding='utf-8'))
                for package, entry in existing['packages'].items():
                    for version, release in entry['versions'].items():
                        if listing['packages'].get(package, {}).get('versions', {}).get(version) != release:
                            raise ValueError('Refusing to remove or change existing listed versions')
            temp = index.with_suffix('.json.tmp')
            temp.write_text(json.dumps(listing, indent=2, ensure_ascii=False)+'\n', encoding='utf-8')
            temp.replace(index)
            print(f'{index}\nNot published. Upload ZIP and host index at the supplied URLs.')
    except (ValueError, OSError, KeyError, TypeError) as e: p.error(str(e))

if __name__ == '__main__': main()
