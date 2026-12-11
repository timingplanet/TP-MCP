using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace TimingPlanet.ProjectBridge
{
    // Pure, executable policy shared with portable regression tests.
    internal static class DeveloperWorkflowPolicy
    {
        internal const int ImportQueueSchema=2;
        // All stored receipt timestamps are ISO-8601 UTC round-trip values.
        internal static bool TryUtcTimestamp(string value,out DateTime result) =>
            DateTime.TryParse(value,CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out result);
        // Evidence, not vendor completion. Missing outputs may time out, but an
        // available observation must get its full settling window even after a long import.
        internal static string VolumeObservationDecision(bool ready,bool changed,bool shadows,double stableSeconds,bool expired,bool ceilingExpired=false)
        {
            if(!ready)return expired?"output_unverified":"observing_outputs";
            double settle=changed||shadows?3:15;
            if(stableSeconds<settle)return ceilingExpired?"output_unverified":"observing_outputs";
            return changed?"outputs_observed":"outputs_observed_unchanged";
        }
        // Required argument presence, shared by discovery, direct calls and batch preflight.
        // "|" denotes alternatives, "?" permits explicit JSON null (e.g. clearing a reference).
        static readonly Dictionary<string,string> RequiredByAction=new Dictionary<string,string>(StringComparer.Ordinal)
        {
            ["scenario.start"]="steps confirm expected_domain expected_scene_token",
            ["scenario.cancel"]="job_id confirm",
            ["test_runner.run"]="test_names confirm",
            ["test_runner.acknowledge"]="job_id confirm",
            ["presentation.inspect"]="id",
            ["presentation.zone_plan"]="default_source_id zones",
            ["presentation.camera_configure"]="id settings confirm expected_domain expected_scene_token",
            ["presentation.reverb_configure"]="id settings confirm expected_domain expected_scene_token",
            ["presentation.particles_configure"]="id settings confirm expected_domain expected_scene_token",
            ["presentation.texture_preview"]="destination",
            ["presentation.texture_create"]="destination plan_token confirm",
            ["presentation.cubemap_preview"]="path|faces destination",
            ["presentation.cubemap_create"]="path|faces destination plan_token confirm",
            ["lod.inspect"]="id",
            ["lod.configure"]="id levels confirm expected_domain expected_scene_token",
            ["physics.material_create"]="path confirm",
            ["physics.material_inspect"]="id",
            ["physics.material_assign"]="id confirm path|clear_material",
            ["physics.joint_inspect"]="id",
            ["physics.joint_add"]="id joint_type confirm",
            ["physics.joint_configure"]="id confirm",
            ["packages.search"]="package version",
            ["packages.plan_remove"]="package",
            ["packages.install"]="job_id confirm",
            ["packages.update"]="job_id confirm",
            ["packages.remove"]="job_id confirm",
            ["packages.acknowledge"]="job_id confirm",
            ["api.inspect_type"]="type",
            ["environment.configure"]="expected_scene confirm",
            ["environment.cancel_bake"]="expected_scene confirm",
            ["environment.start_bake"]="expected_scene confirm allow_lighting_changes",
            ["environment.detach_bake_data"]="expected_scene confirm job_id expected_guid",
            ["model_materials.inspect_model"]="model_path",
            ["model_materials.create_pbr"]="path confirm",
            ["model_materials.create_model_prefab"]="path model_path assignments expected_guid confirm",
            ["asset_importer.inspect"]="path",
            ["asset_importer.configure"]="path settings expected_guid confirm",
            ["assets.inspect"]="path",
            ["assets.create_folder"]="path",
            ["assets.trash_preview"]="path",
            ["assets.trash"]="path expected_guid confirm",
            ["assets.dependencies"]="path",
            ["assets.reverse_dependencies"]="path",
            ["assets.reverse_scan_start"]="path",
            ["assets.subassets"]="path",
            ["assets.move_preview"]="path destination",
            ["assets.move"]="path destination expected_guid expected_revision plan_token confirm",
            ["assets.duplicate"]="path destination expected_guid expected_revision plan_token confirm",
            ["prefab.inspect"]="path",
            ["prefab.instantiate"]="path",
            ["prefab.save"]="path id|target_path|target_global_id",
            ["prefab.package_list"]="path",
            ["prefab.asset_inspect"]="path",
            ["prefab.edit_preview"]="path edits",
            ["prefab.collider_audit"]="path",
            ["udonsharp.read"]="path",
            ["udonsharp.create"]="path",
            ["udonsharp.update"]="path source expected_sha256",
            ["udonsharp.status"]="path",
            ["udonsharp.reimport"]="path",
            ["udonsharp.cancel_job"]="path job_id confirm",
            ["udonsharp.cleanup_preview"]="path",
            ["udonsharp.cleanup"]="path plan_token confirm reviewed_code_references",
            ["udon_behaviour.prepare"]="path",
            ["udon_behaviour.attach"]="path id",
            ["udon_behaviour.inspect"]="id",
            ["udon_behaviour.set_fields"]="id fields",
            ["udon_behaviour.send_event"]="id event",
            ["udon_behaviour.interact"]="id",
            ["gameobject.inspect"]="id|target_path|target_global_id",
            ["gameobject.update"]="id|target_path|target_global_id",
            ["gameobject.delete"]="id|target_path|target_global_id confirm",
            ["gameobject.static_set"]="id|target_path|target_global_id",
            ["gameobject.collider_audit"]="id|target_path|target_global_id",
            ["component.add"]="id|target_path|target_global_id type",
            ["component.inspect"]="id|target_path|target_global_id",
            ["component.set"]="id|target_path|target_global_id property value?",
            ["component.remove"]="id|target_path|target_global_id confirm",
            ["component.enable"]="id|target_path|target_global_id enabled",
            ["runtime_test.logs_since"]="generation sequence",
            ["runtime_test.click_button"]="id",
            ["runtime_test.animator_info"]="id",
            ["runtime_test.observe"]="id kind",
            ["runtime_test.playable_graph"]="id",
            ["presentation.mixer_assign"]="id settings confirm expected_domain expected_scene_token",
            ["prefab.variant_preview"]="path destination",
            ["prefab.variant_create"]="path destination expected_guid expected_revision plan_token confirm",
            ["prefab.collider_mesh_preview"]="path object_path destination",
            ["prefab.collider_mesh_create"]="path object_path destination expected_guid expected_revision plan_token confirm",
            ["prefab.collider_fix"]="path object_paths expected_guid expected_revision confirm",
            ["runtime_test.teleport_local_player"]="position confirm expected_domain expected_scene_token",
            ["project.extension_call"]="tool arguments confirm",
            ["project.refresh"]="confirm",
            ["audio.inspect"]="id",
            ["audio.configure"]="id",
            ["audio.clip_info"]="path",
            ["mesh.inspect"]="id|path",
            ["mesh.vertices"]="id|path",
            ["vrchat_component.add"]="kind id",
            ["world_network.inspect_pickup"]="id",
            ["world_network.configure_pickup"]="id",
            ["performance.artifact_size"]="artifact_path",
            ["editor_code.execute"]="job_id expected_sha256 confirm",
            ["expressions.compare_parameters"]="path other_path",
            ["expressions.inspect"]="path",
            ["expressions.remove"]="path name confirm",
            ["expressions.upsert_parameter"]="path name kind",
            ["expressions.upsert_control"]="path name kind",
            ["expressions.assign"]="id menu_path|parameters_path",
            ["vrchat_avatar.audit"]="id",
            ["vrchat_avatar.inventory"]="id",
            ["vrchat_avatar.playable_controllers"]="id",
            ["vrchat_avatar.blendshapes"]="id target_id",
            ["vrchat_avatar.set_blendshape"]="id target_id name|index value",
            ["vrchat_avatar.assign_layer"]="id layer path",
            ["vrchat_avatar.set_blendshapes"]="id target_id weights",
            ["vrchat_avatar.dynamics"]="id",
            ["animation.binding_audit"]="path root_id",
            ["animation.add_transition"]="path name destination parameter",
        };
        internal static JArray CompareExpressionRows(JArray left,JArray right)
        {
            var issues=new JArray();
            for(int i=0;i<Math.Max(left.Count,right.Count);i++)
            {
                var l=i<left.Count?left[i]:null;var r=i<right.Count?right[i]:null;
                var fields=new JArray();
                if(l==null||r==null)fields.Add("missing_entry");
                else foreach(string field in new[]{"name","kind","synced","advanced_settings"})
                    if(!JToken.DeepEquals(l[field],r[field]))fields.Add(field);
                if(fields.Count>0)issues.Add(new JObject{["index"]=i,["differences"]=fields,["left"]=l?.DeepClone(),["right"]=r?.DeepClone()});
            }
            return issues;
        }
        internal static bool Reaches(string start,string target,IDictionary<string,string[]> graph)
        {
            var pending=new Stack<string>();var visited=new HashSet<string>(StringComparer.Ordinal);pending.Push(start);
            while(pending.Count>0){string current=pending.Pop();if(current==target)return true;if(!visited.Add(current))continue;
                if(graph.TryGetValue(current,out var next))foreach(string child in next)pending.Push(child);}
            return false;
        }
        internal static string[] CycleNodes(IDictionary<string,string[]> graph)
            =>graph.Keys.Where(key=>graph[key].Any(child=>Reaches(child,key,graph))).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
        internal static bool ValidTransitionCondition(string type,string mode,double? threshold)
        {
            if(type=="Bool")return (mode=="If"||mode=="IfNot")&&!threshold.HasValue;
            if(type=="Trigger")return mode=="If"&&!threshold.HasValue;
            if(!threshold.HasValue||double.IsNaN(threshold.Value)||double.IsInfinity(threshold.Value))return false;
            if(type=="Float")return mode=="Greater"||mode=="Less";
            return type=="Int"&&threshold.Value>=-16777216&&threshold.Value<=16777216&&Math.Truncate(threshold.Value)==threshold.Value&&
                new[]{"Greater","Less","Equals","NotEqual"}.Contains(mode);
        }
        internal static string[] MissingActionArguments(string tool,string action,JObject args)
        {
            if(!RequiredByAction.TryGetValue(tool+"."+action,out string required))return Array.Empty<string>();
            return required.Split(' ').Where(group=>!group.Split('|').Any(key=>{
                bool nullable=key.EndsWith("?",StringComparison.Ordinal);
                var value=args[nullable?key.Substring(0,key.Length-1):key];
                return value!=null&&(nullable||value.Type!=JTokenType.Null);
            })).ToArray();
        }
        internal static JObject ActionRequirements(string tool=null)
        {
            var result=new JObject();
            foreach(var entry in RequiredByAction)
                if(tool==null||entry.Key.StartsWith(tool+".",StringComparison.Ordinal))
                    result[entry.Key]=new JArray(entry.Value.Split(' '));
            return result;
        }
        // Exact public non-generic Udon getter. A generic overload with the same
        // parameter signature is not a candidate for this reflection call.
        internal static System.Reflection.MethodInfo UdonVariableGetter(Type type)
        {
            var methods=type.GetMethods(System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Instance)
                .Where(m=>m.Name=="GetProgramVariable"&&!m.IsGenericMethod&&m.ReturnType==typeof(object))
                .Where(m=>{var p=m.GetParameters();return p.Length==1&&p[0].ParameterType==typeof(string);}).Take(2).ToArray();
            return methods.Length==1?methods[0]:null;
        }
        internal static bool CompletedFailedImport(string state,bool sameHash,bool sameDomain,bool busy,bool finishedAfterDispatch,bool errors)
            =>state=="compile_requested"&&sameHash&&sameDomain&&!busy&&finishedAfterDispatch&&errors;
        internal static string RetireUdonCompile(string state,bool sameDomain,bool expired)
        {
            if(state=="queued")return !sameDomain?"interrupted_before_dispatch":expired?"queue_expired":null;
            if(state=="dispatching"&&!sameDomain)return "interrupted_unknown";
            return null;
        }
        internal static float ControlValue(bool isNew,string oldKind,string kind,float current,float? supplied)
            =>supplied??(isNew||oldKind!=kind?1f:current);
        internal static bool ValidLegacyExpressionDefault(string kind,float value)
            =>!float.IsNaN(value)&&!float.IsInfinity(value)&&(kind=="Bool"?(value==0||value==1):kind=="Int"?(value>=0&&value<=255&&value==Math.Floor(value)):kind=="Float"&&value>=-1&&value<=1);
        internal static bool StockExpressionSettings(JObject actual,JObject stock)
            =>actual!=null&&stock!=null&&!actual.Properties().Concat(stock.Properties()).Any(p=>p.Value.Type==JTokenType.String&&p.Value.Value<string>().StartsWith("uninspected:",StringComparison.Ordinal))&&JToken.DeepEquals(actual,stock);
        internal static bool ActiveImportReceipt(string state,bool sameDomain,bool compileExpired)
            =>state=="queued"||state=="importing"||state=="awaiting_asset"||(state=="compile_requested"&&sameDomain&&!compileExpired);
        internal static bool SafeAssetSegment(string value)
        {
            if(string.IsNullOrEmpty(value)||value=="."||value==".."||value.EndsWith(".",StringComparison.Ordinal)||
                value.EndsWith(" ",StringComparison.Ordinal)||value.Any(c=>char.IsControl(c)||":*?\"<>|\\/".IndexOf(c)>=0))return false;
            string stem=value.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
            if(new[]{"CON","PRN","AUX","NUL","CONIN$","CONOUT$"}.Contains(stem))return false;
            return !(stem.Length==4&&(stem.StartsWith("COM",StringComparison.Ordinal)||stem.StartsWith("LPT",StringComparison.Ordinal))&&
                "123456789¹²³".IndexOf(stem[3])>=0);
        }
        internal static bool IsExternalCleanupReference(string candidate,IEnumerable<string> dependencies,ISet<string> reviewed)
            =>!reviewed.Contains(candidate)&&dependencies.Any(reviewed.Contains);
        internal static bool IsBlockingCleanupRelation(string relation)=>relation!="no_observed_dependency";
        // The SDK can compile and serialize other programs even when one script or scene was targeted.
        internal const string CompilerScopeWarning="Unity/UdonSharp compilation and Play Mode entry can invoke project-wide callbacks and serialize unrelated program assets. A disposable scene is not a project isolation boundary; use a separate project or backed-up clone for compiler QA.";
        internal static JObject ColliderAuditCounts(JObject[] rows)
        {
            var duplicatePaths=new HashSet<string>(rows.GroupBy(r=>r.Value<string>("object_path"),StringComparer.Ordinal).Where(g=>g.Count()>1).Select(g=>g.Key),StringComparer.Ordinal);
            foreach(var row in rows){if(duplicatePaths.Contains(row.Value<string>("object_path")))row["skip_reason"]="ambiguous_path";else if(string.IsNullOrEmpty(row.Value<string>("skip_reason")))row["skip_reason"]=JValue.CreateNull();}
            return new JObject(rows.Where(r=>r["skip_reason"].Type!=JTokenType.Null).GroupBy(r=>r.Value<string>("skip_reason")).Select(g=>new JProperty(g.Key,g.Count())));
        }
        // Bottom-left pixel coordinates. Undo output flips then inverse clockwise rotation.
        internal static (int,int) FaceSourceCoordinate(int x,int y,int size,int rotate,bool flipX,bool flipY)
        {
            if(size<=0||x<0||y<0||x>=size||y>=size)throw new ArgumentOutOfRangeException("pixel");
            int last=size-1;if(flipX)x=last-x;if(flipY)y=last-y;
            switch(rotate){case 0:return(x,y);case 90:return(last-y,x);case 180:return(last-x,last-y);case 270:return(y,last-x);default:throw new ArgumentException("Invalid face rotation");}
        }
        internal static string RetireImportState(string state,int schema,bool hasDispatch,bool sameDomain,string requestedUtc,string assetWaitUtc,DateTime now)
        {
            if(state!="queued"&&state!="awaiting_asset"&&state!="importing")return null;
            if(schema!=ImportQueueSchema)
                return state=="queued"&&!hasDispatch?"upgrade_retired":"upgrade_interrupted";
            if(state=="importing"&&!sameDomain)return "import_interrupted";
            string timestamp=state=="awaiting_asset"?assetWaitUtc:requestedUtc;
            double timeout=state=="awaiting_asset"?30:120;
            if(state!="importing"&&(!DateTimeOffset.TryParse(timestamp,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var stamp)||
                (now.ToUniversalTime()-stamp.UtcDateTime).TotalSeconds>=timeout))
                return state=="queued"&&!hasDispatch?"queue_expired":"import_interrupted";
            return null;
        }
        internal static bool FallbackAllowed(string tool)
        {
            return tool!="project"&&tool!="batch"&&tool!="editor_code"&&!string.IsNullOrEmpty(tool);
        }
        // Length-prefixed fields avoid delimiter ambiguity; null and empty are distinct.
        internal static string ExactFileId(long id)=>id.ToString(CultureInfo.InvariantCulture);
        internal static string ReviewToken(params string[] fields)
        {
            using(var stream=new MemoryStream())
            using(var writer=new BinaryWriter(stream,Encoding.UTF8,true))
            using(var sha=SHA256.Create())
            {
                writer.Write(fields.Length);
                foreach(var field in fields){writer.Write(field!=null);if(field!=null)writer.Write(field);}
                writer.Flush();return BitConverter.ToString(sha.ComputeHash(stream.ToArray())).Replace("-","").ToLowerInvariant();
            }
        }
        internal static bool PreservesIdentities(IReadOnlyDictionary<string,string> before,IReadOnlyDictionary<string,string> after)
        {
            if(before==null||after==null||before.Count==0)return false;
            foreach(var pair in before)
                if(string.IsNullOrEmpty(pair.Value)||!after.TryGetValue(pair.Key,out var value)||value!=pair.Value)return false;
            return true;
        }
        internal static bool ValidLodLevel(float height,float previous,float width)
            => !float.IsNaN(height)&&height>=0&&height<=1&&height<previous&&!float.IsNaN(width)&&width>=0&&width<=1;
        internal static bool AllowedOverridePath(string path)
        {
            if(string.IsNullOrEmpty(path)||path=="m_Script"||path=="m_Name"||path=="m_ObjectHideFlags"||path=="m_GameObject"||path=="m_Component")return false;
            return !path.StartsWith("m_Father",StringComparison.Ordinal)&&!path.StartsWith("m_Children",StringComparison.Ordinal)&&
                !path.StartsWith("m_Prefab",StringComparison.Ordinal)&&!path.StartsWith("m_CorrespondingSourceObject",StringComparison.Ordinal)&&
                !path.Contains(".Array.")&&!path.EndsWith(".Array",StringComparison.Ordinal);
        }
        internal static bool IsImporterGeneratedDirty(bool shaderOutput,bool fontAtlas,bool importerSettings)
            =>!importerSettings&&(shaderOutput||fontAtlas);
        internal static bool RelevantDirtyBlocks(bool target,bool dependency,bool generated)
            =>target||(dependency&&!generated);
        internal static double[] SortedFiniteSamples(IEnumerable<double> values)
            =>values.Where(x=>x>=0&&!double.IsNaN(x)&&!double.IsInfinity(x)).OrderBy(x=>x).ToArray();
        internal static double NearestRank(double[] sorted,double fraction)
        {
            if(sorted==null||sorted.Length==0||double.IsNaN(fraction)||fraction<0||fraction>1)throw new ArgumentException("Invalid percentile input");
            return sorted[Math.Max(0,(int)Math.Ceiling(fraction*sorted.Length)-1)];
        }
        internal static bool NearConfiguredFrameCap(int cap,double fps)
            =>cap>0&&fps>0&&!double.IsNaN(fps)&&!double.IsInfinity(fps)&&Math.Abs(fps-cap)<=Math.Max(1,cap*.02);
        internal static bool IsOfficialRegistry(bool isDefault,string url)
        {
            return isDefault&&Uri.TryCreate(url,UriKind.Absolute,out var uri)&&uri.Scheme=="https"&&
                string.Equals(uri.Host,"packages.unity.com",StringComparison.OrdinalIgnoreCase)&&uri.IsDefaultPort&&
                string.IsNullOrEmpty(uri.UserInfo)&&string.IsNullOrEmpty(uri.Query)&&string.IsNullOrEmpty(uri.Fragment)&&uri.AbsolutePath=="/";
        }

        internal static bool CanReconcileNewSource(string state,bool sameHash,bool newSource,string originalDomain,string currentDomain,
            bool busy,bool concrete,bool importedTextMatches,bool compilerErrors,string compilationState,string requestedUtc,string observedUtc)
        {
            if(state!="queued"||!sameHash||!newSource||string.IsNullOrEmpty(originalDomain)||string.IsNullOrEmpty(currentDomain)||
                originalDomain==currentDomain||busy||!concrete||!importedTextMatches||compilerErrors||compilationState!="finished")return false;
            return DateTimeOffset.TryParse(requestedUtc,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var requested)&&
                DateTimeOffset.TryParse(observedUtc,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var observed)&&observed>=requested;
        }
    }
}
