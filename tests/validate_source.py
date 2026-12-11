"""Static source/package checks only; not a Unity compiler or live MCP test."""
import json, re, pathlib, hashlib
root=pathlib.Path(__file__).resolve().parents[1]
pkg=root/'com.timingplanet.projectbridge'
manifest=json.loads((pkg/'package.json').read_text(encoding="utf-8"))
assert manifest['name']=='com.timingplanet.projectbridge' and manifest['version']=='1.1.0-beta.8'
assert manifest['dependencies']=={'com.unity.nuget.newtonsoft-json':'3.0.2'}
asm=json.loads((pkg/'Editor/ProjectBridge.Editor.asmdef').read_text(encoding="utf-8")); assert asm['includePlatforms']==['Editor']
files=list((pkg/'Editor').glob('*.cs')); assert len(files)==53  # 1.0.4: bounded operation receipt journal
# Strip strings, chars and comments before checking delimiters (not a C# parser).
lex=re.compile(r'//[^\n]*|/\*.*?\*/|@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|\'(?:\\.|[^\'\\])*\'',re.S)
for f in files:
    s=lex.sub('',f.read_text(encoding="utf-8")); stack=[]
    for char in s:
        if char in '([{': stack.append(char)
        elif char in ')]}': assert stack and stack.pop()=={')':'(',']':'[','}':'{'}[char], f
    assert not stack, f
catalog=(pkg/'Editor/ToolCatalog.cs').read_text(encoding="utf-8")
expected={'presentation','lod','physics','scenario','test_runner','packages','api','author','environment','model_materials','vrchat_preflight','sketchfab','integrations','lighting','audio','terrain','asset_importer','mesh','polyhaven','probuilder','editor_code','runtime_test','performance','world_network','world_ui', 'project', 'material', 'udonsharp', 'prefab', 'vrchat_component', 'expressions', 'batch', 'capture', 'gameobject', 'component', 'console', 'animation', 'vrchat_world', 'assets', 'diagnostics', 'udon_behaviour', 'vrchat_avatar', 'scene'}
assert set(re.findall(r'Tool\("([a-z_]+)"',catalog))==expected
assert set(re.findall(r'case "([a-z_]+)": return',catalog))>=expected
server=(pkg/'Editor/BridgeServer.cs').read_text(encoding="utf-8")
for needle in ['http://127.0.0.1:', 'RequestGuard.Reject(', 'Headers["Host"]', 'Headers["Origin"]', 'beforeAssemblyReload += BeforeReload', 'EditorApplication.update += Pump', 'Task.Delay(5000)', 'Interlocked.CompareExchange', 'AllowSourceWrites']:
    assert needle in server, needle
udon=(pkg/'Editor/UdonTools.cs').read_text(encoding="utf-8")
for needle in ['AllowSourceWrites','Assets/ProjectBridge/','expected_sha256','File.Replace','FileMode.CreateNew','ReparsePoint']:
    assert needle in udon, needle
meta=[f for f in pkg.rglob('*.meta')]; guids=[re.search(r'^guid: ([0-9a-f]{32})$',f.read_text(encoding="utf-8"),re.M).group(1) for f in meta]
assert len(guids)==len(set(guids))
assert all(pathlib.Path(str(f)+'.meta').exists() for f in pkg.rglob('*') if f.suffix!='.meta')
print(f'Static checks passed: {len(files)} C# files, {len(expected)} tool declarations and dispatch routes, {len(meta)} unique Unity metadata files, package metadata and source guards.')

imports=(pkg/"Editor/ScriptImports.cs").read_text(encoding="utf-8")
for needle in ["AssetDatabase.Refresh()", "AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport)", "CompilationPipeline.RequestScriptCompilation()", "SessionState", "domain_reload_since_request", "job_hash_matches", "not_imported"]: assert needle in imports, needle
assert "ScriptImports.Status(sourcePath)" in (pkg/"Editor/UdonIntegration.cs").read_text(encoding="utf-8")
assert "EventSystem" in catalog and "sdk_packages" in catalog
print("Script import, diagnostic and duplicate EventSystem source guards passed.")

for name, guards in {"ClientConfig.cs":["File.Replace", "CODEX_HOME", "default_tools_approval_mode", "File.ReadAllText(path)!=before"], "BridgeActivity.cs":["SessionState", "rows.Count>60"], "BridgeDashboard.cs":["Configure Codex", "Automatically approve TP-MCP tools", "Recent"], "WorkflowOps.cs":["ensure_interaction", "m_PersistentCalls.m_Calls", "m_RaycastTarget"], "ScriptImports.cs":["awaiting_domain_reload", "compilation_finished_after_dispatch"]}.items():
    text=(pkg/'Editor'/name).read_text(encoding="utf-8")
    for guard in guards: assert guard.lower() in text.lower(), (name,guard)
print("0.3.0 setup, activity, UI and import guard checks passed.")

for name,guards in {"AvatarOps.cs":["CalculateTransformPath","GetBlendShapeIndex","replace","specialAnimationLayers","Missing scripts"],"ClipOps.cs":["RequireEditable","SetObjectReferenceCurve","PPtrCurve","m_IsActive","blendShape.","m_Materials.Array.data"],"AnimationOps.cs":["set_parameter_default","set_target_curve","default_state","replace"],"VrchatTools.cs":["event_systems","Multiple enabled EventSystems"],"ScriptImports.cs":["observedAfterRequest && compilerErrors ? \"compilation_errors\""]}.items():
    source=(pkg/'Editor'/name).read_text(encoding="utf-8")
    for guard in guards: assert guard in source,(name,guard)
print("0.4.0 avatar, clip, layer replacement and diagnostics source guards passed.")

assert 'new[]{"console","diagnostics","vrchat_preflight"}.Contains(name)' in catalog
assert 'Action("inspect","inventory","blendshapes","audit","set_blendshape","assign_layer","playable_controllers","set_blendshapes","dynamics")' in catalog
assert '"set_target_curve","set_parameter_default"' in catalog
print("Mixed-action annotation and new action schema checks passed.")

world=(pkg/'Editor/WorldOps.cs').read_text(encoding="utf-8")
for guard in ['configure_pickup','set_spawns','Duplicate spawn objects','replace=true','EditorOps.Atomic','ToolCatalog.Write()','networked=false does not remove','serialized_sync_mode','physical_total','udon_total']: assert guard in world, guard
assert 'case "world_network": return WorldOps.Run(action,a);' in catalog
assert 'Action("audit","inspect_pickup","configure_pickup","set_spawns")' in catalog
templates=(pkg/'Editor/UdonTemplates.cs').read_text(encoding="utf-8")
expected_templates={'interact','local_toggle','synced_toggle','teleport','light_toggle','synced_light','synced_animator','local_group_toggle','pickup_reset','ambient_zones','ambient_zones_v2'}
assert set(re.findall(r'case "([a-z_0-9]+)": return prefix',templates))==expected_templates
assert set(re.findall(r'\["template"\]="([a-z_0-9]+)"',templates))==expected_templates
for name in expected_templates: assert '"'+name+'"' in catalog
for guard in ['Networking.IsOwner','RequestSerialization','OnDeserialization','target.Respawn()','transform.IsChildOf']: assert guard in templates
assert 'if(action=="templates") return UdonTemplates.Describe();' in udon
assert 'GetBool(Pref + "auto", true)' in server
assert 'material_path' in (pkg/'Editor/VrchatTools.cs').read_text(encoding="utf-8")
assert 'shapeType' in (pkg/'Editor/WorkflowOps.cs').read_text(encoding="utf-8")
print('0.5.0 world networking routes, templates, setup and safety source guards passed.')

for name, guards in {"RuntimeOps.cs":["RequirePlay(true)","ToolCatalog.Write(true)","click.Invoke()","IsInteractable","JToken.DeepEquals","EditorApplication.Step()","ClientSimMain"],"PerformanceOps.cs":["GetIndexCount","sharedMaterials","GetTexturePropertyNames","GetRuntimeMemorySizeLong","GetPlatformTextureSettings","Static inventory only"],"BridgeLogs.cs":["generation != Generation","after < first-1","++sequence","Take(limit+1)"],"WorkflowOps.cs":["\"udon_behaviour\",\"runtime_test\"" ]}.items():
    source=(pkg/'Editor'/name).read_text(encoding="utf-8")
    for guard in guards: assert guard in source,(name,guard)
print('0.6.0 runtime permission, log cursor, performance and batch source guards passed.')

advanced=(pkg/'Editor/AdvancedCode.cs').read_text(encoding="utf-8")
for guard in ['AssemblyBuilderFlags.EditorAssembly','Library/ProjectBridge/CodeJobs/','SessionState','outcome_unknown','interrupted','!Available','confirm','expected_sha256','FileMode.CreateNew','ReparsePoint','MaxSourceBytes','MaxDllBytes','Completions.Enqueue','source_sha256','dll_sha256','Assembly.Load(dll)','method.Invoke(null,null)','partial side effects','state == "building" || state == "running"']:
    assert guard in advanced, guard
assert advanced.index('job["state"] = "running";') < advanced.index('Assembly.Load(dll)') < advanced.index('method.Invoke(null,null)')
assert advanced.count('method.Invoke(null,null)')==1
assert 'EditorPrefs.SetBool(AccessKey,value)' in advanced and 'internal static bool Available => Enabled && BridgeServer.AllowWrites && BridgeServer.AllowSourceWrites' in advanced
assert '"runtime_test","editor_code"' in (pkg/'Editor/WorkflowOps.cs').read_text(encoding="utf-8")
assert 'Trusted C# execution (persistent)' in (pkg/'Editor/BridgeDashboard.cs').read_text(encoding="utf-8")
assert 'case "editor_code": return AdvancedCode.Run(action,a);' in catalog
print('0.7.0 compile/execute separation, domain interruption, artifact hash, permission and batch source guards passed.')

registry=(pkg/'Editor/BridgeExtensions.cs').read_text(encoding="utf-8")
for guard in ['TypeCache.GetMethodsWithAttribute<BridgeToolAttribute>()','^ext_[a-z0-9_]{1,60}$','entries.Remove(group.Key)','ToolCatalog.Write()','BridgeServer.AllowSourceWrites','DuplicatePropertyNameHandling.Error','public sealed class BridgeToolAttribute','method.IsStatic','entry.Method.Invoke','additionalProperties']:
    assert guard in registry,guard
assert 'if (!IsBuiltIn(name)) return BridgeExtensions.Call(name, a);' in catalog
assert '!ToolCatalog.IsBuiltIn(o.Value<string>("tool"))' in (pkg/'Editor/WorkflowOps.cs').read_text(encoding="utf-8")
assert 'EditorPrefs.SetBool(AccessKey,value)' in registry and 'Enabled&&BridgeServer.AllowWrites&&BridgeServer.AllowSourceWrites' in registry
assert 'method == "initialize" || method == "ping")' in server
assert 'Copy setup diagnostics' in (pkg/'Editor/BridgeDashboard.cs').read_text(encoding="utf-8")
assert manifest['vpmDependencies']=={}
print('0.8.0 extension permissions, main-thread catalog, batch exclusion and VPM metadata guards passed.')

# 0.9.0 hardening checks (source shape only, not execution).
assert 'ValidateArgument(field.Value, spec, field.Name)' in catalog
assert catalog.index('ValidateArgument(field.Value, spec, field.Name)') < catalog.index('switch (name)')
assert 'value.Type == JTokenType.Boolean' in catalog and 'Non-finite number' in catalog
assert 'DateParseHandling.None' in server and 'MaxDepth = 64' in server
assert 'epoch != Volatile.Read(ref generation)' in server
assert 'i < 4 && (i==0||slice.Elapsed.TotalMilliseconds<8) && !EditorApplication.isCompiling && !EditorApplication.isUpdating' in server
assert 'awaiting_asset_import' in imports and 'TotalSeconds >= 15' in imports
assert 'prior.Value<string>("sha256")' in imports and 'nextAssetCheck' in imports
logs=(pkg/'Editor/BridgeLogs.cs').read_text(encoding="utf-8")
assert logs.index('errorCount++') < logs.index('if (Diagnostics.Count < 300)')
assert '["error_count"] = errorCount' in logs and 'compilation.Value<int?>("error_count")' in imports
assert 'Version = "' + manifest['version'] + '"' in server
print('0.9.0 input validation, compiler totals, bounded import wait and generation guards passed.')

for guard in ['desired = AutoStart', 'EditorApplication.delayCall += TickServer', 'TickServer();', 'nextStart = now + delay', 'beforeAssemblyReload += BeforeReload', 'shuttingDown = true', 'acceptFailedEpoch', 'response.KeepAlive = false', 'path + "/health"', 'Volatile.Read(ref healthJson)', 'Task.Delay(25000)', 'SessionState.SetString(LifecycleKey', 'Record("reload_begin")', 'Record("listening")']: assert guard in server, guard
assert server.index('shuttingDown = true; Record("reload_begin")') < server.index('private static void CloseListener()')
assert 'if (desired && !Running && !EditorApplication.isCompiling && !EditorApplication.isUpdating && now >= nextStart)' in server
assert 'Copy reload diagnostics' in (pkg/'Editor/BridgeDashboard.cs').read_text(encoding="utf-8")
assert '["server_recovery"] = BridgeServer.Recovery()' in catalog
assert 'TotalSeconds < 1' in imports
print('0.9.1 reload watchdog, health snapshot, shutdown, bounded queue and diagnostics source guards passed.')

# 0.9.2 targeted regression guards; these do not exercise Unity runtime behavior.
assert 'GetComponent<Rigidbody>()??' not in world
assert 'if(rb==null) { Undo.AddComponent<Rigidbody>(target); rb=target.GetComponent<Rigidbody>(); }' in world
runtime=(pkg/'Editor/RuntimeOps.cs').read_text(encoding="utf-8")
for guard in ['SessionState.SetString(Key','playModeStateChanged+=OnState','job["state"]="dispatched"','EditorApplication.isPlaying=target','timed_out','ScriptImports.HasPending','event_systems']:
    assert guard in runtime, guard
assert runtime.index('job["state"]="dispatched"') < runtime.index('EditorApplication.isPlaying=target')
assert 'PlayTransitions.Request(action == "play")' in catalog
assert catalog.count('Action("local","world")')==8
assert 'world_position' in catalog and 'anchored_position' in catalog
assert 'ToolCatalog.Place(go.transform,pos,rot,a)' in (pkg/'Editor/VrchatTools.cs').read_text(encoding="utf-8")
assert 'ToolCatalog.UiObject' in (pkg/'Editor/WorkflowOps.cs').read_text(encoding="utf-8")
assert 'ToolCatalog.UiButton' in runtime
ops=(pkg/'Editor/EditorOps.cs').read_text(encoding="utf-8")
for guard in ['AssetDatabase.MoveAssetToTrash(path)','expected_guid','confirm=true','GetDependencies(x,false)','isDirty','candidates.Length>5000']:
    assert guard in ops,guard
assert 'Value<string>("action")=="trash"' in (pkg/'Editor/WorkflowOps.cs').read_text(encoding="utf-8")
assert '"save", "trash_preview", "trash", "dirty"' in catalog
assert 'EditorOps.Trash(a, true)' in catalog and '["asset_actions"]' in catalog
assert 'if(preview || refs.Length>0)return' in ops
assert ops.index('if(preview || refs.Length>0)return') < ops.index('AssetDatabase.MoveAssetToTrash(path)')
assert 'if(!preview && a.Value<bool?>("confirm")!=true)' in ops
for guard in ['EventWarningKey','There can be only one active Event System','at_warning','deferred_snapshot','while(history.Count>12)','capturingEventWarning']:
    assert guard in logs,guard
assert 'event_system_warning_history' in ops and 'event_system_warning_history' in runtime
print('0.9.3 cleanup schema, non-mutating preview and bounded warning evidence source guards passed.')
print('0.9.2 pickup, tracked play transitions, coordinates, UI reference and trash source guards passed.')

# 0.9.4 qualification fixes: source-shape guards, not live Unity assertions.
assert 'pos = pos ?? Vector3.zero; rot = rot ?? Vector3.zero; scale = scale ?? Vector3.one' in catalog
assert 'localRotation=asset.transform.localRotation' in ops and 'localScale=asset.transform.localScale' in ops
assert 'DirtyAssets()' in ops and 'AssetDatabase.SaveAssetIfDirty(AssetDatabase.GUIDFromAssetPath(path))' in catalog
assert 'ext!=".anim"&&ext!=".controller"' in ops and '"blocked_by"]="dirty_assets"' in ops
workflow=(pkg/'Editor/WorkflowOps.cs').read_text(encoding="utf-8")
integration=(pkg/'Editor/UdonIntegration.cs').read_text(encoding="utf-8")
assert workflow.index('UdonIntegration.ValidateEvent(target,evt)') < workflow.index('UnityEventTools.AddStringPersistentListener')
assert 'GetExportedSymbols' in integration and 'Udon event not exported' in integration and 'unverified_program_unavailable' in integration
assert 'event_validation' in workflow and 'scene_view_camera' in workflow and 'Unknown or extension batch tool' in workflow
assert 'ResolveRenderer' in (pkg/'Editor/ClipOps.cs').read_text(encoding="utf-8") and 'material_slot' in runtime and 'animator_state' in runtime
assert 'event_systems_before' in runtime and 'unique_name' in catalog
assert 'c.GetComponents<Renderer>().Any(r=>r.enabled)' in (pkg/'Editor/PerformanceOps.cs').read_text(encoding="utf-8")
print('0.9.4 transform, export validation, asset save/cleanup, runtime observation and diagnostic source guards passed.')

# 0.9.5 source regression guards. Real transforms and Animator require Unity.
for guard in ['WorldAxisScale','parent.TransformVector(r*Vector3.right)','scale.x/factors.x','ApplyScale(go.transform,scale.Value,a)','"world_scale"','EditorOps.Atomic("TP-MCP edit object"','"dirty_remaining_for_path"','"dirty_scope"','"product_name"] = "TP-MCP"']: assert guard in catalog,guard
for name in ['EditorOps.cs','VrchatTools.cs','WorkflowOps.cs']: assert 'ToolCatalog.ApplyScale(' in (pkg/'Editor'/name).read_text(encoding="utf-8")
for guard in ['ResolveComponent<Animator>','state.Value.IsName(expected)','state.Value.shortNameHash==Animator.StringToHash(expected)','allow_paused','"full_path_hash"']: assert guard in runtime,guard
assert '"blocked_by"]="dirty_scenes"' in ops and '"dirty_assets"]=DirtyAssets()' in ops
assert manifest['displayName']=='TP-MCP - Unity & VRChat'
assert 'TimingPlanet.ProjectBridge.' in server and 'Assets/ProjectBridge/' in udon
assert '[mcp_servers.project-bridge]' in (pkg/'Editor/ClientConfig.cs').read_text(encoding="utf-8")
print('0.9.5 world axis, named Animator assertion, paused invocation, cleanup and rebrand source guards passed.')

# Optional ProBuilder integration; no SDK assembly reference or manifest dependency.
pb=(pkg/'Editor/ProBuilderOps.cs').read_text(encoding="utf-8")
assert 'com.unity.probuilder' not in manifest['dependencies']
assert 'Unity.ProBuilder' not in (pkg/'Editor/ProjectBridge.Editor.asmdef').read_text(encoding="utf-8")
for guard in ['RequireRevision(mesh,a)','EditorOps.Atomic','ToolCatalog.Write()','Undo.RegisterCompleteObjectUndo','Persistent mesh assets','Shared mesh detected','GenerateCube','GenerateStair','GenerateArch','DeleteFaces','SetMaterial','RefreshMask','sharedVertices','confirm=true']:
    assert guard in pb, guard
assert 'case "probuilder": return ProBuilderOps.Run(action,a);' in catalog
print('0.10.0 optional ProBuilder adapter and mutation safety source checks passed.')

poly=(pkg/'Editor/PolyHavenOps.cs').read_text(encoding="utf-8")
for guard in ['Task.Run(work)','AllowAutoRedirect=false','ValidUrl(url,false)','FileMode.CreateNew','Md5(data)','Sha256(bytes)','MaxBytes','SafeRelative','RequireImport()','Powered by Poly Haven','AssetDatabase.DisallowAutoRefresh()','TPMCP-provenance.json','Destination already exists','j.Payload=null']:
    assert guard in poly,guard
assert 'case "polyhaven": return PolyHavenOps.Run(action,a);' in catalog
assert '"runtime_test","editor_code","polyhaven","asset_importer"' in workflow
print('0.11.0 online asset permissions, bounded worker, integrity and import source checks passed.')

# 0.12.0 source guards: live behavior still requires Unity.
auth=(pkg/'Editor/AuthoringOps.cs').read_text(encoding="utf-8")
for guard in ['ToolCatalog.ResolveComponent<Light>','ToolCatalog.ResolveComponent<AudioSource>','Undo.RegisterCompleteObjectUndo(d','w>64||h>64','d.SetHeights(x,y,patch)','Terrain GUID mismatch','Asset GUID mismatch','Confirm(a)','i.SaveAndReimport()','if(!m.isReadable)','Keys(settings']:
    assert guard in auth,guard
assert '"diff","diffuse","albedo"' in poly and 'MapInventory(tree,res)' in poly and 'StringComparison.OrdinalIgnoreCase' in poly
assert 'mesh.colors32' in pb and 'mesh.uv' in pb and 'dimension_contract' in pb and 'revision_scope' in pb
assert '"polyhaven","asset_importer","sketchfab"}.Contains' in workflow
assert 'o.Value<string>("tool")=="integrations"&&!IntegrationBatchAllowed' in workflow
assert 'LightingBatchAllowed(action)||action=="vizvid_playlist_inspect"||action=="vizvid_playlist_append"' in workflow
assert 'At most one VizVid append per batch' in workflow
assert 'new[]{"lighting_add","lighting_add_many","lighting_configure","lighting_inspect"}.Contains(action)' in workflow
assert 'lightingTargets>128' in workflow
print('0.12.0 planner aliases, mesh revision and authoring source guards passed.')

# 0.13.0 UI-only source and package checks. Not a Unity API compilation or rendered UI test.
dash=(pkg/'Editor/BridgeDashboard.cs').read_text(encoding="utf-8")
for label in ['Overview','Connections','Tools','Asset library','Integrations','Permissions','Activity','Updates','Settings']:
    assert f'case "{label}":' in dash, label
for guard in ['UnityEngine.UIElements','public void CreateGUI()','ticker?.Pause()','Every(1000)','ToolCatalog.Describe()','inputSchema','ClientConfig.Apply','BridgeServer.RotateToken','EditorUtility.DisplayDialog','BridgeServer.AllowWrites','BridgeServer.AllowSourceWrites','AdvancedCode.Enabled','BridgeExtensions.Enabled','PolyHavenOps.Run("search"','PolyHavenOps.Run("plan"','PolyHavenOps.Run("download"','PolyHavenOps.Run("import"','["confirm"]=true','SearchPage(resultType,resultQuery','Copy setup diagnostics','enableRichText=false','ReleaseUpdates.Snapshot()']:
    assert guard in dash, guard
assert '[MenuItem("Tools/TP-MCP/Control Center")]' in dash and '[MenuItem("Tools/Project Bridge/Control Center")]' in dash
assert '["asset_type"]=type,["query"]=query,["limit"]=limit' in poly
assert 'HttpWebRequest' not in dash and 'File.WriteAll' not in dash and 'Task.Run' not in dash
print('0.13.0 dashboard routing, shared jobs and permission source guards passed.')

# 0.14.0 read-only update checks, fixed source and user-controlled package management.
updates=(pkg/'Editor/ReleaseUpdates.cs').read_text(encoding="utf-8")
for guard in ['https://api.github.com/repos/TimingPlanet/TP-MCP/releases?per_page=100','AllowAutoRedirect=false','Task.Run(()=>Fetch())','TimeSpan.FromMinutes(60)','TimeSpan.FromSeconds(15)','EditorApplication.isPlayingOrWillChangePlaymode','ParseReleases','Compare(b.Value<string>','m.Groups[1].Value=="0"','SHA256.Create()','128L*1024*1024','state="unavailable"']:
    assert guard in updates,guard
assert 'File.Write' not in updates and 'PackageManager.Client.Add' not in updates
for guard in ['ReleaseUpdates.Auto','ReleaseUpdates.Preview','ReleaseUpdates.Verify','Copy VCC repository URL','ReleaseUpdates.Check(true)','ReleaseUpdates.Compare']:
    assert guard in dash,guard
workflow=(root/'.github/workflows/prepare-release.yml').read_text(encoding="utf-8")
assert 'contents: read' in workflow and 'workflow_dispatch' in workflow and 'prepare_release.py' in workflow
print('0.14.0 update metadata, version comparison, checksum and publication source guards passed.')

# 0.15.0 optional integrations, bounded discovery and edge actions (static guards only).
sketch=(pkg/'Editor/SketchfabOps.cs').read_text(encoding="utf-8"); addons=(pkg/'Editor/IntegrationOps.cs').read_text(encoding="utf-8")
for guard in ['https://api.sketchfab.com/v3/','AllowAutoRedirect=false','MaxBytes','Task.Run(work)','Uri.EscapeDataString(query)','if(!Enabled)','license_status','creator','Models provided by Sketchfab','current Unity domain']:
    assert guard in sketch, guard
# 1.0.4: Sketchfab is no longer metadata-only. Require bounded authorized GLB imports, no overwrite, local credentials and attribution.
for guard in ['HttpRequestHeader.Authorization','SignedModelUrl','SupportedLicense','ValidateGlb','MaxModelBytes','FileMode.CreateNew','EditorOps.AssetPath','ToolCatalog.Write()','ImporterInstalled','ATTRIBUTION.txt','DownloadTokenConfigured','AllowAutoRedirect=false']:
    assert guard in sketch,guard
assert 'File.Write' not in sketch and 'FileMode.Create,' not in sketch
assert 'request.Headers[HttpRequestHeader.Authorization]' in sketch and 'never forward the OAuth token or personal API token' in sketch
for guard in ['SelectDownloadAuth','AuthorizationHeader(token,bearer)','SketchfabCredential.Get()','Fetch("models/"+uid+"/download",token,bearer)','No credential fallback or retry was attempted']:
    assert guard in sketch,guard
for guard in ['nadena.dev.modular-avatar','com.vrcfury.vrcfury','com.llealloo.audiolink','nadena.dev.ndmf','PrefabUtility.InstantiatePrefab','Undo.RegisterCreatedObjectUndo','ToolCatalog.Write()','EditorOps.Atomic','BindingFlags.Instance|BindingFlags.Public','EnumField(mergeMode,"Append")','delete.SetValue(c,false)','confirm=true','Target must be inside an avatar hierarchy']:
    assert guard in addons, guard
for guard in ['EdgePage','shared_vertices','BevelEdges','AppendElements","Bridge','ConnectElements","Connect','SetSelectedEdges','exactly two boundary edges','manifold edges','Topology edits require confirm=true','Topology edit produced no observable change']:
    assert guard in pb, guard
for action in ['edges','bevel_edges','bridge_edges','connect_edges','connect_faces','select_edges']:
    assert '"'+action+'"' in catalog
assert 'SketchfabOps.Enabled' in dash and 'RenderSketchfab' in dash and 'IntegrationOps.Status()' in dash
assert "VerifyStagedDownload" in sketch and "AssemblyReloadEvents.beforeAssemblyReload+=SaveDownload" in sketch and "SessionState.SetString(ReloadKey" in sketch
assert "LoadPrefabSource" in (pkg/"Editor/EditorOps.cs").read_text(encoding="utf-8") and "package_list" in catalog
assert "LightingBatchAllowed" in (pkg/"Editor/WorkflowOps.cs").read_text(encoding="utf-8")
assert 'skipped_defaults' in (pkg/'Editor/WorkflowOps.cs').read_text(encoding="utf-8") and 'HasToolArgument' in catalog
assert 'find_in_bounds' in catalog and 'OverlapsBounds' in catalog and 'component_types' in catalog
for needle in ['expected_scene_token','RequireSceneToken','collider_audit','collider_fix','ColliderSkip','exclude_terrain','max_bounds_size']:
    assert needle in catalog,needle
assert 'ResolveVizVidFrontend' in addons
assert 'InvalidateSceneToken' in server and 'sceneOpened +=' in server
assert 'STALE_SCENE' in (pkg/'Editor/Rpc.cs').read_text(encoding="utf-8")
for needle in ['playListUrlOffsets','playListPlayerIndex','playListUrlsQuest','VizVidPlaylist','PlaylistUrl','UdonIntegration.SyncProxy(c,backing)','Append requires confirm=true']:
    assert needle in addons,needle
print('0.15.0 optional package, Sketchfab discovery and ProBuilder edge source guards passed.')

# 0.16.0: static guards; the Unity GPU readback, prefab, room and bake paths require live tests.
mat=(pkg/'Editor/MaterialReconstruction.cs').read_text(encoding="utf-8"); env=(pkg/'Editor/EnvironmentOps.cs').read_text(encoding="utf-8"); preflight=(pkg/'Editor/PreflightOps.cs').read_text(encoding="utf-8")
for guard in ['RenderTextureReadWrite.Linear','GL.sRGBWrite=oldSrgb','255-rough[i].r','_METALLICGLOSSMAP','TextureImporterAlphaSource.FromInput','FileMode.CreateNew','Model GUID mismatch','Stale or duplicate renderer/slot assignment','NewPreviewScene()','ClosePreviewScene(preview)','SaveAsPrefabAsset(instance,path,out bool ok)','slots.Distinct().Count()!=1','ambiguous texture sets']:
    assert guard in mat,guard
for guard in ['expected_scene','confirm=true required','Lightmapping.BakeAsync()','Lightmapping.Cancel()','normal.Length!=1','EditorSceneManager.MarkSceneDirty','["undoable"]=false']:
    assert guard in env,guard
for guard in ['GameObjectUtility.GetMonoBehavioursWithMissingScriptCount','missing_spawn','compiler_errors','official_sdk_validation','No build or upload started']:
    assert guard in preflight,guard
assert 'Lightmapping.Bake' not in preflight and 'ToolCatalog.Write()' not in preflight
for guard in ['static JObject Room','Create room root','Create room piece','Door opening must fit','Wall("north"','interior_size','BoxCollider']:
    assert guard in pb,guard
assert 'MaterialReconstruction.Create' in poly and 'MaterialReconstruction.TryModel' in poly
assert 'new[]{"environment","model_materials"}.Contains' in (pkg/'Editor/WorkflowOps.cs').read_text(encoding="utf-8")
print('0.16.0 material reconstruction, room, environment and preflight source guards passed.')

# 0.17.0 source checks: not live Unity proof.
for guard in ['EditorUtility.CollectDependencies','using(var serialized=new SerializedObject(obj))','dirty_target','live_dependency','no_observed_dependency','allow_unrelated_dirty','dirty_classification','obj is TerrainData','Directory.EnumerateFileSystemEntries(path).Any()','dirtyObjects.Length>128']:
    assert guard in ops,guard
assert ops.index('if(relevant||(!scoped&&dirty.Count>0))')<ops.index('AssetDatabase.MoveAssetToTrash(path)')
assert ops.index('GetDependencies(x,false)')<ops.index('AssetDatabase.MoveAssetToTrash(path)')
for guard in ['SharedA,SharedB','endpoints_local','Bridge edges belong to the same face','Native ProBuilder Bridge returned no face','exactly two boundary edges']:
    assert guard in pb,guard
assert 'renderer_path' in catalog and 'allow_unrelated_dirty' in catalog and 'identity check' in catalog
assert 'asset_importer' in mat and 'AssetDatabase.GetAssetPath(t)' in mat
assert 'while(trace.Count>32)' in logs and 'event_system_startup_trace' in runtime and 'event_system_startup_trace' in ops
print('0.17.0 scoped cleanup, bridge diagnostics, model assignment and startup trace source checks passed.')

# 0.18.0 source guards, not live Unity verification.
cred=(pkg/'Editor/SketchfabCredential.cs').read_text(encoding="utf-8")
for guard in ['CredReadW','CredWriteW','CredDeleteW','RuntimePlatform.WindowsEditor','Array.Clear','PersistentAvailable']:
    assert guard in cred,guard
assert 'EditorPrefs' not in cred and 'SessionState' not in cred and 'File.Write' not in cred
for guard in ['auth_test','Fetch("me",token)','Invalid or expired cursor','limit must be 1–24','downloadable_only','next==cursor?null:next']:
    assert guard in sketch,guard
assert 'exception.Message' not in sketch and 'GetBaseException().Message' not in sketch
for guard in ['ShapeMaterial','Default-Material.mat','pipeline.defaultMaterial','material_slots','UsableMaterial']:
    assert guard in pb,guard
for guard in ['allow_lighting_changes','allow_existing_lighting','Lightmapping.bakeCompleted','Lightmapping.buildProgress','completion_event_observed','idle_without_completion_event','detach_bake_data','lighting_guid_after','asset_deleted']:
    assert guard in env,guard
assert 'Lightmapping.Clear' not in env and 'DeleteAsset' not in env
for guard in ['workspace.style.alignItems=Align.Stretch','isPasswordField=true','SketchfabCredential.Store','SketchfabCredential.Forget','Test API connection']:
    assert guard in dash,guard
assert '["allow_unrelated_dirty"] = Prop' in catalog and '["downloadable"] = Prop' in catalog
print('0.18.0 default materials, guarded bake tracking, authentication and pagination source guards passed.')

# 0.19.0 source checks, not live Unity verification.
assert 'Rpc.Health(message["id"])' in server
assert server.index('Rpc.Health(message["id"])') < server.index('if (Volatile.Read(ref busySnapshot) != 0)')
for guard in ['Volatile.Write(ref transitionJson','heartbeat_age_seconds','snapshot_stale','play_transition_last_observed','HealthSnapshot()']:
    assert guard in server,guard
for guard in ['PublishTransition(job)','animator_info','set_animator_bool','Animator is not initialized','Animator parameter not found','controller_declared_parameters','confirm=true required for direct runtime']:
    assert guard in runtime,guard
for guard in ['LiveSchema(a)','schema.DeepClone()','create_isolated','NewSceneSetup.EmptyScene','OpenSceneMode.Single','Save current scene explicitly','PrefabStageUtility.GetCurrentPrefabStage','Lightmapping.isRunning']:
    assert guard in catalog,guard
expressions=(pkg/'Editor/VrcCreation.cs').read_text(encoding="utf-8");avatar=(pkg/'Editor/AvatarOps.cs').read_text(encoding="utf-8")
for guard in ['RadialPuppet','TwoAxisPuppet','FourAxisPuppet','sub_parameters','unresolved_menu_parameter','puppet_parameter_not_float','estimated_sync_budget_exceeded','visited.Count<128']:
    assert guard in expressions,guard
assert 'VrcCreation.AuditExpressions(descriptor)' in preflight
assert 'expression_parameters_in_authored_merge_sources' in avatar and 'ResolveComponent<SkinnedMeshRenderer>' in avatar
assert 'VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu' in ops and 'inspect_slot' in ops
assert '"save_as","create_isolated","open","restore_setup"' in (pkg/'Editor/WorkflowOps.cs').read_text(encoding="utf-8")
print('0.19.0 cached health, live schema, isolated scene, avatar parameter and expression cleanup source guards passed.')

# 0.19.1: bounded public graph inspection and explicit scene setup guards.
playable=(pkg/'Editor/PlayableInspection.cs').read_text(encoding="utf-8")
for guard in ['animator.playableGraph','GetSourcePlayable()','GetTarget()!=animator','result.visited>=256','result.seen.Add','current.GetHandle().Equals(handle)','Stale playable snapshot','confirm=true required','controller.SetBool(name,value)']:
    assert guard in playable,guard
assert 'PlayableGraph.Create' not in playable and 'Destroy' not in playable
for guard in ['playable_controllers','matching_parameter_count','Blendshape name/index mismatch','["index"]=index']:
    assert guard in avatar,guard
for guard in ['found_in_authored_merge_source','authored_merge_sources']:
    assert guard in expressions,guard
for guard in ['SceneStatus()','expected_scene_handles','EditorSceneManager.IsPreviewScene','scenes.Any(s=>!s.IsValid()','RestoreSceneManagerSetup','previous_scene_setup','scene_handle']:
    assert guard in catalog,guard
assert catalog.index('scenes.Any(s=>!s.IsValid()')<catalog.index('EditorSceneManager.RestoreSceneManagerSetup')
assert 'RequirePlay(action=="set_playable_bool")' in runtime
print('0.19.1 public graph, blendshape identity, expression source and scene setup guards passed.')

# 0.20.0 release-hardening source guards; not live validation.
for needle in ['ToolCatalog.EditorScenes()', 'EditorSceneManager.IsPreviewScene(s)', 'normal.Length!=1', 'normal[0]!=active', 'ToolCatalog.SceneStatus()']:
    assert needle in (pkg/'Editor/EnvironmentOps.cs').read_text(encoding="utf-8"),needle
for needle in ['catalog_sha256','extension_call','BridgeExtensions.Call(name,args)','confirm=true required for trusted extension invocation','compile_status','project_folder']:
    assert needle in catalog,needle
for needle in ['builder.defaultReferences','builder.additionalReferences','typeof(UnityEditor.GameObjectUtility).Assembly.Location']:
    assert needle in (pkg/'Editor/AdvancedCode.cs').read_text(encoding="utf-8"),needle
for needle in ['RequestExplicitCompile','interrupted_by_reload','idle_without_terminal_event','compilation_finished_observed','ExplicitStatus']:
    assert needle in logs,needle
assert 'ToolCatalog.ValidateArgument(field.Value,spec,field.Name)' in registry
assert 'listChanged' not in (pkg/'Editor/Rpc.cs').read_text(encoding="utf-8")
print('0.20.0 release-hardening guards passed (source only).')

# 0.20.1 responsiveness, transport diagnostics, tests and documentation guards. Source shape only;
# the behavioral EditMode tests live in com.timingplanet.projectbridge/Tests/Editor.
wake=(pkg/'Editor/EditorWake.cs').read_text(encoding="utf-8"); guard=(pkg/'Editor/RequestGuard.cs').read_text(encoding="utf-8")
for forbidden in ['QueuePlayerLoopUpdate','RepaintAll','EditorPrefs','Repaint(','Thread.Sleep','while (true)','while(true)','EditorApplication.update']:
    assert forbidden not in wake, forbidden  # event-driven only: no polling, repaint loops or preference changes
for needle in ['SynchronizationContext.Current','Interlocked.Exchange(ref posted, 1) == 0','PostThreadMessage','RuntimePlatform.WindowsEditor']:
    assert needle in wake, needle
assert 'using UnityEngine' not in guard and 'using UnityEditor' not in guard  # pure: safe on worker threads
for needle in ['IPAddress.IsLoopback(remote)','"127.0.0.1" + suffix','"localhost" + suffix','StringComparison.OrdinalIgnoreCase']:
    assert needle in guard, needle
assert guard.index('IsLoopback') < guard.index('BrowserOrigin;') < guard.index('HostMismatch;')
assert 'EditorWake.Request();' in server and 'EditorWake.Initialize(() => { TickServer(); DrainQueue("wake"); PumpAutomation(); PumpDeferred(); })' in server
assert server.index('Queue.Enqueue(work);') < server.index('EditorWake.Request();',server.index('Queue.Enqueue(work);'))
assert 'if (shuttingDown || draining || pumpingAutomation || pumpingDeferred) return;' in server and 'finally { draining = false; }' in server
assert server.count('Rpc.Handle(work.Message)') == 1  # one execution path shared by update and wake
assert 'Interlocked.Increment(ref canceledBeforeStart)' in server and 'Interlocked.Increment(ref unknownAfterStart)' in server
assert "\"127.0.0.1:\" + port" not in server  # host policy lives in RequestGuard
env=(pkg/'Editor/EnvironmentOps.cs').read_text(encoding="utf-8")
assert 'if(scenes.Any(s=>!s.IsValid()))throw' in env and '!s.IsValid()||!EditorSceneManager' not in env
assert env.index('scenes.Any(s=>!s.IsValid())') < env.index('normal.Length!=1')
assert 'This tool does not bake' in catalog and 'no bake automation' not in catalog
assert 'not human approval or authorization' in (pkg/'Editor/Rpc.cs').read_text(encoding="utf-8")
for needle in ['internal static JObject Definition(MethodInfo method, BridgeToolAttribute attr)','internal static void Register(','internal static void ValidateArguments(','Duplicate tool name']:
    assert needle in registry, needle
assert 'InternalsVisibleTo("TimingPlanet.ProjectBridge.Editor.Tests")' in (pkg/'Editor/AssemblyInfo.cs').read_text(encoding="utf-8")
tests_asm=json.loads((pkg/'Tests/Editor/TimingPlanet.ProjectBridge.Editor.Tests.asmdef').read_text(encoding="utf-8"))
assert tests_asm['name']=='TimingPlanet.ProjectBridge.Editor.Tests' and tests_asm['includePlatforms']==['Editor']
assert tests_asm['defineConstraints']==['UNITY_INCLUDE_TESTS'] and tests_asm['autoReferenced'] is False
assert 'TimingPlanet.ProjectBridge.Editor' in tests_asm['references']
assert 'com.unity.test-framework' not in manifest['dependencies']  # optional for ordinary users
test_files={f.name for f in (pkg/'Tests/Editor').glob('*.cs')}
assert test_files=={'ArgumentValidationTests.cs','CatalogTests.cs','ClientConfigTests.cs','ExtensionRegistrationTests.cs','PathGuardTests.cs','ReleaseVersionTests.cs','TransportGuardTests.cs','OperationJournalTests.cs','AssetWorkflowTests.cs'}, test_files
assert 'ClientConfig.Apply(' not in ''.join((pkg/'Tests/Editor'/n).read_text(encoding="utf-8") for n in test_files)  # never touch real user config
assert not re.search(r'\[\s*(TimingPlanet\.ProjectBridge\.)?BridgeTool(Attribute)?\s*\(', ''.join((pkg/'Tests/Editor'/n).read_text(encoding="utf-8") for n in test_files))  # fixtures must not register live tools
print('0.20.1 wake-up, transport guard, scene handle, registry, test assembly and documentation guards passed (source only).')

# Pending follow-up to the 0.20.1 live qualification (source guards only).
assert "typeof(UnityEngine.GameObject).Assembly.Location" in advanced
assert "core_reference_candidates" in advanced
assert "ToolCatalog.IsNdmfPreviewScene(s)" in env
assert "nadena.dev.ndmf.preview.NDMFPreviewSceneManager" in catalog
assert '["ndmf_preview"]=IsNdmfPreviewScene(s)' in catalog
print("Follow-up compiler reference and NDMF diagnostic guards passed (source only).")

# 0.21.0 optional lighting adapter source guards (not Unity qualification).
lighting=(pkg/"Editor/OptionalLightingOps.cs").read_text(encoding="utf-8")
for needle in ["ftRenderLightmap", "bakeInProgress", "RenderButton", "RenderLightProbesButton", "RenderReflectionProbesButton", "VRCLightVolumes.LightVolumeInstance", "red.sim.lightvolumes", "Undo.AddComponent", "ApplyModifiedProperties", "allow_existing_lighting", "expected_job_id", "NativeBakePending", "TargetLightVolumes", "TargetPointLightVolumes", "completion_event_observed", "dispatch_outcome_unknown"]:
    assert needle in lighting,needle
assert "scenes.Length!=1" in lighting and "CloseScene(" not in lighting
assert "OptionalLightingOps.BlocksWrites()" in catalog
assert "OptionalLightingOps.Run(action,a)" in (pkg/"Editor/IntegrationOps.cs").read_text(encoding="utf-8")
assert "bakery_start" in catalog and "lighting_bind_audiolink" in catalog
assert "bakery" not in manifest["dependencies"] and "red.sim.lightvolumes" not in manifest["dependencies"]
print("0.21.0 optional lighting source guards passed (source only).")

# Deferred Bakery dispatch and uncertain-state interlock.
for needle in ["ObserveBakery", "EditorWake.RequestDeferred()", "NeedsPump", "pendingDispatch", "NeedsReview", "ReviewUnknownLocally", "scene.handle!=job.Value<int>", "renderSettingsBounces", "LightVolumeManager"]:
    assert needle in lighting,needle
assert "BakeryObservationNeverInventsCompletion" in (pkg/"Tests/Editor/CatalogTests.cs").read_text(encoding="utf-8")

assert "builder.excludeReferences = exclusions" in (pkg/"Editor/AdvancedCode.cs").read_text(encoding="utf-8")
for needle in ["adaptiveRes", "EnumIndex", "SyncProxy", "generated_textures", "scene_readiness"]:
    assert needle in lighting,needle

assert "DispatchTimeoutSeconds" in lighting and "dispatch expired before invocation" in lighting

assert "lighting_generate_atlas" in catalog and "lighting_bake_shadows" in catalog
assert "asset_dependency_hash" in lighting and "RunVolumeOutput" in lighting

# Direct output actions queue only; the guarded main-thread pump invokes a public vendor method.
volume_output=lighting.split('static JObject RunVolumeOutput(',1)[1].split('internal static JToken Run',1)[0]
assert 'method.Invoke' not in volume_output and 'EditorWake.RequestDeferred()' in volume_output
for volume_guard in ['VolumeMethod(false)!=null','VolumeMethod(true)!=null','red.sim.LightVolumesEditor','VolumeRegistry','VolumeTargets','VolumeEditorIdle','VolumeNeedsReview','VolumeBlocks','observing_outputs','ObserveVolume','VolumeOutputsReady','AcknowledgeVolume','ReviewVolumeLocally','interrupted_unknown','method.Invoke(null,new[]{argument})','VolumeDurableKey','outputs_before','outputs_after_review']:
    assert volume_guard in lighting,volume_guard
assert 'ReviewVolumeLocally()' in dash

# Preview users see their channel by default; both future VCC addresses are explicit.
assert 'IsPreviewVersion(BridgeServer.Version)' in updates and 'PreviewListing' in updates
assert 'Copy preview VCC URL' in dash

# Bound request admission and body reads before editor dispatch.
assert 'MaxActiveHandlers = 96' in server and 'Interlocked.Decrement(ref activeHandlers)' in server
assert 'RequestGuard.ReadBody(req.InputStream' in server and 'BodyDeadline = TimeSpan.FromSeconds(10)' in server
assert 'Task.WhenAny(read,deadline)' in guard and 'new UTF8Encoding(false,true)' in guard
assert 'IsJsonContentType(req.ContentType)' in server

# 0.22.0 RC UI information architecture and safety regression checks (source only).
for label in ['Lighting','Asset library','Integrations']:
    assert f'case "{label}":' in dash
for guard in ['CompactWidth = 400f','compactPage?.SetValueWithoutNotify(page)','root.RegisterCallback<GeometryChangedEvent>','assetProvider=="Sketchfab"','OpenAssetProvider("Sketchfab")','private void Lighting()','Refresh lighting status','noticeBar.style.display','AddField<T>','VCC repository URLs']:
    assert guard in dash,guard
assert 'else if(page=="Integrations") { var data=SketchfabOps.Run' not in dash
assert 'if(name=="integrations")return "Integrations"' in dash
print('0.22.0 responsive navigation and UI workflow source guards passed.')

# RC follow-up: keep real provider cursor criteria, display authorization state and protect port edits.
for needle in ['StartSketchSearch(query,cursor,limit,downloadable)','result.Value<bool?>("downloadable_only")','["downloadable"]=downloadable','var history=Card(live,"Discovery jobs")','CanImportAssets()','download.SetEnabled(CanImportAssets())','import.SetEnabled(CanImportAssets())','ButtonOf("Apply port"','UnregisterCallback(resizeCallback)','expandedDetails.TryGetValue','Configure Codex (auto-approve ON)']:
    assert needle in dash,needle
assert 'port.value<1024||port.value>65535' in dash and 'if(BridgeServer.DesiredRunning||BridgeServer.Running||port.value' in dash
print('RC asset navigation and port editing source guards passed.')

assert 'width<700?124:150' in dash and 'Outline(v,border,1)' in dash
assert 'Card(live,"Local MCP server")' not in dash
assert 'Details(c,"Project environment")' in dash
print('0.22.1 screenshot-driven compact sidebar and overview source guards passed.')

# 0.22.2: only the modern UI remains; preserve legacy entry path and compact geometry.
assert not (pkg/'Editor/BridgeWindow.cs').exists() and not (pkg/'Editor/BridgeWindow.cs.meta').exists()
assert 'Classic view' not in dash and 'Classic Control Center' not in dash
assert 'Hex(0x20242A)' in dash and 'Hex(0x2B3139)' in dash and 'Hex(0x176A60)' in dash
assert 'CompactWidth = 400f' in dash and 'width<700?124:150' in dash
print('0.22.2 single dashboard and restored palette source guards passed.')

# 0.22.3: native fields use the dashboard palette without replacing Unity controls.
for needle in ['StyleInput<T>','unity-base-field__input','StyleInput(field)','StyleInput(compactPage)','FocusInEvent','FocusOutEvent','StyleToggle(t)','Hex(0x202830)']:
    assert needle in dash,needle
print('0.22.3 shared native input styling source guards passed.')

# Unity's bundled NUnit API compatibility (0.22.4).
for fixture in (pkg/'Tests/Editor').glob('*.cs'):
    assert 'Assert.ThrowsAsync<' not in fixture.read_text(encoding='utf-8'), fixture
transport_fixture=(pkg/'Tests/Editor/TransportGuardTests.cs').read_text(encoding='utf-8')
assert transport_fixture.count('.GetAwaiter().GetResult()')==4
assert 'finally { stream.PendingRead.TrySetResult(0); }' in transport_fixture
print('Unity-compatible transport fixture guards passed.')

# Client setup parity; runtime transport and permissions remain unchanged.
for guard in ['DuplicatePropertyNameHandling.Error','JsonClientConfig','File.Replace','CanonicalEndpoint','TPMCP_ENDPOINT']:
    assert guard in (pkg/'Editor/ClientConfig.cs').read_text(encoding='utf-8')
for client in ['Claude Desktop','Claude Code','Cursor','VS Code','Copilot']:
    assert 'JsonClientCard("'+client+'"' in (pkg/'Editor/BridgeDashboard.cs').read_text(encoding='utf-8')
for guard in ['$request.Proxy = $null','$request.AllowAutoRedirect = $false','$request.Timeout = 45000','TPMCP_ENDPOINT','[Console]::Out.WriteLine']:
    assert guard in (pkg/'Editor/TPMCP-Stdio.ps1').read_text(encoding='utf-8')

# 1.0.2 deferred-job wake and reload guards (live background execution requires Unity).
assert "EditorWake.RequestDeferred()" in imports and "internal static bool NeedsPump" in imports
assert "EditorWake.RequestDeferred()" in poly and "SaveDownload" in poly and "RestoreDownload" in poly and "Sha256(bytes)" in poly
assert "EditorWake.RequestDeferred()" in logs and "PumpExplicit()" in logs
assert "EditorApplication.QueuePlayerLoopUpdate()" in server and "pumpingDeferred" in server
assert "DeferredTimer.Change(250, Timeout.Infinite)" in wake and "StopDeferred()" in server
assert "ClaudeDesktopWindowsPath" in (pkg/"Editor/ClientConfig.cs").read_text(encoding="utf-8")

# Astral workflow regressions: strict schemas, narrow spawn writes, explicit script retry and arch pivot.
assert "explicitRetry" in imports and "compile_timeout" in imports and "pending=true; EditorWake.RequestDeferred()" in imports
assert "ScriptImports.Enqueue(path, true)" in (pkg/"Editor/UdonTools.cs").read_text(encoding="utf-8")
assert "WriteSpawnArray" in world and "Undo.RegisterCompleteObjectUndo(descriptor" in world and "SDK rejected spawn reference at index" in world
assert "Protected field" in catalog and "Use vrchat_world.set_spawns or world_network.set_spawns" in catalog
assert "ApplyArchPivot" in pb and "arc_center" in pb and "bounds_center" in pb
assert "ComponentMutationResult" in catalog and "response_detail" in catalog and "ComponentSummary" in catalog
assert "deferredCursor" in server
assert "OptionalLightingOps.NeedsPump" in server and "OptionalLightingOps.Pump()" in server
assert "pendingDispatch=()=>Dispatch" in lighting and "EditorApplication.delayCall += ()=>Dispatch" not in lighting
assert "lighting_add_many" in catalog and "StageSettings(c,values)" in lighting and "copy_unity_light" in lighting

# 1.0.3 terrain authoring source contracts; real Unity terrain rendering/Undo remain live gates.
for needle in ['GenerateHeights','ResampleHeights','PaintTerrain','HeightBand','SculptTerrain','ImportHeightmap','CreateTerrainLayer','TerrainWrite','TerrainLayer','SetAlphamaps','normalMapTexture','heightmapPixelError','native_material','erosion_iterations','plateau_radius']:
    assert needle in auth,needle
for action in ['create_layer','inspect_layer','set_layers','paint_rules','generate','sculpt','resize_heightmap','import_heightmap','configure']:
    assert '"'+action+'"' in catalog,action
assert 'terrain"&&new[]{"generate","sculpt","resize_heightmap","import_heightmap","create_layer","set_layers","paint_rules"}' in (pkg/'Editor/WorkflowOps.cs').read_text(encoding="utf-8")

# 1.0.11 source contracts (Unity EditMode tests separately exercise typed reference and closed profile behavior).
for file, needles in {
    'ProBuilderOps.cs':['ConfigureCreationCollider','closed_profile','AngularUV','groupSets','["collider"]=hasCollider'],
    'ToolCatalog.cs':['ResolvePropertyReference','include_prefab_instances','skipped_prefab_roots','prefab_candidates','requires the audited root via target_path/id'],
    'RuntimeOps.cs':['teleport_local_player','local_player_position','TeleportTo','GetPosition','verified','Exactly one active ClientSim'],
    'ScriptImports.cs':['WakeQueued','rearmed_utc'],
    'Rpc.cs':['OperationJournal.PrepareCall','Guid.NewGuid().ToString("N")'],
    'OperationJournal.cs':['Recent(string domain)']
}.items():
    source=(pkg/'Editor'/file).read_text(encoding='utf-8')
    for needle in needles: assert needle in source,(file,needle)

# 1.0.12 source contracts; real Unity integration tests remain required.
for file, needles in {
    'ScriptImports.cs':['new_source_compile_reconciled','import_queue_timeout','Cancel(JObject a)','original_domain','BridgeServer.Domain'],
    'OptionalLightingOps.cs':['DurableKey','expected_job_id_required'],
    'WorkflowOps.cs':['Batch call index','No calls executed.'],
    'DeveloperPackages.cs':['Client.Search','Client.Add','Client.Remove','AllowPackageChanges','Protected','Snapshot()','ValidateDependencies','interrupted_unknown'],
    'DeveloperApi.cs':['GetMembers(BindingFlags.Public','IsVisible','known_catalog_sha256'],
    'RuntimeOps.cs':['min_distance','baseline','local_position'],
    'EditorOps.cs':['source_root_rotation','Quaternion.AngleAxis(yaw.Value,Vector3.up)']
}.items():
    source=(pkg/'Editor'/file).read_text(encoding='utf-8')
    for needle in needles: assert needle in source,(file,needle)

# Developer workflow policy is exercised by portable executable tests.
assert 'DeveloperWorkflowPolicy.CanReconcileNewSource' in (pkg/'Editor/ScriptImports.cs').read_text(encoding='utf-8')
assert 'match.versions?.compatible' in (pkg/'Editor/DeveloperPackages.cs').read_text(encoding='utf-8')

# 1.0.13: source checks complement portable policy and live Unity integration tests.
for file,needles in {
    'ScriptImports.cs':['ImportQueueSchema','RetireImportState','Sweep(true)','CancelLocally','RetryLocally','last_blocker','queue_expired'],
    'DeveloperApi.cs':['FallbackAllowed','ToolCatalog.IsBuiltIn','ToolCatalog.Call(name,args)'],
    'OptionalLightingOps.cs':['ResolveObjectComponent','Require exactly one matching optional lighting component'],
    'PhysicsOps.cs':['OverlapCapsule','CapsuleCast','Physics.SyncTransforms','Physics.GetIgnoreLayerCollision','saturated','sharedMaterial','Undo.AddComponent','EditorOps.Atomic'],
    'ScenarioOps.cs':['ValidateBuiltInCall','wait_until','dispatching_step','interrupted_unknown','SceneToken'],
    'TestRunnerOps.cs':['TestRunnerApi','RegisterCallbacks','UnregisterCallbacks','DispatchProxy','AdvancedCode.Available','interrupted_unknown','testNames'],
    'BridgeServer.cs':['PumpAutomation','ScriptImports.Sweep','deferred_pump'],
}.items():
    source=(pkg/'Editor'/file).read_text(encoding='utf-8')
    for needle in needles: assert needle in source,(file,needle)

# 1.0.14: asset identities, conservative mutation gates and native workflows.
for file,needles in {
    'AssetWorkflow.cs':['AssetDatabase.MoveAsset','AssetDatabase.CopyAsset','AssetDatabase.ValidateMoveAsset','RequireRevision','TryGetGUIDAndLocalFileIdentifier','GetDependencies','Backup(path)','guid_preserved'],
    'PrefabWorkflow.cs':['PrefabUtility.LoadPrefabContents','PrefabUtility.UnloadPrefabContents','PrefabUtility.SaveAsPrefabAsset','PrefabUtility.ApplyPropertyOverride','PrefabUtility.RevertPropertyOverride','CheckNames','FileIds','reference_ids_preserved','MeshCollider','plan_token'],
    'LodWorkflow.cs':['LODGroup','SetLODs','RecalculateBounds','seen.Add','Undo.RecordObject'],
    'ScenarioOps.cs':['StepTool(action)','udon_event','interact','args["confirm"]=true'],
    'DeveloperApi.cs':['known_catalog_sha256='],
    'UdonIntegration.cs':['GetMethod("Interact"','Called UdonBehaviour.Interact'],
}.items():
    source=(pkg/'Editor'/file).read_text(encoding='utf-8')
    for needle in needles: assert needle in source,(file,needle)

# Hardened 1.0.14 native API and reviewed mutation contracts.
assert 'PrefabUtility.IsDefaultOverride(p)' not in (pkg/'Editor/PrefabWorkflow.cs').read_text(encoding='utf-8')
for file,needles in {
    'DeveloperWorkflowPolicy.cs':['ReviewToken','PreservesIdentities','ValidLodLevel','AllowedOverridePath'],
    'AssetWorkflow.cs':['FileHash(backupFile)','recovery.json','move_plan_token','duplicate_plan_token','SubassetIds(dest)'],
    'PrefabWorkflow.cs':['p.isDefaultOverride','ReferenceSnapshot','serialized_references_match','override_inspect','variant_preview','apply_plan_token','skipped_counts'],
    'ScenarioOps.cs':['args["verify_export"]=true','internal static void ValidateStep'],
    'UdonIntegration.cs':['ValidateEvent(b,evt)','event_validation']
}.items():
    source=(pkg/'Editor'/file).read_text(encoding='utf-8')
    for needle in needles: assert needle in source,(file,needle)
assert (pkg/'Tests/Editor/AssetWorkflowTests.cs').is_file()

# 1.0.15 reliability and evidence separation.
for file,needles in {
    'PrefabWorkflow.cs':['TryGetComponent<LODGroup>','lodInfo','Actual outer source','AssetWorkflow.StableInspection()','mutation_preconditions_checked'],
    'EditorOps.cs':['DirtyAssetScope','GeneratedDirty','TrueTypeFontImporter','RelevantDirtyBlocks'],
    'AssetWorkflow.cs':['Clean(string path','DirtyAssetScope(path)','reverse_scan_'],
    'LodWorkflow.cs':['allow_instance_override','source_prefab_unchanged'],
    'DependencyScan.cs':['projectChanged','GetDependencies','Elapsed.TotalMilliseconds<8','results_retained','timed_out'],
    'RuntimeBenchmark.cs':['FrameTimingManager.GetLatestTimings','frameStartTimestamp','ProfilerRecorder','SortedFiniteSamples','NearestRank','available','DisposeRecorders'],
    'PerformanceInventory.cs':['loaded_lightmap_editor_native_bytes','occlusion_bake_verified','GetPlatformTextureSettings','triangle_instances_all_lods','source_asset_file_bytes','official_sdk_validation','existing_local_file_size'],
}.items():
    source=(pkg/'Editor'/file).read_text(encoding='utf-8')
    for needle in needles: assert needle in source,(file,needle)

# Hardened 1.0.15: availability and evidence contracts.
for file,needles in {
    'RuntimeBenchmark.cs':['FrameTimingManager.IsFeatureEnabled','drawStarted','batchStarted','sampled_frame_span','frame_samples_capped','finally{DisposeRecorders();}'],
    'PerformanceInventory.cs':['ComputeMipChainSize','current_format_mip_payload_estimate_bytes','texture_payload_estimate_count','non_baked_light_details','Readiness requires full active scene in Edit Mode'],
    'DependencyScan.cs':['Candidate disappeared during scan','if(!Active)return;'],
    'EditorOps.cs':['if(!relevant.Contains(dirtyPath))continue;'],
}.items():
    source=(pkg/'Editor'/file).read_text(encoding='utf-8')
    for needle in needles: assert needle in source,(file,needle)

# 1.0.16 presentation and reliability source guards.
for file,needles in {
    'PrefabWorkflow.cs':['missing_mesh_filter','missing_mesh_renderer','missing_shared_mesh','include_skipped','audit_rows','GetComponents<MeshFilter>()'],
    'RuntimeBenchmark.cs':['DrawCoverage','zero_draw_samples','positive_draw_samples','near_configured_target_fps','positive_draw_calls_count'],
    'PerformanceInventory.cs':['native_cubemap','next_action'],
    'MaterialReconstruction.cs':['textureCompression=TextureImporterCompression.Compressed','Mathf.NextPowerOfTwo(Math.Max(width,height))'],
    'BridgeServer.cs':['snapshot["catalog"]=ToolCatalog.CatalogSummary()'],
    'PresentationOps.cs':['ZonePlan','fadeSeconds','Undo.AddComponent<Camera>','Undo.AddComponent<AudioReverbZone>','Undo.AddComponent<ParticleSystem>','outputAudioMixerGroup'],
    'PresentationTextures.cs':['TextureImporterShape.TextureCube','TextureImporterGenerateCubemap.AutoCubemap','FileMode.CreateNew','plan_token'],
    'AnimationOps.cs':['BlendTreeWorkflow','CreateBlendTreeInController','BlendTreeType.Simple1D','AssetWorkflow.Backup(path)'],
    'UdonTemplates.cs':['ambient_zones','InverseTransformPoint','currentWeights','DebugZones']
}.items():
    source=(pkg/'Editor'/file).read_text(encoding='utf-8')
    for needle in needles: assert needle in source,(file,needle)

# 1.0.16 final presentation lifecycle and recovery checks.
for file,needles in {
    'UdonTemplates.cs':['OnDisable','OnEnable','BeginAmbience','sources[i].Stop()','invalid array sizes'],
    'PresentationOps.cs':['Ambiguous Camera target','Stop particle preview','CurveInfo','settings["max_particles"]!=null'],
    'PresentationTextures.cs':['CompressedHQ','texture.graphicsFormat','textureCompression=compression'],
    'AnimationOps.cs':['syncedLayerIndex','originalDefault','originalStates.All','Blend child identity or threshold changed']
}.items():
    source=(pkg/'Editor'/file).read_text(encoding='utf-8')
    for needle in needles: assert needle in source,(file,needle)

# 1.1.0-alpha.1 regression contracts.
for file,needles in {
    'DeveloperWorkflowPolicy.cs':['ColliderAuditCounts','JValue.CreateNull()','FaceSourceCoordinate','CompilerScopeWarning'],
    'PrefabWorkflow.cs':['PopulateColliderAudit','collision_meshes','geometry.Matches(mesh)','generated_probuilder:','collider_mesh_preview','TPMCP_Collision_'],
    'ProBuilderOps.cs':['ReadCollisionGeometry','vertexCount','triangleCount','Fingerprint'],
    'VrcCreation.cs':['descriptors.Length>1','Existing component IDs:'],
    'RuntimeOps.cs':['audio_volume','audio_playing','udon_variable','Teleport requires current expected_domain and expected_scene_token'],
    'ScenarioOps.cs':['runtimeArgs["expected_scene_token"]','interruption_reason','dispatch_pending'],
    'UdonIntegration.cs':['ObserveVariable','GetProgramVariable','Field "+item.Name'],
    'PresentationOps.cs':['edge_metres','samplingMode','template_version','no shear'],
    'UdonTemplates.cs':['ambient_zones_v2','TrackingDataType.Head','edgeMetres'],
    'PresentationTextures.cs':['FacePlan','GetSourceTextureWidthAndHeight','FaceSourceCoordinate','ImageConversion.LoadImage'],
    'ScriptImports.cs':['compiler_scope_warning'],
}.items():
    source=(pkg/'Editor'/file).read_text(encoding='utf-8')
    for needle in needles: assert needle in source,(file,needle)

# 1.1.0-alpha.2 shared safety boundary and reviewed cleanup regression contracts.
for name,guards in {
    'DeveloperWorkflowPolicy.cs':['MissingActionArguments','ActionRequirements','ActiveImportReceipt','SafeAssetSegment','IsExternalCleanupReference'],
    'ToolCatalog.cs':['MissingActionArguments(name,action,a)','action_requirements','PrefabStageUtility','expected_domain','Undo.RecordObject'],
    'WorkflowOps.cs':['ValidateBuiltInCall','No calls executed'],
    'UdonIntegration.cs':['GetSerializedUdonProgramAsset','MoveAssetsToTrash','reported_failed_paths','reviewed_code_references','partial_or_unknown','RequireCompilerPermission'],
    'EditorOps.cs':['dirty_classification','AssetWorkflow.Backup','expected_revision'],
    'UdonTools.cs':['source_written_import_unconfirmed'],
    'ScriptImports.cs':['ActiveImportReceipt','native_bake','prefab_stage'],
}.items():
    source=(pkg/'Editor'/name).read_text(encoding='utf-8')
    for guard in guards: assert guard in source, (name,guard)

# 1.1.0-alpha.3 avatar workflows and SDK compatibility contracts.
for name,guards in {
 'VrcCreation.cs':['CompareExpressionRows','AppendFreshParameter','AdvancedSettings','CalcTotalCost','legacy_default_width_estimate','MenuGraph','CycleNodes','entry_index','RegisterCompleteObjectUndo','clear_icon'],
 'AvatarOps.cs':['set_blendshapes','dynamics','DynamicsValue','expression_controller_type_differences','Controller reused across custom playable layers'],
 'AnimationOps.cs':['ValidTransitionCondition','Equivalent transition already exists','AvatarOps.Run("assign_layer",args)','binding_audit'],
 'ClipOps.cs':['AuditBindings','ambiguous_path','missing_blendshape','missing_material_slot','uncertain_count'],
 'DeveloperWorkflowPolicy.cs':['CompareExpressionRows','CycleNodes','ValidTransitionCondition'],
 'ToolCatalog.cs':['compare_parameters','set_blendshapes','condition_mode','binding_audit'],
}.items():
    source=(pkg/'Editor'/name).read_text(encoding='utf-8')
    for guard in guards: assert guard in source, (name,guard)

# 1.1.0-alpha.4 recovery, discovery and editor scheduling contracts.
for name,guards in {
 'OperationJournal.cs':['PrepareCall','request_id','Conflicting operation IDs','Receipt/status queries'],
 'BridgeServer.cs':['CachedOperationStatus','Volatile.Read(ref receiptJson)','PublishReceiptSnapshot','Rpc.Receipt','started_outcome_unknown','dispatch_time_ms','slice.Elapsed.TotalMilliseconds<8','pumpingAutomation || pumpingDeferred'],
 'Rpc.cs':['TransportError','OperationJournal.PrepareCall','DUPLICATE_OPERATION'],
 'EditorWake.cs':['wakeNative','p95_ms','mean_ms','ObjectDisposedException'],
 'ToolCatalog.cs':['ProjectContext','index_only','CatalogSummary()','request_id is a direct MCP request field'],
 'DeveloperApi.cs':['typeCache','asm.IsDynamic','cachedTypes+rows.Length<=100000','next_offset'],
 'DependencyScan.cs':['Project changed after completion','nextSave','results_retained'],
 'BridgeDashboard.cs':['Copy operation ID','Operation receipts'],
}.items():
    source=(pkg/'Editor'/name).read_text(encoding='utf-8')
    for guard in guards: assert guard in source,(name,guard)
assert server.index('Rpc.Receipt(message["id"],lookup)')<server.index('if (Volatile.Read(ref busySnapshot) != 0)')

# Feature-frozen beta candidate: verify new native fixtures and read-only smoke contract.
fixture=(pkg/'Tests/Editor/AssetWorkflowTests.cs').read_text(encoding='utf-8')
for name in ['ClipBindingAuditReportsMissingAndAmbiguousHierarchyTargets','InstalledAvatarSdkFreshParameterDoesNotClonePreviousEntry']: assert name in fixture
smoke=(root/'tests/Test-ReleaseSmoke.ps1').read_text(encoding='utf-8')
for guard in ['ExpectedBuiltIns = 43','index_only=$true','action=\'context\'','DUPLICATE_OPERATION','-AsSecureString']: assert guard in smoke,guard

# Beta.2 regressions from native Worlds qualification. Scope is source only.
for name,guards in {
 'WorkflowOps.cs':['LayoutButtonLabel(lr)','label.anchoredPosition3D=Vector3.zero','PersistentListener(calls.GetArrayElementAtIndex(j))','m_BoolArgument','m_IntArgument','m_FloatArgument','m_ObjectArgument','argument_observed','render_scope'],
 'AssetWorkflow.cs':['local_file_id_exact','ExactFileId(local)','Blocking scenes:'],
 'ToolCatalog.cs':['IsGeneratedTextMesh','generated_text_mesh','Available fields:','normal_local','local_file_id_exact'],
 'PrefabWorkflow.cs':['ToolCatalog.IsGeneratedTextMesh','string meshRevision='],
 'DeveloperWorkflowPolicy.cs':['ExactFileId(long id)'],
}.items():
    source=(pkg/'Editor'/name).read_text(encoding='utf-8')
    for guard in guards: assert guard in source,(name,guard)
for name in ['ButtonLabelLayoutResetsDepthUnderTranslatedRotatedCanvas','PersistentListenerInspectionDistinguishesBoolArguments','ColliderAuditSkipsGeneratedTextGeometry']: assert name in fixture

# Beta.3: observed Udon failure regressions, not a substitute for runtime SDK tests.
for name,guards in {
 'UdonIntegration.cs':['DeveloperWorkflowPolicy.UdonVariableGetter(ub.GetType())','CompileKey','RetireUdonCompile','PumpCompile()','EditorWake.RequestDeferred()','dispatch_returned','rejected_before_dispatch','dispatch_failed_or_unknown'],
 'ScriptImports.cs':['CompletedFailedImport(state,same,!reload,busy,observedAfterRequest,compilerErrors)','compilation_errors_observed','if(prior!=null&&prior.Value<string>("state")=="compile_requested")Status(path)'],
 'BridgeServer.cs':['UdonIntegration.CompileScheduled','UdonIntegration.PumpCompile()','deferredCursor=(deferredCursor+1)%5'],
 'ToolCatalog.cs':['udon_compile_job','UdonIntegration.CompileStatus()'],
 'DeveloperWorkflowPolicy.cs':['!m.IsGenericMethod','CompletedFailedImport','interrupted_before_dispatch','interrupted_unknown'],
}.items():
    source=(pkg/'Editor'/name).read_text(encoding='utf-8')
    for guard in guards: assert guard in source,(name,guard)
assert 'EditorApplication.delayCall' not in integration
assert 'InstalledUdonSdkSelectsNonGenericProgramVariableGetter' in fixture

# Beta.4 expression edit safety and stock SDK representation contracts.
for guard in ['EditorJsonUtility.ToJson(asset,false)','expression-live-revision-v1','RequireExpressionRevision(obj,a.Value<string>("expected_revision"))','result["revision"]=ExpressionRevision(asset)','StockExpressionSettings(actual,AdvancedSettings(entry))','SetControlValue(item,isNew,oldKind,kind,a["value"])','requires distinct sub_parameters']:
    assert guard in expressions,guard
assert expressions.index('RequireExpressionRevision(obj,a.Value<string>("expected_revision"))') < expressions.index('Undo.RegisterCompleteObjectUndo(obj,"Edit expression asset")')
for name in ['InstalledExpressionRevisionDetectsUnsavedNativeEdits','InstalledStockExpressionDefaultCanBeUpdated','InstalledMenuControlRetainsValueOnOmittedUpdate']: assert name in fixture

# Beta.5: preserve narrow ProBuilder reference verification and explicit recovery evidence.
for name,guards in {
 'PrefabWorkflow.cs':['AuthoredProBuilderPaths(source)','Authored ProBuilder geometry changed during edit','generated_probuilder:','serialized_references_match'],
 'EnvironmentOps.cs':['cancel_outcome_unknown','cancellation_event_observed','outputs_before','outputs_at_cancel','outputs_after','completion_event_observed','cancellation_event_available'],
 'TestRunnerOps.cs':['proxy.Callback=null','callbackJobId','Job.Value<string>("job_id")==callbackJobId'],
}.items():
    source=(pkg/'Editor'/name).read_text(encoding='utf-8')
    for guard in guards: assert guard in source,(name,guard)
assert 'PrefabWorkflow.AuthoredProBuilderPaths(saved)' in fixture

assert "InstalledLightVolumesOutputApisResolveWithoutInvocation" in fixture

# Non-modal recovery: actual output observation, no human click in remote acknowledge paths.
assert 'case "lighting_status":return a.Value<bool?>("acknowledge")==true?AcknowledgeVolume(a):Capability()' in lighting
assert 'case "bakery_status":return a.Value<bool?>("acknowledge")==true?AcknowledgeBakery(a):Status()' in lighting
assert 'VolumeBlocks=>VolumeQueued||VolumeDispatching||VolumeObserving' in lighting
for recovery_file in ['DeveloperPackages.cs','TestRunnerOps.cs']:
    assert 'EditorUtility.DisplayDialog' not in (pkg/'Editor'/recovery_file).read_text(encoding='utf-8')

assert "VolumeOutputEvidenceRequiresPersistentIdentifiedTextures" in fixture

# Beta.8: wake-driven observation, settle before timeout, non-modal recovery with no C# execution permission.
assert 'NeedsPump => VolumeQueued||VolumeObserving' in lighting
assert 'static JObject VolumeStatus()\n        {\n            ObserveVolume();' in lighting
assert 'DeveloperWorkflowPolicy.VolumeObservationDecision(ready,changed,shadows' in lighting
assert '!Pending&&Busy()!=true&&!DeveloperPackages.BlocksWrites' in lighting
policy8=(pkg/'Editor'/'DeveloperWorkflowPolicy.cs').read_text(encoding='utf-8')
assert 'DateTimeStyles.RoundtripKind' in policy8 and 'outputs_observed_unchanged' in policy8
runner8=(pkg/'Editor'/'TestRunnerOps.cs').read_text(encoding='utf-8').split('if(action=="acknowledge")',1)[1].split('if(action!="run")',1)[0]
assert 'AdvancedCode.Available' not in runner8 and 'BridgeServer.AllowWrites' in runner8

# Follow-up audit: bound unstable evidence and finish timestamp migration.
assert "VolumeObservationCeiling=600" in lighting and "if(ready&&volumeFirstReadyAt<0)" in lighting
assert "expired,ceilingExpired)" in lighting and "ceilingExpired?\"output_unverified\"" in policy8
for timestamp_file in ["DeveloperPackages.cs","RuntimeOps.cs"]:
    timestamp_source=(pkg/"Editor"/timestamp_file).read_text(encoding="utf-8")
    assert "DeveloperWorkflowPolicy.TryUtcTimestamp(" in timestamp_source and "DateTime.TryParse(" not in timestamp_source
