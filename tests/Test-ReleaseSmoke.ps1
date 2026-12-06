# Read-only local release gate. No project writes, credentials, bakes, or package changes.
# Windows PowerShell 5.1+; run against the exact package under qualification.
param([string]$ExpectedVersion)
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($ExpectedVersion)) {
    $ExpectedVersion = (Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../com.timingplanet.projectbridge/package.json') | ConvertFrom-Json).version
}
$secret = Read-Host 'Paste private MCP endpoint (masked; do not share)' -AsSecureString
$ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secret)
try { $Endpoint = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr).Trim() } finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr) }
if ($Endpoint -notmatch '^http://127\.0\.0\.1:(\d{1,5})/mcp/[0-9a-f]{32}/?$') { throw 'Expected private local endpoint from Unity.' }
$port = [int]$Matches[1]
if ($port -lt 1024 -or $port -gt 65535) { throw 'Invalid local listener port.' }
$Endpoint = $Endpoint.TrimEnd('/') + '/'
$script:requestId = 0
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Send-Local([string]$Uri, [string]$Method, [byte[]]$Bytes, [string]$ContentType = 'application/json', [string]$Origin = '') {
    $request = [System.Net.HttpWebRequest]::Create($Uri)
    $request.Proxy = $null
    $request.AllowAutoRedirect = $false
    $request.Timeout = 40000
    $request.ReadWriteTimeout = 40000
    $request.KeepAlive = $false
    $request.Method = $Method
    $request.Accept = 'application/json'
    if ($Origin) { $request.Headers['Origin'] = $Origin }
    $response = $null
    try {
        if ($Method -eq 'POST') {
            $request.ContentType = $ContentType
            $request.ContentLength = $Bytes.Length
            $stream = $request.GetRequestStream()
            try { $stream.Write($Bytes, 0, $Bytes.Length) } finally { $stream.Dispose() }
        }
        try { $response = $request.GetResponse() } catch [System.Net.WebException] {
            $response = $_.Exception.Response
            if ($null -eq $response) { throw 'Local HTTP request failed (endpoint redacted).' }
        }
        $reader = New-Object System.IO.StreamReader($response.GetResponseStream())
        try { $body = $reader.ReadToEnd() } finally { $reader.Dispose() }
        return @{ status = [int]$response.StatusCode; body = $body }
    } finally { if ($null -ne $response) { $response.Dispose() }; $request.Abort() }
}
function Assert-Status($Reply, [int]$Code, [string]$Label) {
    if ($Reply.status -ne $Code) { throw "$Label returned HTTP $($Reply.status); expected $Code." }
}
function Rpc([string]$Method, [hashtable]$Params = @{}) {
    $script:requestId++
    $json = @{jsonrpc='2.0';id=$script:requestId;method=$Method;params=$Params} | ConvertTo-Json -Depth 30 -Compress
    $reply = Send-Local $Endpoint 'POST' ($utf8.GetBytes($json))
    Assert-Status $reply 200 $Method
    $r = $reply.body | ConvertFrom-Json
    if ($r.id -ne $script:requestId -or $r.jsonrpc -ne '2.0' -or $r.error -or $r.result.isError) { throw "$Method failed; inspect local Unity Console." }
    return $r.result
}
function Tool([string]$Name, [hashtable]$Arguments) {
    $r = Rpc 'tools/call' @{name=$Name;arguments=$Arguments}
    return ($r.content[0].text | ConvertFrom-Json)
}
try {
    $init = Rpc 'initialize' @{protocolVersion='2025-11-25';capabilities=@{};clientInfo=@{name='tp-mcp-release-smoke';version=$ExpectedVersion}}
    if ($init.serverInfo.name -ne 'project-bridge' -or $init.serverInfo.version -ne $ExpectedVersion) { throw 'Unexpected server identity or version.' }
    $notice = Send-Local $Endpoint 'POST' ($utf8.GetBytes('{"jsonrpc":"2.0","method":"notifications/initialized"}'))
    Assert-Status $notice 202 'Initialized notification'
    $catalog = (Rpc 'tools/list').tools
    $schema = Tool 'project' @{action='schema'}
    if ($schema.built_in_count -ne 36 -or (Compare-Object @($catalog.name | Sort-Object) @($schema.tools.name | Sort-Object))) { throw 'Tool inventory mismatch.' }
    $health = Tool 'project' @{action='health'}
    $status = Tool 'project' @{action='status'}
    if (-not $health.transport_reachable -or $health.snapshot_stale -or $status.bridge_version -ne $ExpectedVersion -or $status.compiling -or $status.playing) { throw 'Expected idle Edit Mode and fresh health.' }
    $direct = Send-Local ($Endpoint+'health') 'GET' $null
    Assert-Status $direct 200 'Health GET'
    $directHealth = $direct.body | ConvertFrom-Json
    if ($directHealth.version -ne $ExpectedVersion -or -not $directHealth.running) { throw 'Health GET identity mismatch.' }
    $lighting = Tool 'integrations' @{action='lighting_status'}
    if ($lighting.direct_atlas_enabled -ne $false -or $lighting.direct_shadow_enabled -ne $false) { throw 'Unqualified direct lighting automation exposed.' }
    Write-Host "PASS: $ExpectedVersion, 36 built-ins, live catalog, health, optional lighting inspection."
    $ping = $utf8.GetBytes('{"jsonrpc":"2.0","id":900,"method":"ping"}')
    $origin = Send-Local $Endpoint 'POST' $ping 'application/json' 'https://example.invalid'
    Assert-Status $origin 403 'Browser Origin guard'
    if (($origin.body | ConvertFrom-Json).reason -ne 'browser_origin') { throw 'Unexpected Origin rejection reason.' }
    $wrong = 'http://127.0.0.1:' + $port + '/mcp/' + [Guid]::NewGuid().ToString('N') + '/'
    Assert-Status (Send-Local $wrong 'POST' $ping) 404 'Wrong token'
    Assert-Status (Send-Local $Endpoint 'GET' $null) 405 'Wrong method'
    Assert-Status (Send-Local $Endpoint 'POST' $ping 'text/plain') 415 'Wrong media type'
    Assert-Status (Send-Local $Endpoint 'POST' ([byte[]]@(0xC3,0x28))) 400 'Malformed UTF-8'
    Assert-Status (Send-Local $Endpoint 'POST' ($utf8.GetBytes('{'))) 400 'Malformed JSON'
    Assert-Status (Send-Local $Endpoint 'POST' ($utf8.GetBytes('{"jsonrpc":"2.0","id":1,"id":2,"method":"ping"}'))) 400 'Duplicate JSON key'
    Write-Host 'PASS: Origin, token, method, media type, UTF-8 and JSON rejection.'
    Write-Host 'PASS: focused read-only release smoke. Unity compilation and UI visual review are separate gates.' -ForegroundColor Green
} catch {
    # No exception URL, raw request body, project path or private token in the report.
    Write-Host 'FAIL: focused release smoke did not pass. Inspect Unity Console and local dashboard; do not share endpoint.' -ForegroundColor Red
    exit 1
} finally { Remove-Variable Endpoint,secret -ErrorAction SilentlyContinue }
