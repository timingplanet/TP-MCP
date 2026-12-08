# TP-MCP release and distribution

Repository: https://github.com/timingplanet/TP-MCP. v0.20.1, v0.21.0, v0.22.3 and v1.0.0-rc.1 are published GitHub previews. Preserve the legacy package ID `com.timingplanet.projectbridge`.

## Public release notes

Write for users who have no knowledge of internal test projects or development discussions. Summarize user-facing benefits, group features and fixes clearly, and preserve API names, requirements, safety boundaries and known limitations. Use client-neutral upgrade instructions unless a change is genuinely client-specific. Describe validation by its scope (source CI, Unity compilation, live editor or runtime testing); do not imply untested behavior is verified. Keep internal project names and issue identifiers out of public notes. Editing release text must not replace published assets or move tags.

## Release assets

1. Review release gates and merge approved changes. Source version and server version must match. Never commit Unity project data, credentials, caches, generated ZIPs or private configuration.
2. Use the successful **Validate TP-MCP source** push workflow on the exact final commit. Download the Linux job's `tp-mcp-package-<sha>` artifact containing the package-root ZIP and SHA256SUMS.txt. Alternatively run Prepare TP-MCP release for that commit and matching tag, or run `python tools/prepare_release.py --tag v1.0.0 --output release-staging`. The existing preparation and validation workflows are read-only and never publish.
3. Verify the ZIP against SHA256SUMS.txt; create a GitHub draft release targeting the exact tested commit. Upload the package ZIP and checksum, add accurate release notes, mark 0.x as prerelease and publish only after maintainer approval. Never replace a published version's ZIP.
4. Confirm published asset name, URL and digest. Source archives are not package-root release ZIPs.

### Optional assisted draft creation

After the exact main push validation passes, open Actions → Draft TP-MCP 1.0 release → Run workflow (main) and enter the successful validation run ID and lowercase SHA-256 of the exact ZIP that passed local testing. The manually triggered workflow downloads that exact CI artifact, verifies checksums and every packaged file against the checked-out source, rejects an existing tag, and creates a stable 1.0.0 draft with the two assets. It does not publish, update a published release, or change either VCC feed. Review the stable draft before publication. The RC gate has passed with a corrected test fixture; the exact stable candidate must pass its own brief compile and wire check. The current notes and draft verifier are explicitly scoped to 1.0.0. Review both before preparing a future version. Both 0.21.0 and 0.22.3 are now published; never reuse their tags or replace their ZIPs.

## Creator Companion distribution

Two independent channels are planned:

- Preview: https://timingplanet.github.io/TP-MCP/preview/index.json (repository ID com.timingplanet.projectbridge.repository.preview). Contains only pre-1.0 or SemVer prerelease versions. Adding this feed explicitly opts into previews; a numeric 0.x version can be selected without VCC's prerelease toggle.
- Stable: https://timingplanet.github.io/TP-MCP/index.json (repository ID com.timingplanet.projectbridge.repository). Only final versions 1.0.0 and later. Do not add both feeds until source/version selection is qualified.

The preview index from workflow run 47594162832 is hosted and recognized by VCC. The RC installed via VCC and ran successfully after clearing the stale disk-package reference and Unity cache. The verified preview index includes the RC; the stable feed is absent until the final public release is verified. VRChat documents author email as a required VPM manifest field. The maintainer-approved public author contact is stored in `docs/vpm-author-email.txt` and read by both listing workflows; no repository variable is required. Run Prepare TP-MCP release with prepare_listing=true and channel=preview or stable. The generator preserves all previous version entries from the corresponding listing. Local alternative: `python tools/prepare_release.py --tag v1.0.0 --output release-staging --channel stable --author-email YOUR_PUBLIC_EMAIL`; add `--previous-listing docs/index.json` only for later stable versions. Never use a preview index as a stable predecessor.

After publishing the GitHub release, run **Verify published VCC listing** on main with the exact tag(s) and channel. For the first stable listing enter `v1.0.0` and choose stable. Each version is verified against its own published metadata and ZIP, and the final combined proposal is uploaded only if all pass. It downloads the uploaded package and release metadata, rejects draft releases, wrong channel, wrong asset URL, size or SHA-256, invalid package-root ZIPs and mismatched package identity, and preserves the previous channel index. Download the verified-vcc-listing-proposal artifact; it does not publish anything. Existing entries are preserved and structurally checked, not re-downloaded; verify their availability separately. Copy index.proposed.json to docs/preview/index.json for preview or docs/index.json for stable only after verification. Configure GitHub Pages on main /docs. Verify HTTPS URL before advertising it. In VCC Settings > Packages > Add Repository, paste the appropriate URL and review the package list. Manage the project, select TP-MCP and install. Never seed the stable feed from the preview index.

## Installation and recovery

See [Install and troubleshoot](docs/INSTALL.md). Back up and close Unity before changing package source or version. Never keep disk-installed and VCC-managed copies simultaneously; do not delete user-generated Assets/ProjectBridge content. Older code may not read newer authored data. Restore a full backup if needed.

## In-editor behavior

Updates page reads public GitHub releases (up to 100, displays 20), excludes drafts and requires expected ZIP name. All 0.x count as previews; enable Include preview releases. Optional dashboard-only hourly checks while open and idle; manual requests have a 15-second throttle. No request by default. Failure is unavailable, not up-to-date. No credentials, automatic download/install, VCC mutation or live overwrite. Checksum comparison is not a signature.

References: https://docs.github.com/en/rest/releases/releases ; https://vcc.docs.vrchat.com/guides/community-repositories/ ; https://vcc.docs.vrchat.com/vpm/packages/ ; https://vcc.docs.vrchat.com/vpm/repos/ .

## Approved 1.0.0 publication exception

The maintainer approved release without another stable-version smoke after successful RC live qualification and final stable CI. `.github/workflows/publish-approved-1.0.0.yml` is a one-time workflow triggered only by a main push changing that file, pinned to the approved source, CI run and ZIP digest. It rejects existing releases/tags, verifies the draft assets before publishing, and generates a verified stable listing proposal from the public package. Do not repurpose it for other versions. The stable feed requires committing the verified proposal and confirming Pages deployment separately.
