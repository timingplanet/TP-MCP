# TP-MCP local stdio-to-HTTP transport. No external packages, proxies, redirects or write retries.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$utf8 = New-Object System.Text.UTF8Encoding($false, $true)
[Console]::InputEncoding = $utf8
[Console]::OutputEncoding = $utf8
$endpoint = [Environment]::GetEnvironmentVariable('TPMCP_ENDPOINT')
if ($endpoint -cnotmatch '\Ahttp://127\.0\.0\.1:[0-9]{1,5}/mcp/[a-f0-9]{32}/\z') {
    [Console]::Error.WriteLine('TP-MCP: invalid private loopback endpoint. Reconfigure in Unity.')
    exit 2
}
try { $uri = [Uri]$endpoint; if ($uri.Port -lt 1 -or $uri.Port -gt 65535) { throw 'Invalid port' } }
catch { [Console]::Error.WriteLine('TP-MCP: invalid port.'); exit 2 }
function Send-Error($id, [int]$code, [string]$message) {
    $errorJson = @{jsonrpc='2.0'; id=$id; error=@{code=$code; message=$message}} | ConvertTo-Json -Compress -Depth 10
    [Console]::Out.WriteLine($errorJson)
    [Console]::Out.Flush()
}
while ($null -ne ($line = [Console]::ReadLine())) {
    if ([string]::IsNullOrWhiteSpace($line)) { continue }
    $response = $null
    $memory = $null
    $id = $null
    $hasId = $false
    $operationId = $null
    try {
        $message = ConvertFrom-Json -InputObject $line -ErrorAction Stop
        if ($message -isnot [pscustomobject] -or $message.jsonrpc -cne '2.0' -or $message.method -isnot [string]) {
            Send-Error $null -32600 'Invalid JSON-RPC request'
            continue
        }
        $hasId = $null -ne $message.PSObject.Properties['id']
        $id = $message.id
        # Only explicit read-only methods with no scene instance IDs are eligible for transport retries.
        $readOnly = $hasId -and ($message.method -cin @('ping','tools/list') -or
            ($message.method -ceq 'tools/call' -and $message.params.name -ceq 'project' -and
             $message.params.arguments.action -cin @('health','operation_status','schema','status')))
        if ($hasId -and $message.method -ceq 'tools/call' -and $message.params -is [pscustomobject] -and -not $readOnly) {
            if ($null -eq $message.params.PSObject.Properties['_meta']) { $message.params | Add-Member -NotePropertyName '_meta' -NotePropertyValue ([pscustomobject]@{}) }
            if ($message.params._meta -is [pscustomobject]) {
                $existing = $message.params._meta.PSObject.Properties['timingplanet/operation_id']
                if ($null -eq $existing) {
                    $operationId = [Guid]::NewGuid().ToString('N')
                    $message.params._meta | Add-Member -NotePropertyName 'timingplanet/operation_id' -NotePropertyValue $operationId
                } elseif ($existing.Value -is [string] -and $existing.Value -cmatch '\A[a-f0-9]{32}\z') { $operationId = $existing.Value }
                $line = $message | ConvertTo-Json -Compress -Depth 64
            }
        }
        $bytes = $utf8.GetBytes($line)
        if ($bytes.Length -gt 1048576) {
            if ($hasId) { Send-Error $id -32600 'TP-MCP request exceeds 1 MiB' }
            continue
        }
        $attempt = 0
        while ($true) {
            $attempt++
            $request = [System.Net.HttpWebRequest][System.Net.WebRequest]::Create($uri)
            $request.Method = 'POST'
            $request.ContentType = 'application/json'
            $request.Accept = 'application/json, text/event-stream'
            $request.Proxy = $null
            $request.AllowAutoRedirect = $false
            $request.KeepAlive = $false
            $request.Timeout = 45000
            $request.ReadWriteTimeout = 45000
            $request.ContentLength = $bytes.Length
            try {
                $stream = $request.GetRequestStream()
                try { $stream.Write($bytes,0,$bytes.Length) } finally { $stream.Dispose() }
                $response = [System.Net.HttpWebResponse]$request.GetResponse()
                break
            } catch [System.Net.WebException] {
                $ex = $_.Exception
                $transient = $ex.Status -eq [System.Net.WebExceptionStatus]::ConnectFailure -or
                    ($null -ne $ex.Response -and [int]$ex.Response.StatusCode -eq 503)
                if (-not $readOnly -or -not $transient -or $attempt -ge 3) { throw }
                if ($null -ne $ex.Response) { $ex.Response.Dispose() }
                $request.Abort()
                Start-Sleep -Milliseconds (250 * $attempt)
            }
        }
        if (-not $hasId) { continue }
        if ([int]$response.StatusCode -ne 200 -or $response.ContentType -notmatch '^application/json(?:\s*;|$)') {
            throw 'Unexpected HTTP response'
        }
        if ($response.ContentLength -gt 67108864) { throw 'Response exceeds adapter limit' }
        $memory = New-Object System.IO.MemoryStream
        $buffer = New-Object byte[] 16384
        $inputStream = $response.GetResponseStream()
        try {
            while (($count = $inputStream.Read($buffer,0,$buffer.Length)) -gt 0) {
                if ($memory.Length + $count -gt 67108864) { throw 'Response exceeds adapter limit' }
                $memory.Write($buffer,0,$count)
            }
        } finally { $inputStream.Dispose() }
        $result = $utf8.GetString($memory.ToArray())
        # Unity returns compact, single-line JSON-RPC. Never emit HTTP framing on stdout.
        if ([string]::IsNullOrWhiteSpace($result)) { throw 'Empty response' }
        if ($result.Contains([string][char]13) -or $result.Contains([string][char]10)) { throw 'Unexpected multiline response' }
        [Console]::Out.WriteLine($result)
        [Console]::Out.Flush()
    } catch {
        # Never log the exception, headers or URL (the path contains the token).
        if ($_.Exception -is [System.Net.WebException] -and $null -ne $_.Exception.Response) { $_.Exception.Response.Dispose() }
        if ($hasId) {
            $detail = 'TP-MCP local transport unavailable or outcome unknown. Check Unity and reconnect; do not automatically retry writes.'
            if ($operationId) { $detail += " Check project.operation_status with operation_id=$operationId after reconnect." }
            Send-Error $id -32000 $detail
        }
        elseif ($null -eq $message) { Send-Error $null -32700 'Invalid JSON-RPC JSON' }
        [Console]::Error.WriteLine('TP-MCP: request failed. Check Unity server status; writes are never automatically retried.')
    } finally {
        if ($null -ne $response) { $response.Dispose() }
        if ($null -ne $memory) { $memory.Dispose() }
        $message = $null
    }
}
