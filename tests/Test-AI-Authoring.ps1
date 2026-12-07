param(
    [Parameter(Mandatory=$true)][string]$Endpoint,
    [Parameter(Mandatory=$true)][string]$ExpectedScene,
    [switch]$DisposableSceneMutation,
    [switch]$IncludeTMP,
    [string]$FontPath,
    [string]$ReportPath,
    [string]$ExpectedVersion = '1.0.4-dev.2'
)
$ErrorActionPreference = 'Stop'
if (-not $DisposableSceneMutation) { throw 'Explicit -DisposableSceneMutation required. Never run against Astral or production data.' }
if ($ExpectedScene -notmatch '^Assets/(?:[^/]+/)*TPMCP_QA_[A-Za-z0-9_-]+\.unity$') { throw 'Use a saved disposable scene named TPMCP_QA_<name>.unity.' }
$Endpoint = $Endpoint.Trim()
if ($Endpoint -notmatch '^http://127\.0\.0\.1:\d+/mcp/[0-9a-f]{32}/?$') { throw 'Copy the private endpoint from the Unity Control Center.' }
$script:rpcId = 0
$script:metrics = New-Object 'System.Collections.Generic.List[object]'
function Rpc([string]$Method, [hashtable]$Params, [string]$Label = '') {
    $script:rpcId++
    $body = @{jsonrpc='2.0';id=$script:rpcId;method=$Method;params=$Params} | ConvertTo-Json -Depth 60 -Compress
    $bytes = [Text.Encoding]::UTF8.GetBytes($body)
    $timer = [Diagnostics.Stopwatch]::StartNew()
    try {
        $wire = Invoke-WebRequest -UseBasicParsing -Uri $Endpoint -Method Post -ContentType 'application/json; charset=utf-8' -Headers @{Accept='application/json, text/event-stream'} -Body $bytes -TimeoutSec 40
    } catch { throw 'MCP HTTP request failed. Inspect Unity before retrying; mutation outcome may be unknown.' }
    $timer.Stop()
    $raw = [string]$wire.Content
    $response = $raw | ConvertFrom-Json
    if ($response.id -ne $script:rpcId -or $response.jsonrpc -ne '2.0') { throw 'RPC identity mismatch' }
    $text = @($response.result.content | Where-Object { $_.type -eq 'text' })
    $data = $null
    if ($text.Count -gt 0) { $data = $text[0].text | ConvertFrom-Json }
    $row = [pscustomobject]@{label=$Label;method=$Method;round_trips=1;native_operations=$null;request_bytes=$bytes.Length;response_bytes=[Text.Encoding]::UTF8.GetByteCount($raw);elapsed_ms=$timer.ElapsedMilliseconds;is_error=[bool]($response.error -or $response.result.isError)}
    if ($Label) { $script:metrics.Add($row) }
    return [pscustomobject]@{rpc=$response;data=$data;metrics=$row}
}
function Call([string]$Name,[hashtable]$Args,[string]$Label='',[switch]$ExpectError) {
    $r = Rpc 'tools/call' @{name=$Name;arguments=$Args} $Label
    if ($ExpectError) { if (-not $r.metrics.is_error) { throw "Expected rejection: $Name" } }
    elseif ($r.metrics.is_error) { throw "Tool failed: $Name / $($Args.action): $($r.data.error)" }
    if ($Name -eq 'batch') { $r.metrics.native_operations = @($Args.calls).Count }
    elseif ($Name -eq 'author' -and $Args.action -eq 'build' -and $null -ne $r.data.created) { $r.metrics.native_operations = [int]$r.data.created }
    elseif ($Name -eq 'scene' -and $Args.action -eq 'resolve') { $r.metrics.native_operations = @($Args.paths).Count }
    else { $r.metrics.native_operations = 1 }
    return $r
}
function Require([bool]$Condition,[string]$Message) { if (-not $Condition) { throw $Message } }
$init = Rpc 'initialize' @{protocolVersion='2025-11-25';capabilities=@{};clientInfo=@{name='tp-mcp-ai-qa';version=$ExpectedVersion}}
Require ($init.rpc.result.serverInfo.version -eq $ExpectedVersion) 'Wrong TP-MCP version'
$scene = (Call 'scene' @{action='list';limit=1}).data
Require ($scene.path -ceq $ExpectedScene -and -not $scene.dirty) 'Expected a saved clean disposable scene'
$health = (Call 'project' @{action='health'}).data
Require (-not $health.compiling -and -not $health.importing -and -not $health.playing_last_observed) 'Unity must be idle Edit Mode'
$domain = $scene.domain
Require (-not [string]::IsNullOrWhiteSpace($domain)) 'Missing domain token'
$catalog = (Call 'project' @{action='schema';summary_only=$true}).data
Require ($catalog.built_in_count -eq 36 -and $catalog.catalog_sha256) 'Catalog fingerprint missing'
$same = (Call 'project' @{action='schema';summary_only=$true;known_catalog_sha256=$catalog.catalog_sha256}).data
Require ($same.catalog_changed -eq $false) 'Catalog fingerprint changed unexpectedly'
$pb = (Call 'probuilder' @{action='status'}).data
Require ([bool]$pb.available) 'Install a compatible ProBuilder 5.2 package for this test'
$rootName = 'TPMCP_AI_QA_' + [guid]::NewGuid().ToString('N')
$root = $null
try {
    $dry = (Call 'author' @{action='validate';expected_domain=$domain;items=@(@{kind='empty';name=$rootName;ref='root'})}).data
    Require ($dry.ok -and $dry.validated -eq 1 -and $dry.created -eq 0) 'Dry run did not validate without writes'
    $missing = (Call 'scene' @{action='find';exact=$true;query=$rootName}).data
    Require (@($missing.objects).Count -eq 0) 'Dry run created an object'
    $stale = (Call 'gameobject' @{action='create';name=$rootName;expected_domain='stale-domain'} '' -ExpectError).data
    Require ($stale.code -eq 'STALE_DOMAIN' -and $stale.executed -eq $false) 'Stale domain guard did not reject before dispatch'
    $made = (Call 'author' @{action='build';expected_domain=$domain;items=@(@{kind='empty';name=$rootName;ref='root'})} 'create_root').data
    Require ($made.ok -and $made.created -eq 1) 'Root build failed'
    $root = $made.refs.root
    foreach ($detail in @('full','compact')) {
        $calls = @()
        for ($i=0;$i -lt 25;$i++) {
            $calls += @{tool='probuilder';arguments=@{action='create';shape='cube';name=('Batch_'+$detail+'_'+$i);size=@(1,1,1);position=@($i*2,0,0);parent_id=$root;response_detail=$detail}}
        }
        $batch = Call 'batch' @{calls=$calls;expected_domain=$domain} ('batch25_'+$detail)
        Require ($batch.data.completed -eq 25) '25-object batch failed'
    }
    $native = Call 'author' @{action='build';expected_domain=$domain;defaults=@{kind='probuilder';shape='cube';parent=$rootName;size=@(1,1,1)};items=@(@{name='Native_{i:02}';pattern=@{type='linear';count=25;start=@(0,0,5);step=@(2,0,0)}})} 'author25_compact'
    Require ($native.data.created -eq 25 -and $native.data.ok) 'Native build failed'
    Require ($native.metrics.response_bytes -lt 2000) 'Native compact result exceeds 2 KB goal'
    $paths=@();for($i=0;$i -lt 11;$i++){$paths+=($rootName+'/Native_'+$i.ToString('D2'))}
    $lookupCalls=@()
    foreach($path in $paths){$lookupCalls+=@{tool='scene';arguments=@{action='find';query=$path;exact=$true;response_detail='full';limit=2}}}
    $legacyLookup=Call 'batch' @{calls=$lookupCalls;expected_domain=$domain} 'lookup11_full'
    Require ($legacyLookup.data.completed -eq 11) 'Full lookup baseline failed'
    foreach($entry in $legacyLookup.data.results){Require (@($entry.result.objects).Count -eq 1) 'Full lookup must identify exactly one object'}
    $resolved=(Call 'scene' @{action='resolve';paths=$paths;expected_domain=$domain} 'resolve11').data
    Require (@($resolved.results | Where-Object { $_.id }).Count -eq 11) 'Bulk scene paths did not resolve'
    for($i=0;$i -lt 11;$i++){Require ($legacyLookup.data.results[$i].result.objects[0].id -eq $resolved.results[$i].id) 'Full and compact lookup identity mismatch'}
    $colliderMesh=(Call 'probuilder' @{action='mesh_collider';target_path=$paths[0];expected_domain=$domain} 'mesh_collider_no_revision').data
    Require ([bool]$colliderMesh.object.id) 'Collider-only operation without topology revision failed'
    $detail=(Call 'gameobject' @{action='inspect';target_path=$paths[0];expected_domain=$domain}).data
    Require ($detail.name -eq 'Native_00') 'Exact path target failed'
    $posts=(Call 'author' @{action='build';expected_domain=$domain;defaults=@{kind='probuilder';parent=$rootName;shape='cylinder';radius=0.04;size=@(0.08,1.2,0.08)};items=@(@{name='Post_{i:02}';pattern=@{type='radial';count=24;center=@(0,0,15);radius=7.94}})} 'radial24').data
    Require ($posts.created -eq 24) 'Radial pattern failed'
    $lights=(Call 'author' @{action='build';expected_domain=$domain;defaults=@{kind='light';parent=$rootName;type='Point';intensity=1;range=5;color=@(1,0.8,0.6)};items=@(@{name='Light_{i:02}';pattern=@{type='linear';count=13;start=@(0,2,0);step=@(2,0,0)}})} 'lights13').data
    Require ($lights.created -eq 13) 'Bulk light creation failed'
    $probe=(Call 'lighting' @{action='probe_create';name='QA_Probe';parent_path=$rootName;size=@(8,4,8);resolution=64;box_projection=$true;expected_domain=$domain} 'probe_create').data
    Require ([bool]$probe.object_id) 'Probe creation returned no object'
    $shapes=@(
        @{shape='hemisphere';name='Dome';radius=2;segments=24;rings=8;faces='both';collider='none'},
        @{shape='lathe';name='Lathe';segments=24;profile=@(@(0.4,0),@(0.7,1),@(0.4,2));collider='none'},
        @{shape='sweep';name='Profile';profile=@(@(0,0),@(1,0),@(1,0.2),@(0.2,0.2),@(0.2,1),@(0,1));path_points=@(@(0,0,0),@(0,0,3));collider='none'},
        @{shape='cube';name='Bevel';size=@(2,2,2);bevel_width=0.05;uv_tile_m=1;collider='none'},
        @{shape='cylinder';name='Smooth';radius=1;size=@(2,2,2);segments=24;smoothing_angle=30;collider='none'}
    )
    foreach($shape in $shapes){$shape.action='create';$shape.parent_id=$root;$shape.expected_domain=$domain;$created=Call 'probuilder' $shape ('geometry_'+$shape.name);Require ([bool]$created.data.object.id) "No geometry ID: $($shape.name)"}
    $mesh=(Call 'probuilder' @{action='faces';target_path=($rootName+'/Dome');limit=100;fields=@('center_local','normal_local');expected_domain=$domain} 'faces_projected').data
    Require ($mesh.revision -and @($mesh.items).Count -gt 0) 'Projected mesh faces missing'
    $cube=(Call 'gameobject' @{action='create';primitive='cube';name='RemoveCollider';parent_id=$root;response_detail='full';expected_domain=$domain}).data
    $collider=@($cube.components | Where-Object { $_.type -eq 'UnityEngine.BoxCollider' })[0]
    $removed=(Call 'component' @{action='remove';id=$collider.id;confirm=$true;expected_domain=$domain}).data
    Require ([bool]$removed.removed) 'Collider removal failed'
    if($IncludeTMP){
        $textArgs=@{kind='text';name='QA_Sign';text='TP-MCP QA';parent=$rootName;font_size=3;scale=0.25;ref='sign'}
        if($FontPath){$textArgs.font_path=$FontPath}
        $text=(Call 'author' @{action='build';items=@($textArgs);response_detail='full';expected_domain=$domain} 'text_3d').data
        Require ([bool]$text.refs.sign) 'TMP creation failed'
    }
    $capture=Call 'capture' @{position=@(10,6,-10);look_at=@(10,1,10);field_of_view=65;width=640;height=360;expected_domain=$domain} 'posed_capture'
    Require (@($capture.rpc.result.content | Where-Object { $_.type -eq 'image' }).Count -eq 1) 'Posed capture produced no image'
    Write-Host 'PASS: targeted AI authoring, compact responses, references, patterns, probes, geometry, removal, and capture.'
}
finally {
    if($null -ne $root){
        # Never retry cleanup against a stale domain or a different active scene.
        try {
            $current=(Call 'scene' @{action='list';limit=1}).data
            if($current.path -ceq $ExpectedScene -and $current.domain -ceq $domain){Call 'gameobject' @{action='delete';target_path=$rootName;expected_domain=$domain} | Out-Null}
            else{Write-Warning "Cleanup skipped: scene/domain changed. Inspect $rootName manually."}
        } catch { Write-Warning "Cleanup uncertain. Inspect $rootName in the disposable scene; do not save automatically." }
    }
    $script:metrics | Format-Table label,round_trips,native_operations,request_bytes,response_bytes,elapsed_ms,is_error -AutoSize
    if($ReportPath){@($script:metrics) | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $ReportPath -Encoding UTF8}
}
