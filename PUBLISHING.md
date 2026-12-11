# Publishing TP-MCP

Repository: https://github.com/timingplanet/TP-MCP. Preserve package ID `com.timingplanet.projectbridge`. Current published stable: 1.0.16. The 1.1.0 candidate is not approved for publication.

## Prepare and verify

1. Confirm the exact candidate commit and version. Run source validation on Windows and Linux and record the native Unity qualification scope. Do not claim untested behavior passed.
2. Use the successful **Validate TP-MCP source** or current qualification run's Linux package artifact, or run **Prepare TP-MCP release** for the exact version and commit. The preparation workflow is read-only. Alternatively run `python tools/prepare_release.py --tag v1.1.0 --output release-staging` after the package version matches.
3. Verify the package-root ZIP against SHA256SUMS.txt. Prepare client-neutral release notes and note supported Unity/SDK versions and remaining limitations.
4. Create a draft release targeting the exact tested commit with the package-root ZIP and checksum. A draft is not a published release. Obtain explicit maintainer approval before publishing or changing the stable VCC feed. Never reuse published tags or replace published ZIPs.
5. After authorized publication, run **Verify published VCC listing** with the exact published tag and channel. Verify the artifact and preserved previous entries; only then commit the verified listing proposal to docs/index.json (stable) or docs/preview/index.json (preview). Never mix channels. Check the live HTTPS feed after Pages deployment.

The public author contact in docs/vpm-author-email.txt is required for VPM metadata. tools/archive-stamps.json preserves deterministic historical package timestamps. Keep both. Historical version-specific release notes and workflows remain in Git history; obsolete one-off workflows are removed from the current branch to avoid accidentally rerunning historical write-enabled jobs.

No automated publication is authorized by source qualification alone.
