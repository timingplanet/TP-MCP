param(
    [Parameter(Mandatory=$true)][string]$Endpoint,
    [string]$Path = 'Assets/ProjectBridge/ProjectBridgeLightToggle.cs',
    [ValidateRange(30,900)][int]$TimeoutSeconds = 180,
    [switch]$CommentUpdate,
    [string]$ExpectedVersion
)
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($ExpectedVersion)) {
    $ExpectedVersion = (Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../com.timingplanet.projectbridge/package.json') | ConvertFrom-Json).version
}
$Endpoint = $Endpoint.Trim().TrimEnd('/') + '/'
if ($Endpoint -notmatch '^http://127\.0\.0\.1:\d+/mcp/[0-9a-f]{32}/$') { throw 'Copy the private MCP endpoint from Unity.' }
$script:id = 0
function Rpc([string]$Method, [hashtable]$Params = @{}) {
    $script:id++
    $body = @{jsonrpc='2.0';id=$script:id;method=$Method;params=$Params} | ConvertTo-Json -Depth 20 -Compress
    $r = Invoke-RestMethod -Uri $Endpoint -Method Post -ContentType 'application/json' -Body ([System.Text.Encoding]::UTF8.GetBytes($body)) -TimeoutSec 10 -DisableKeepAlive
    if ($r.id -ne $script:id -or $r.error -or $r.result.isError) { throw 'RPC request rejected or returned an error.' }
    return $r.result
}
function Tool([string]$Name,[hashtable]$Arguments) {
    $r = Rpc 'tools/call' @{name=$Name;arguments=$Arguments}
    return ($r.content[0].text | ConvertFrom-Json)
}
function Health { Invoke-RestMethod -Uri ($Endpoint+'health') -Method Get -TimeoutSec 4 -DisableKeepAlive }
try {
    $before = Health
    if ($before.version -ne $ExpectedVersion -or -not $before.running -or -not $before.auto_restart) { throw 'Expected requested version running with auto restart enabled.' }
    $project = Tool 'project' @{action='status'}
    $domain = $before.domain
    Write-Host "Baseline: $($project.bridge_version); domain $domain"
    if (-not $CommentUpdate) {
        Write-Host 'Read-only health check passed. Supply -CommentUpdate to append one harmless comment to the existing script and verify a domain reload.'
        exit 0
    }
    if (-not $project.writes_enabled -or -not $project.source_writes_enabled -or $project.playing) { throw 'Enable scoped source writes and remain in Edit Mode.' }
    $source = Tool 'udonsharp' @{action='read';path=$Path}
    $comment = "`n// Project Bridge reload QA $([Guid]::NewGuid().ToString('N'))`n"
    # Never automatically resend this mutation, including if the response is lost.
    $result = Tool 'udonsharp' @{action='update';path=$Path;expected_sha256=$source.sha256;source=($source.source+$comment)}
    if (-not $result.source_written -or -not $result.sha256) { throw 'Write not acknowledged; inspect current source manually. Do not repeat automatically.' }
    $hash = $result.sha256
    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
    $last = 'Awaiting reload'
    while ([DateTime]::UtcNow -lt $deadline) {
        Start-Sleep -Seconds 2
        try {
            $h = Health
            $last = "domain=$($h.domain); compiling=$($h.compiling); importing=$($h.importing); heartbeat=$($h.heartbeat_utc)"
            if ($h.domain -eq $domain -or $h.compiling -or $h.importing) { Write-Host $last; continue }
            $status = Tool 'udonsharp' @{action='status';path=$Path}
            $p = Tool 'project' @{action='status'}
            $null = Tool 'console' @{limit=5}
            if ($status.sha256 -ne $hash) { throw 'Source hash changed; inspect the source before retrying.' }
            if ($status.status -eq 'compiled_type_available' -and $status.domain_reload_since_request -and $status.compilation_finished_after_dispatch -and $status.compilation.error_count -eq 0) {
                Write-Host 'PASS: same URL recovered, new domain observed, script hash matches, compiler completion observed, and project/console calls work.' -ForegroundColor Green
                $status | ConvertTo-Json -Depth 12
                exit 0
            }
            $last = "Reconnected; script status=$($status.status); compilation=$($status.compilation.state); errors=$($status.compilation.error_count)"
        } catch { $last = 'Probe or read-only status failed; inspect Unity if it persists.' }
        Write-Host $last
    }
    throw "Reload gate timed out. Last observation: $last. Copy reload diagnostics in Unity and inspect Editor.log. Do not repeat the source update automatically."
} catch {
    # Avoid including exception URLs, which contain private endpoint tokens.
    Write-Host 'FAIL: reload test did not meet the gate. Check Unity Control Center > Copy reload diagnostics and Unity Console. No mutation is automatically retried.' -ForegroundColor Red
    exit 1
}
