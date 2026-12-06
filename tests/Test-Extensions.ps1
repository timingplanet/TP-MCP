param([switch]$ExpectDisabled, [string]$ExpectedVersion)
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($ExpectedVersion)) {
    $ExpectedVersion = (Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../com.timingplanet.projectbridge/package.json') | ConvertFrom-Json).version
}
$secret = Read-Host 'Paste private MCP endpoint (masked; do not share)' -AsSecureString
$ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secret)
try { $Endpoint = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr).Trim() } finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr) }
if ($Endpoint -notmatch '^http://127\.0\.0\.1:\d+/mcp/[0-9a-f]{32}/?$') { throw 'Invalid local endpoint format' }
$script:id = 0
function Rpc([string]$method, [hashtable]$params = @{}) {
    $script:id++
    $body = @{jsonrpc='2.0';id=$script:id;method=$method;params=$params} | ConvertTo-Json -Compress -Depth 30
    try { $r = Invoke-RestMethod -Uri $Endpoint -Method Post -ContentType 'application/json' -Headers @{Accept='application/json, text/event-stream'} -Body $body -TimeoutSec 40 }
    catch { throw 'HTTP request failed; check local endpoint and editor state (URL redacted).' }
    if ($r.id -ne $script:id -or $r.jsonrpc -ne '2.0') { throw 'Invalid RPC response' }
    return $r
}
function Call([string]$name, [hashtable]$arguments, [switch]$Reject) {
    $r = Rpc 'tools/call' @{name=$name;arguments=$arguments}
    $failed = $null -ne $r.error -or $r.result.isError -eq $true
    if ($Reject) { if (-not $failed) { throw "Unexpected success: $name" }; return }
    if ($failed) { throw "Unexpected tool failure: $name (details withheld; inspect local Unity)" }
    return ($r.result.content[0].text | ConvertFrom-Json)
}
try {
    $init = Rpc 'initialize' @{protocolVersion='2025-11-25';capabilities=@{};clientInfo=@{name='tp-mcp-extension-wire-test';version=$ExpectedVersion}}
    if ($init.result.serverInfo.version -ne $ExpectedVersion -or $init.result.serverInfo.name -ne 'project-bridge') { throw 'Unexpected server version or identity' }
    try { Invoke-WebRequest -UseBasicParsing -Uri $Endpoint -Method Post -ContentType 'application/json' -Headers @{Accept='application/json, text/event-stream'} -Body '{"jsonrpc":"2.0","method":"notifications/initialized"}' -TimeoutSec 10 | Out-Null } catch { throw 'Initialization notification failed (URL redacted)' }
    $catalog = (Rpc 'tools/list').result.tools
    $live = Call 'project' @{action='schema'}
    if ($live.built_in_count -ne 35 -or $live.tools.Count -ne $catalog.Count -or (Compare-Object @($catalog.name | Sort-Object) @($live.tools.name | Sort-Object))) { throw 'Live schema and tools/list mismatch' }
    $name = 'ext_example_unity_version'
    $present = @($catalog | Where-Object { $_.name -eq $name }).Count -eq 1
    if ($ExpectDisabled) {
        if ($present -or $live.extension_count -ne 0) { throw 'Disabled extension exposed' }
        Call $name @{} -Reject
        Call 'project' @{action='extension_call';tool=$name;arguments=@{};confirm=$true} -Reject
        Write-Host 'PASS: disabled catalog and invocation guards.'
    } else {
        if (-not $present) { throw 'Example absent from fresh wire catalog. Verify script import, scene/source permissions and Installed Extensions.' }
        $def = Call 'project' @{action='schema';tool=$name}
        $rawDef = @($catalog | Where-Object { $_.name -eq $name })[0]
        if (($def.schema.inputSchema | ConvertTo-Json -Depth 30 -Compress) -ne ($rawDef.inputSchema | ConvertTo-Json -Depth 30 -Compress)) { throw 'Example schema differs from wire definition' }
        $direct = Call $name @{}
        $fallback = Call 'project' @{action='extension_call';tool=$name;arguments=@{};confirm=$true}
        if (-not $direct.unity -or $fallback.result.unity -ne $direct.unity) { throw 'Unexpected extension result' }
        Call $name @{unexpected=$true} -Reject
        Call 'project' @{action='extension_call';tool=$name;arguments=@{};confirm=$false} -Reject
        Call 'project' @{action='extension_call';tool=$name;arguments=@{unexpected=$true};confirm=$true} -Reject
        Call 'project' @{action='extension_call';tool='project';arguments=@{};confirm=$true} -Reject
        Call 'project' @{action='extension_call';tool='ext_nonexistent';arguments=@{};confirm=$true} -Reject
        Write-Host "PASS: fresh catalog, direct example, confirmed fallback, invalid arguments and invocation guards. Unity $($direct.unity)"
    }
    Write-Host "Catalog fingerprint: $($live.catalog_sha256); built-ins: $($live.built_in_count); extensions: $($live.extension_count)"
} finally { Remove-Variable Endpoint,secret -ErrorAction SilentlyContinue }
