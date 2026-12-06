param([Parameter(Mandatory=$true)][string]$Endpoint, [switch]$MutationTest, [switch]$AdvancedCodeTest, [switch]$ProBuilderTest, [string]$ExpectedVersion)
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($ExpectedVersion)) {
    $ExpectedVersion = (Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../com.timingplanet.projectbridge/package.json') | ConvertFrom-Json).version
}
$Endpoint = $Endpoint.Trim()
if ($Endpoint -notmatch '^http://127\.0\.0\.1:\d+/mcp/[0-9a-f]{32}/?$') { throw 'Copy the private MCP endpoint from Unity first.' }
$script:rpcId = 0
function Invoke-Rpc([string]$Method, [hashtable]$Params = @{}) {
    $script:rpcId++
    $body = @{jsonrpc='2.0';id=$script:rpcId;method=$Method;params=$Params} | ConvertTo-Json -Depth 20 -Compress
    $r = Invoke-RestMethod -Uri $Endpoint -Method Post -ContentType 'application/json' -Headers @{Accept='application/json, text/event-stream'} -Body $body -TimeoutSec 40
    if ($r.id -ne $script:rpcId -or $r.jsonrpc -ne '2.0') { throw 'Invalid RPC response' }
    return $r
}
function Call-Tool([string]$Name, [hashtable]$Arguments = @{}) {
    $r = Invoke-Rpc 'tools/call' @{name=$Name;arguments=$Arguments}
    if ($r.error -or $r.result.isError) { throw "Tool failed: $Name $($r | ConvertTo-Json -Depth 15 -Compress)" }
    return ($r.result.content[0].text | ConvertFrom-Json)
}
$init = Invoke-Rpc 'initialize' @{protocolVersion='2025-11-25';capabilities=@{};clientInfo=@{name='project-bridge-smoke';version=$ExpectedVersion}}
if ($init.result.serverInfo.name -ne 'project-bridge' -or $init.result.serverInfo.version -ne $ExpectedVersion) { throw 'Unexpected server' }
$notice = @{jsonrpc='2.0';method='notifications/initialized'} | ConvertTo-Json -Compress
Invoke-WebRequest -UseBasicParsing -Uri $Endpoint -Method Post -ContentType 'application/json' -Headers @{Accept='application/json, text/event-stream'} -Body $notice -TimeoutSec 10 | Out-Null
$list = Invoke-Rpc 'tools/list'
$expected = @('environment','model_materials','vrchat_preflight','sketchfab','integrations','lighting','audio','terrain','asset_importer','mesh','polyhaven','probuilder','project','scene','gameobject','component','assets','console','vrchat_world','world_network','vrchat_avatar','material','prefab','diagnostics','vrchat_component','expressions','animation','batch','author','capture','world_ui','udon_behaviour','udonsharp','runtime_test','performance','editor_code')
foreach ($name in $expected) { if ($list.result.tools.name -notcontains $name) { throw "Missing tool: $name" } }
Call-Tool 'environment' @{action='inspect'} | Out-Null
Call-Tool 'vrchat_preflight' @{kind='world';limit=5} | Out-Null
Call-Tool 'sketchfab' @{action='status'} | Out-Null
Call-Tool 'integrations' @{action='status'} | Out-Null
Call-Tool 'lighting' @{action='environment'} | Out-Null
Call-Tool 'lighting' @{action='list';limit=5} | Out-Null
Call-Tool 'audio' @{action='list';limit=5} | Out-Null
Call-Tool 'terrain' @{action='list';limit=5} | Out-Null
$assetSchema = @($list.result.tools | Where-Object { $_.name -eq 'assets' })[0]
$assetActions = @($assetSchema.inputSchema.properties.action.enum)
if ($assetSchema.inputSchema.properties.PSObject.Properties.Name -notcontains 'allow_unrelated_dirty') { throw 'Live assets schema missing scoped cleanup flag' }
$sketchSchema = @($list.result.tools | Where-Object { $_.name -eq 'sketchfab' })[0]
if ($sketchSchema.inputSchema.properties.action.enum -notcontains 'auth_test' -or $sketchSchema.inputSchema.properties.PSObject.Properties.Name -notcontains 'downloadable') { throw 'Live Sketchfab schema missing authentication/filter' }
foreach ($schemaName in @('assets','sketchfab','runtime_test','scene','expressions')) {
    $live = Call-Tool 'project' @{action='schema';tool=$schemaName}
    $listed = @($list.result.tools | Where-Object { $_.name -eq $schemaName })[0]
    if (($live.schema.inputSchema | ConvertTo-Json -Depth 50 -Compress) -ne ($listed.inputSchema | ConvertTo-Json -Depth 50 -Compress)) { throw "Live schema differs from tools/list: $schemaName" }
}
$health = Call-Tool 'project' @{action='health'}
if (-not $health.transport_reachable -or $health.PSObject.Properties.Name -notcontains 'heartbeat_age_seconds' -or $health.PSObject.Properties.Name -notcontains 'play_transition_last_observed') { throw 'Health snapshot incomplete' }
Write-Host "Health heartbeat age: $($health.heartbeat_age_seconds) seconds; stale: $($health.snapshot_stale)"

foreach ($action in @('trash_preview','trash','dirty')) { if ($assetActions -notcontains $action) { throw "Live tools/list missing assets.$action" } }
Write-Host "Live asset actions: $($assetActions -join ', ')"
$status = Call-Tool 'project' @{action='status'}; $status | ConvertTo-Json -Depth 10
if (Compare-Object ($assetActions | Sort-Object) (@($status.asset_actions) | Sort-Object)) { throw 'Live asset schema disagrees with project.status' }
$dirty = Call-Tool 'assets' @{action='dirty'}
if ($dirty.PSObject.Properties.Name -notcontains 'dirty_assets') { throw 'Dirty asset inventory missing' }
$negative = Invoke-Rpc 'tools/call' @{name='assets';arguments=@{action='trash';path='Assets/ProjectBridgeQA_Nonexistent.mat';confirm=$false}}
if (-not $negative.error -and -not $negative.result.isError) { throw 'Unconfirmed trash unexpectedly accepted' }
$scene = Call-Tool 'scene' @{action='list';limit=10}; Write-Host "Scene: $($scene.name)"
$world = Call-Tool 'vrchat_world' @{action='inspect'}; Write-Host "World descriptors: $(@($world.descriptors).Count)"
$avatar = Call-Tool 'vrchat_avatar' @{action='inspect'}; Write-Host "Avatar descriptors: $(@($avatar.avatars).Count)"
Call-Tool 'console' @{limit=5} | Out-Null
Call-Tool 'diagnostics' @{} | Out-Null
$runtime = Call-Tool 'runtime_test' @{action='status'}
if ($null -eq $runtime.clientsim) { throw 'ClientSim status missing' }
$marker = Call-Tool 'runtime_test' @{action='mark_logs'}
$logs = Call-Tool 'runtime_test' @{action='logs_since';generation=$marker.generation;sequence=$marker.sequence;limit=10}
if ($logs.generation -ne $marker.generation -or $logs.gap) { throw 'Log cursor check failed' }
$perf = Call-Tool 'performance' @{action='audit';limit=5}
if ($null -eq $perf.triangle_instances -or $null -eq $perf.unique_referenced_textures) { throw 'Performance audit missing totals' }
if (-not $runtime.playing) {
    $blocked = Invoke-Rpc 'tools/call' @{name='runtime_test';arguments=@{action='click_button';id=0}}
    if (-not $blocked.result.isError -and -not $blocked.error) { throw 'Runtime mutation unexpectedly permitted in Edit Mode' }
}
$network = Call-Tool 'world_network' @{action='audit';limit=5}
if ($null -eq $network.physical_total -or $null -eq $network.udon_total) { throw 'Network audit missing totals' }
$templates = Call-Tool 'udonsharp' @{action='templates'}
if (@($templates.templates).Count -ne 9) { throw 'Unexpected template count' }
$batch = Call-Tool 'batch' @{calls=@(@{tool='scene';arguments=@{action='list';limit=2}},@{tool='console';arguments=@{limit=2}})}
if ($batch.completed -ne 2) { throw 'Batch did not complete' }
$invalid = Invoke-Rpc 'tools/call' @{name='does_not_exist';arguments=@{}}
if ($invalid.error.code -ne -32602) { throw 'Unknown tool was not rejected' }
# Non-mutating malformed calls must not coerce strings or invalid enum values.
foreach ($bad in @(@{name='scene';arguments=@{action='list';limit='2'}},@{name='gameobject';arguments=@{action='inspect';id='0'}},@{name='performance';arguments=@{action='audit';active_only='false'}},@{name='scene';arguments=@{action='bad_action'}})) {
    $response = Invoke-Rpc 'tools/call' $bad
    if (-not $response.error -and -not $response.result.isError) { throw "Invalid argument accepted: $($bad.name)" }
}
$compileInfo = Call-Tool 'console' @{limit=1}
Write-Host "Compilation state: $($compileInfo.compilation.state); errors: $($compileInfo.compilation.error_count)"
$code = Call-Tool 'editor_code' @{action='list'}
if ($null -eq $code.access) { throw 'Advanced code status missing' }
if (-not $code.access.enabled) {
    $blocked = Invoke-Rpc 'tools/call' @{name='editor_code';arguments=@{action='compile';source='public static class BridgeSnippet { public static string Run() { return "blocked"; } }'}}
    if (-not $blocked.result.isError -and -not $blocked.error) { throw 'Disabled advanced compilation unexpectedly accepted' }
}
if ($AdvancedCodeTest) {
    if (-not $code.access.enabled) { throw 'Enable trusted C# execution in Access for this explicit test' }
    $job = Call-Tool 'editor_code' @{action='compile';source='public static class BridgeSnippet { public static string Run() { return UnityEngine.Application.unityVersion; } }'}
    $deadline = (Get-Date).AddMinutes(2)
    while ($job.state -eq 'building' -and (Get-Date) -lt $deadline) {
        Start-Sleep -Seconds 2
        $job = Call-Tool 'editor_code' @{action='status';job_id=$job.job_id}
    }
    if ($job.state -ne 'ready') { throw "Code build not ready: $($job | ConvertTo-Json -Depth 10 -Compress)" }
    $blocked = Invoke-Rpc 'tools/call' @{name='editor_code';arguments=@{action='execute';job_id=$job.job_id;expected_sha256=$job.source_sha256;confirm=$false}}
    if (-not $blocked.result.isError -and -not $blocked.error) { throw 'Execution without confirmation accepted' }
    $run = Call-Tool 'editor_code' @{action='execute';job_id=$job.job_id;expected_sha256=$job.source_sha256;confirm=$true}
    if ($run.state -ne 'succeeded' -or $run.result -ne $status.unity) { throw 'Advanced read-only invocation failed' }
    $repeat = Invoke-Rpc 'tools/call' @{name='editor_code';arguments=@{action='execute';job_id=$job.job_id;expected_sha256=$job.source_sha256;confirm=$true}}
    if (-not $repeat.result.isError -and -not $repeat.error) { throw 'Duplicate execution accepted' }
    Call-Tool 'editor_code' @{action='discard';job_id=$job.job_id} | Out-Null
}
if ($MutationTest) {
    $parent = Call-Tool 'gameobject' @{action='create';response_detail='full';name=('PBQA094_' + [guid]::NewGuid().ToString('N'));position=@(10,0,0);rotation=@(0,90,0);scale=@(2,3,4)}
    try {
        $child = Call-Tool 'gameobject' @{action='create';response_detail='full';name='Child';primitive='cube';parent_id=$parent.id;position=@(1,2,3)}
        $check = Call-Tool 'gameobject' @{action='inspect';id=$child.id}
        for ($i=0; $i -lt 3; $i++) {
            if ([math]::Abs($check.position[$i]-($i+1)) -gt 0.001 -or [math]::Abs($check.scale[$i]-1) -gt 0.001 -or [math]::Min([math]::Abs($check.rotation[$i]),[math]::Abs(360-$check.rotation[$i])) -gt 0.001) { throw 'Parent-local transform defaults failed' }
        }
        $worldChild = Call-Tool 'gameobject' @{action='create';response_detail='full';name='WorldChild';parent_id=$parent.id;space='world';rotation=@(0,0,0);scale=@(1,1,1)}
        foreach($v in $worldChild.world_scale) { if ([math]::Abs($v-1) -gt 0.001) { throw 'World-axis scale failed' } }
        $grandchild = Call-Tool 'gameobject' @{action='create';response_detail='full';name='Grandchild';parent_id=$worldChild.id;position=@(1,0,0)}
        $distance2 = 0.0
        for ($i=0; $i -lt 3; $i++) { $delta = $grandchild.world_position[$i]-$worldChild.world_position[$i]; $distance2 += $delta*$delta }
        if ([math]::Abs([math]::Sqrt($distance2)-1) -gt 0.001) { throw 'World-unit grandchild distance failed' }
        $badName = 'RejectedWorldScale_' + [guid]::NewGuid().ToString('N')
        $bad = Invoke-Rpc 'tools/call' @{name='gameobject';arguments=@{action='create';name=$badName;parent_id=$parent.id;space='world';scale=@(-1,1,1)}}
        if (-not $bad.error -and -not $bad.result.isError) { throw 'Negative world scale accepted' }
        $leftovers = Call-Tool 'scene' @{action='find';query=$badName}
        if (@($leftovers.objects).Count -ne 0) { throw 'Rejected creation left an object' }
        $empty = Call-Tool 'gameobject' @{action='create';response_detail='full';name='Empty';parent_id=$parent.id}
        foreach($v in $empty.position) { if ([math]::Abs($v) -gt 0.001) { throw 'Empty child local origin failed' } }
    } finally { Call-Tool 'gameobject' @{action='delete';id=$parent.id} | Out-Null }
    $obj = Call-Tool 'gameobject' @{action='create';response_detail='full';name='ProjectBridgeSmoke';primitive='cube';position=@(0,1,0)}
    try { $check = Call-Tool 'gameobject' @{action='inspect';id=$obj.id}; if ($check.name -ne 'ProjectBridgeSmoke') { throw 'Object read-back failed' } }
    finally { Call-Tool 'gameobject' @{action='delete';id=$obj.id} | Out-Null }
}
Write-Host 'TP-MCP smoke test passed.' -ForegroundColor Green

# Optional geometry smoke (requires a disposable project and installed ProBuilder).
$pb = Call-Tool 'probuilder' @{action='status'}
Write-Host "ProBuilder available: $($pb.available); version: $($pb.version)"
if ($ProBuilderTest) {
    if (-not $pb.available) { throw 'Install ProBuilder before running -ProBuilderTest' }
    $fixture = $null
    try {
        $created = Call-Tool 'probuilder' @{action='create';shape='cube';size=@(2,2,2);name='TPMCP_PB_Smoke'}
        $fixture = $created.object.id
        if ($created.faces -ne 6 -or $created.triangles -ne 12) { throw 'Unexpected cube topology' }
        $faces = Call-Tool 'probuilder' @{action='faces';id=$fixture}
        $edited = Call-Tool 'probuilder' @{action='extrude';id=$fixture;face_indices=@(0);distance=0.25;expected_revision=$faces.revision}
        if ($edited.faces -le $created.faces -or $edited.revision -eq $faces.revision) { throw 'Extrude did not change topology' }
        $stale = Invoke-Rpc 'tools/call' @{name='probuilder';arguments=@{action='reverse_faces';id=$fixture;face_indices=@(0);expected_revision=$faces.revision}}
        if (-not $stale.error -and -not $stale.result.isError) { throw 'Stale revision accepted' }
        Call-Tool 'probuilder' @{action='mesh_collider';id=$fixture;expected_revision=$edited.revision} | Out-Null
        Write-Host 'ProBuilder cube, extrusion, revision guard and collider smoke PASS'
    } finally {
        if ($null -ne $fixture) { Call-Tool 'gameobject' @{action='delete';id=$fixture} | Out-Null }
    }
}

$poly = Call-Tool 'polyhaven' @{action='status'}
if ($poly.credit -ne 'Powered by Poly Haven') { throw 'Poly Haven status missing credit' }
Write-Host 'Poly Haven offline status passed (no external download performed).'
