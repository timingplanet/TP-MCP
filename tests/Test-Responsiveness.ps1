# TP-MCP responsiveness and transport-diagnostic probe (Windows PowerShell 5.1+).
# Read-only: sends project.status / tools/list and GET health only. Never mutates the project.
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\Test-Responsiveness.ps1 -Label unfocused
# Run once per Unity window state (foreground, unfocused, minimized, throttled) and keep each summary.
# The endpoint is read with masked input and is never printed. Never paste it into a report.
param([string]$Label = 'unlabeled', [int]$Count = 20, [int]$PauseMs = 750, [string]$ExpectedVersion)
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($ExpectedVersion)) {
    $ExpectedVersion = (Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../com.timingplanet.projectbridge/package.json') | ConvertFrom-Json).version
}
$secure = Read-Host 'Paste the private MCP endpoint (Control Center > Connections > Copy MCP endpoint)' -AsSecureString
$ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
try { $Endpoint = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr).Trim() } finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr) }
if ($Endpoint -notmatch '^http://127\.0\.0\.1:(\d+)/mcp/[0-9a-f]{32}/?$') { throw 'Expected http://127.0.0.1:<port>/mcp/<token>/ from Unity.' }
$Port = [int]$Matches[1]
if (-not $Endpoint.EndsWith('/')) { $Endpoint += '/' }
$script:rpcId = 0
function Post-Raw([string]$Uri, [string]$Body, [hashtable]$Headers = @{}) {
    $h = @{Accept='application/json, text/event-stream'} + $Headers
    try { $r = Invoke-WebRequest -UseBasicParsing -Uri $Uri -Method Post -ContentType 'application/json' -Headers $h -Body $Body -TimeoutSec 40; return @{status=[int]$r.StatusCode;body=$r.Content} }
    catch [System.Net.WebException] {
        $resp = $_.Exception.Response
        if ($null -eq $resp) { return @{status=-1;body=$_.Exception.Message} }
        $text = (New-Object IO.StreamReader($resp.GetResponseStream())).ReadToEnd()
        return @{status=[int]$resp.StatusCode;body=$text}
    }
}
function Rpc([string]$Method, [hashtable]$Params = @{}) {
    $script:rpcId++
    $body = @{jsonrpc='2.0';id=$script:rpcId;method=$Method;params=$Params} | ConvertTo-Json -Depth 20 -Compress
    return Post-Raw $Endpoint $body
}
function Health { return Invoke-RestMethod -Uri ($Endpoint + 'health') -Method Get -TimeoutSec 10 }

$init = Rpc 'initialize' @{protocolVersion='2025-11-25';capabilities=@{};clientInfo=@{name='tp-mcp-responsiveness';version=$ExpectedVersion}}
$server = ($init.body | ConvertFrom-Json).result.serverInfo
if ($server.name -ne 'project-bridge' -or $server.version -ne $ExpectedVersion) { throw 'Unexpected server identity or version' }
$before = Health
Write-Host "Label: $Label   Unity project: $($before.project_folder)   wake: $($before.editor_wake | ConvertTo-Json -Compress)"
Write-Host 'Set the Unity window to the state under test now (you have 10 seconds)...'
Start-Sleep -Seconds 10

$rows = @()
for ($i = 1; $i -le $Count; $i++) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $r = Rpc 'tools/call' @{name='project';arguments=@{action='status'}}
    $watch.Stop()
    $outcome = 'ok'
    if ($r.status -ne 200) { $outcome = "http_$($r.status)" }
    else {
        $parsed = $r.body | ConvertFrom-Json
        if ($parsed.error) {
            if ($parsed.error.message -like '*canceled before execution*') { $outcome = 'canceled_before_start' }
            elseif ($parsed.error.message -like '*result unknown*') { $outcome = 'result_unknown' }
            elseif ($parsed.error.message -like '*compiling/importing*') { $outcome = 'busy_compiling' }
            else { $outcome = 'rpc_error' }
        } elseif ($parsed.result.isError) { $outcome = 'tool_error' }
    }
    $rows += [pscustomobject]@{n=$i;ms=[math]::Round($watch.Elapsed.TotalMilliseconds,1);outcome=$outcome}
    Start-Sleep -Milliseconds $PauseMs
}
$after = Health
$ok = @($rows | Where-Object outcome -eq 'ok' | ForEach-Object ms | Sort-Object)
$median = if ($ok.Count) { $ok[[int][math]::Floor(($ok.Count-1)/2)] } else { $null }

# Transport diagnostics (no token is printed).
$probe = @{jsonrpc='2.0';id=999;method='ping'} | ConvertTo-Json -Compress
$origin = Post-Raw $Endpoint $probe @{Origin='http://example.invalid'}
$localhostUri = $Endpoint -replace '^http://127\.0\.0\.1:', 'http://localhost:'
$localhost = Post-Raw $localhostUri $probe

[pscustomobject]@{
    label = $Label
    requests = $Count
    ok = $ok.Count
    outcomes = ($rows | Group-Object outcome | ForEach-Object { "$($_.Name)=$($_.Count)" }) -join ', '
    client_round_trip_median_ms = $median
    client_round_trip_max_ms = if ($ok.Count) { $ok[-1] } else { $null }
    server_queue_wait_ms = $after.queue_wait_ms
    editor_wake = $after.editor_wake
    canceled_before_start_delta = $after.canceled_before_start - $before.canceled_before_start
    result_unknown_after_start_delta = $after.result_unknown_after_start - $before.result_unknown_after_start
    origin_probe = "HTTP $($origin.status) $((($origin.body | ConvertFrom-Json -ErrorAction SilentlyContinue).reason))"
    localhost_probe = "HTTP $($localhost.status)"
} | ConvertTo-Json -Depth 6
Write-Host 'Expected: origin_probe HTTP 403 browser_origin. localhost_probe is evidence only: 200 means localhost reached TP-MCP; 400 means the Unity HTTP stack rejected it before TP-MCP (see README).'
