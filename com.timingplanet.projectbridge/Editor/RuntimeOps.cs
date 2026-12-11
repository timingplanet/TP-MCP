using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

namespace TimingPlanet.ProjectBridge
{
    // Persist a single transition record across the assembly reload. Never replay a dispatched request.
    [InitializeOnLoad]
    internal static class PlayTransitions
    {
        private const string Key="TimingPlanet.ProjectBridge.PlayTransition.v1";
        private static JObject job;
        static PlayTransitions()
        {
            try { job=JObject.Parse(SessionState.GetString(Key,"{}")); } catch { job=new JObject(); }
            BridgeServer.PublishTransition(job);
            EditorApplication.update+=Pump;
            EditorApplication.playModeStateChanged+=OnState;
        }
        private static void Save(){SessionState.SetString(Key,job.ToString(Newtonsoft.Json.Formatting.None));BridgeServer.PublishTransition(job);}
        private static string Stamp()=>DateTime.UtcNow.ToString("o");
        internal static bool Pending=>new[]{"queued","dispatched","transitioning"}.Contains(job.Value<string>("state"));
        internal static JObject Status()=> (JObject)job.DeepClone();
        private static void Finish(string state,string detail)
        { job["state"]=state;job["detail"]=detail;job["finished_utc"]=Stamp();Save(); }
        internal static JObject Request(bool play)
        {
            ToolCatalog.Write(true);
            if(Pending)
            {
                if(job.Value<bool>("target_playing")!=play)throw new InvalidOperationException("Opposite Play Mode transition pending; inspect project.status first");
                return Status();
            }
            if(EditorApplication.isPlaying!=EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Unity is already changing Play Mode; wait and inspect status");
            if(play&&!EditorApplication.isPlaying&&ScriptImports.HasPending)throw new InvalidOperationException("Script import or reload pending; inspect udonsharp jobs before Play Mode");
            job=new JObject{["job_id"]=Guid.NewGuid().ToString("N"),["target_playing"]=play,["state"]="queued",["requested_utc"]=Stamp(),["event_systems_before"]=EventSystemsBeforeTransition(),["compiler_scope_warning"]=DeveloperWorkflowPolicy.CompilerScopeWarning,["pending_script_imports_before"]=ScriptImports.HasPending};Save();
            if(EditorApplication.isPlaying==play)Finish("completed","Already in requested mode");
            EditorApplication.QueuePlayerLoopUpdate();
            return Status();
        }
        private static JArray EventSystemsBeforeTransition() { try { return RuntimeOps.EventSystems(); } catch { return new JArray(); } }
        private static void Pump()
        {
            if(!Pending)return;
            bool target=job.Value<bool>("target_playing");
            bool stable=EditorApplication.isPlaying==EditorApplication.isPlayingOrWillChangePlaymode;
            if(stable&&EditorApplication.isPlaying==target){Finish("completed","Observed requested mode");return;}
            if(DeveloperWorkflowPolicy.TryUtcTimestamp(job.Value<string>("requested_utc"),out var start)&&(DateTime.UtcNow-start.ToUniversalTime()).TotalSeconds>60){Finish("timed_out","Requested mode not observed; inspect Unity Console before retrying");return;}
            if(job.Value<string>("state")!="queued")return;
            if(!stable||EditorApplication.isCompiling||EditorApplication.isUpdating)return;
            try
            {
                ToolCatalog.Write(true);
                if(target&&ScriptImports.HasPending){Finish("blocked","Script import pending; inspect jobs");return;}
                job["state"]="dispatched";job["dispatched_utc"]=Stamp();Save();
                EditorApplication.isPlaying=target;
            }
            catch(Exception e){Finish("failed",e.GetBaseException().Message);}
        }
        private static void OnState(PlayModeStateChange state)
        {
            if(!Pending||job.Value<string>("state")=="queued")return;
            job["last_unity_event"]=state.ToString();job["last_event_utc"]=Stamp();
            bool target=job.Value<bool>("target_playing");
            if((target&&state==PlayModeStateChange.EnteredPlayMode)||(!target&&state==PlayModeStateChange.EnteredEditMode))Finish("completed","Unity confirmed transition");
            else {job["state"]="transitioning";Save();}
        }
    }

    internal static class RuntimeOps
    {
        internal static JObject ClientSim()
        {
            var type = VrchatTools.FindType("VRC.SDK3.ClientSim.ClientSimMain", "VRC.SDK3.ClientSim.ClientSimMainBehaviour");
            var instances = type == null || !typeof(Component).IsAssignableFrom(type) ? Array.Empty<Component>() : Resources.FindObjectsOfTypeAll(type).OfType<Component>().Where(c => c != null && !EditorUtility.IsPersistent(c) && c.gameObject.scene.IsValid() && c.gameObject.scene.isLoaded).ToArray();
            return new JObject { ["type_detected"] = type != null, ["type"] = type?.FullName, ["active_instances"] = instances.Count(c => c.gameObject.activeInHierarchy && (!(c is Behaviour b) || b.enabled)), ["note"] = "Detection is advisory: an active component does not prove simulator initialization or VRChat multiplayer behavior." };
        }
        internal static JArray EventSystems()
        {
            var type=VrchatTools.FindType("UnityEngine.EventSystems.EventSystem");
            if(type==null)return new JArray();
            return new JArray(Resources.FindObjectsOfTypeAll(type).OfType<Behaviour>().Where(c=>c!=null&&!EditorUtility.IsPersistent(c)&&c.gameObject.scene.IsValid()&&c.gameObject.scene.isLoaded).Select(c=>new JObject{["id"]=c.GetInstanceID(),["object_id"]=c.gameObject.GetInstanceID(),["path"]=ToolCatalog.HierarchyPath(c.gameObject),["scene"]=c.gameObject.scene.name,["active"]=c.isActiveAndEnabled,["enabled"]=c.enabled,["active_in_hierarchy"]=c.gameObject.activeInHierarchy,["scene_path"]=c.gameObject.scene.path}));
        }
        private static void RequirePlay(bool mutate)
        {
            if (mutate) ToolCatalog.Write(true);
            if (!EditorApplication.isPlaying || !EditorApplication.isPlayingOrWillChangePlaymode || PlayTransitions.Pending || EditorApplication.isCompiling || EditorApplication.isUpdating) throw new InvalidOperationException("Enter stable Play Mode first and reacquire instance IDs.");
        }
        private static Animator ReadyAnimator(int id)
        {
            var animator=ToolCatalog.ResolveComponent<Animator>(id);
            if(!animator.isInitialized)throw new InvalidOperationException("Animator is not initialized; inspect runtime_test.animator_info and check active/enabled/controller state. Reacquire the runtime avatar ID.");
            return animator;
        }
        private static void RequireBool(Animator animator,string name)
        {
            var p=animator.parameters.FirstOrDefault(x=>x.name==name);
            if(p==null)throw new ArgumentException("Animator parameter not found: "+name+"; inspect runtime_test.animator_info on the processed avatar");
            if(p.type!=AnimatorControllerParameterType.Bool)throw new ArgumentException("Animator parameter is "+p.type+", not Bool: "+name);
        }
        private static JObject AnimatorInfo(Animator animator,JObject a)
        {
            var controller=animator.runtimeAnimatorController; bool ready=animator.isInitialized;
            var parameters=ready?animator.parameters:Array.Empty<AnimatorControllerParameter>();
            var declared=controller as UnityEditor.Animations.AnimatorController;
            if(controller is AnimatorOverrideController over)declared=over.runtimeAnimatorController as UnityEditor.Animations.AnimatorController;
            var declaredParameters=declared==null?Array.Empty<AnimatorControllerParameter>():declared.parameters;
            int offset=Math.Max(0,a.Value<int?>("offset")??0),limit=ToolCatalog.Limit(a,50,200);
            var rows=new JArray(parameters.Skip(offset).Take(limit).Select(p=>new JObject{["name"]=p.name,["type"]=p.type.ToString(),["value"]=p.type==AnimatorControllerParameterType.Bool?(JToken)new JValue(animator.GetBool(p.name)):p.type==AnimatorControllerParameterType.Int?new JValue(animator.GetInteger(p.name)):p.type==AnimatorControllerParameterType.Float?new JValue(animator.GetFloat(p.name)):JValue.CreateNull()}));
            return new JObject{["animator_id"]=animator.GetInstanceID(),["object_id"]=animator.gameObject.GetInstanceID(),["hierarchy_path"]=ToolCatalog.HierarchyPath(animator.gameObject),["initialized"]=ready,["enabled"]=animator.enabled,["active_in_hierarchy"]=animator.gameObject.activeInHierarchy,["controller"]=controller==null?null:EditorOps.Info(controller),["live_parameters_available"]=ready,["parameter_count"]=ready?(JToken)new JValue(parameters.Length):JValue.CreateNull(),["controller_declared_parameter_count"]=declared==null?JValue.CreateNull():new JValue(declaredParameters.Length),["controller_declared_parameters"]=new JArray(declaredParameters.Skip(offset).Take(limit).Select(p=>new JObject{["name"]=p.name,["type"]=p.type.ToString()})),["offset"]=offset,["parameters"]=rows,["layers"]=new JArray(Enumerable.Range(0,ready?animator.layerCount:0).Select(i=>new JObject{["index"]=i,["name"]=animator.GetLayerName(i),["weight"]=animator.GetLayerWeight(i),["state_hash"]=animator.GetCurrentAnimatorStateInfo(i).fullPathHash})),["note"]="Live Unity Animator only; generated playable graph or SDK runtime may use other controllers. Uninitialized means parameter inventory is unavailable, not absent."};
        }
        static JObject LocalPlayer(string action,JObject a)
        {
            bool teleport=action=="teleport_local_player";RequirePlay(teleport);
            if(ClientSim().Value<int>("active_instances")!=1)throw new InvalidOperationException("Exactly one active ClientSim instance is required");
            var networking=VrchatTools.FindType("VRC.SDKBase.Networking");
            var playerType=VrchatTools.FindType("VRC.SDKBase.VRCPlayerApi");
            var player=networking?.GetProperty("LocalPlayer",System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Static)?.GetValue(null,null);
            if(player==null||playerType==null||!playerType.IsInstanceOfType(player))throw new InvalidOperationException("ClientSim local player not available");
            var isLocal=playerType.GetProperty("isLocal")?.GetValue(player,null)??playerType.GetField("isLocal")?.GetValue(player);
            if(!(isLocal is bool local)||!local)throw new InvalidOperationException("SDK did not confirm local player identity");
            var getPosition=playerType.GetMethod("GetPosition",Type.EmptyTypes);
            if(getPosition==null||getPosition.ReturnType!=typeof(Vector3))throw new InvalidOperationException("SDK GetPosition unavailable");
            Vector3 ReadPosition(){var pos=(Vector3)getPosition.Invoke(player,null);if(float.IsNaN(pos.x)||float.IsNaN(pos.y)||float.IsNaN(pos.z)||float.IsInfinity(pos.x)||float.IsInfinity(pos.y)||float.IsInfinity(pos.z))throw new InvalidOperationException("Invalid SDK position");return pos;}
            var before=ReadPosition();var result=new JObject{["position"]=ToolCatalog.V(before),["frame"]=Time.frameCount,["domain"]=BridgeServer.Domain,["scene_token"]=BridgeServer.SceneToken};
            if(!teleport)return result;
            if(a.Value<string>("expected_domain")!=BridgeServer.Domain||a.Value<string>("expected_scene_token")!=BridgeServer.SceneToken)throw new ArgumentException("Teleport requires current expected_domain and expected_scene_token from local_player_position");
            if(a.Value<bool?>("confirm")!=true||EditorApplication.isPaused)throw new ArgumentException("Teleport requires confirm=true and unpaused stable Play Mode");
            var destination=ToolCatalog.Vector(a["position"]);if(destination.sqrMagnitude>1000000f*1000000f)throw new ArgumentException("Destination outside supported coordinate range");
            var rotation=playerType.GetMethod("GetRotation",Type.EmptyTypes);
            var method=playerType.GetMethod("TeleportTo",new[]{typeof(Vector3),typeof(Quaternion)});
            if(method==null||rotation==null||rotation.ReturnType!=typeof(Quaternion))throw new InvalidOperationException("Installed SDK public teleport API unavailable");
            method.Invoke(player,new object[]{destination,(Quaternion)rotation.Invoke(player,null)});
            var after=ReadPosition();float distance=Vector3.Distance(after,destination);
            result["before"]=ToolCatalog.V(before);result["position"]=ToolCatalog.V(after);result["requested_position"]=ToolCatalog.V(destination);result["distance_m"]=distance;result["verified"]=distance<=.1f;result["note"]="Immediate SDK position observation, not proof of trigger execution. Poll local_player_position after a frame; do not blindly retry if not yet verified.";
            return result;
        }
        internal static JObject Run(string action, JObject a)
        {
            if (action == "status") return new JObject { ["playing"] = EditorApplication.isPlaying, ["paused"] = EditorApplication.isPaused, ["transitioning_to_play"] = !EditorApplication.isPlaying && EditorApplication.isPlayingOrWillChangePlaymode, ["play_transition"] = PlayTransitions.Status(), ["event_systems"] = EventSystems(), ["event_system_warning_history"] = BridgeLogs.EventSystemWarnings(), ["event_system_startup_trace"] = BridgeLogs.EventSystemTrace(), ["compiling"] = EditorApplication.isCompiling, ["scene"] = SceneManager.GetActiveScene().path, ["frame"] = Time.frameCount, ["clientsim"] = ClientSim(), ["compilation"] = BridgeLogs.Compilation() };
            if(action=="local_player_position"||action=="teleport_local_player")return LocalPlayer(action,a);
            if (action == "mark_logs") return BridgeLogs.Mark();
            if (action == "logs_since") return BridgeLogs.Since(ToolCatalog.Required(a,"generation"), a.Value<long?>("sequence") ?? throw new ArgumentException("Missing sequence"), ToolCatalog.Limit(a,100,200));
            if (action == "pause" || action == "resume" || action == "step")
            {
                RequirePlay(true);
                if (action == "step") { if (!EditorApplication.isPaused) throw new InvalidOperationException("Pause before stepping."); EditorApplication.Step(); }
                else EditorApplication.isPaused = action == "pause";
                return new JObject { ["requested"] = action, ["paused"] = EditorApplication.isPaused, ["frame"] = Time.frameCount, ["note"] = "Frame advance is asynchronous; inspect again on the next call." };
            }
            if (action == "click_button")
            {
                RequirePlay(true);
                if (EditorApplication.isPaused && a.Value<bool?>("allow_paused")!=true) throw new InvalidOperationException("Resume Play Mode or explicitly set allow_paused=true to invoke listeners without advancing a frame.");
                var button = ToolCatalog.UiButton(ToolCatalog.RequiredId(a,"id"));
                if (button.GetType().FullName != "UnityEngine.UI.Button" || !(button is Behaviour behaviour) || !behaviour.isActiveAndEnabled) throw new ArgumentException("Active Unity UI Button component ID required.");
                var interactable = button.GetType().GetMethod("IsInteractable", Type.EmptyTypes);
                if (interactable == null || !(interactable.Invoke(button,null) is bool allowed) || !allowed) throw new InvalidOperationException("Button is not interactable.");
                var click = button.GetType().GetProperty("onClick")?.GetValue(button,null) as UnityEvent;
                if (click == null) throw new InvalidOperationException("Button event unavailable.");
                click.Invoke();
                return new JObject { ["invoked"] = true, ["paused"] = EditorApplication.isPaused, ["frame"] = Time.frameCount, ["note"] = "Invoked actual onClick listeners directly; not a raycast, VR input, or proof of successful listener behavior. Observe targets and logs next." };
            }
            if(action=="playable_graph"||action=="set_playable_bool"){
                RequirePlay(action=="set_playable_bool");return PlayableInspection.Run(action,ToolCatalog.ResolveComponent<Animator>(ToolCatalog.RequiredId(a,"id")),a);
            }
            if(action=="animator_info" || action=="set_animator_bool")
            {
                RequirePlay(action=="set_animator_bool"); int id=ToolCatalog.RequiredId(a,"id");
                if(action=="animator_info")return AnimatorInfo(ToolCatalog.ResolveComponent<Animator>(id),a);
                if(a.Value<bool?>("confirm")!=true)throw new ArgumentException("confirm=true required for direct runtime Animator parameter mutation");
                var animator=ReadyAnimator(id);string name=ToolCatalog.Required(a,"parameter");RequireBool(animator,name);
                bool value=a.Value<bool?>("bool_value")??throw new ArgumentException("Missing bool_value"); animator.SetBool(name,value);
                return new JObject{["animator_id"]=animator.GetInstanceID(),["parameter"]=name,["value"]=animator.GetBool(name),["frame"]=Time.frameCount,["note"]="Direct Animator mutation in Play Mode only; not VRChat expression menu input. Observe actual effects after evaluation."};
            }
            if (action == "observe")
            {
                RequirePlay(false);
                int id = ToolCatalog.RequiredId(a,"id"); string kind = ToolCatalog.Required(a,"kind"); JToken value; AnimatorStateInfo? state=null; string layerName=null;
                if(kind=="position"||kind=="local_position"||kind=="moved")
                {
                    var tr=ToolCatalog.FindObject(id).transform;
                    var pos=kind=="local_position"?tr.localPosition:tr.position;
                    var answer=new JObject{["id"]=id,["kind"]=kind,["value"]=ToolCatalog.V(pos),["frame"]=Time.frameCount,["domain"]=BridgeServer.Domain,["scene_token"]=BridgeServer.SceneToken};
                    if(kind=="moved")
                    {
                        if(a["baseline"]==null||a.Value<string>("expected_domain")!=BridgeServer.Domain)throw new ArgumentException("moved requires baseline XYZ and current expected_domain from position observation");
                        float min=a.Value<float?>("min_distance")??.01f;
                        if(float.IsNaN(min)||float.IsInfinity(min)||min<=0)throw new ArgumentException("min_distance must be finite and positive");
                        float distance=Vector3.Distance(pos,ToolCatalog.Vector(a["baseline"]));answer["distance_m"]=distance;answer["passed"]=distance>=min;
                    }
                    else if(a["expected"]!=null){float tolerance=a.Value<float?>("tolerance")??.01f;if(float.IsNaN(tolerance)||float.IsInfinity(tolerance)||tolerance<0)throw new ArgumentException("Invalid tolerance");answer["passed"]=Vector3.Distance(pos,ToolCatalog.Vector(a["expected"]))<=tolerance;}
                    return answer;
                }
                if (kind == "active") value = new JValue(ToolCatalog.FindObject(id).activeInHierarchy);
                else if (kind == "light_enabled") { var light = ToolCatalog.ResolveComponent<Light>(id); if (light == null) throw new ArgumentException("Light component ID required."); value = new JValue(light.enabled); }
                else if (kind == "renderer_enabled") { var renderer = ClipOps.ResolveRenderer(id); if (renderer == null) throw new ArgumentException("Renderer component ID required."); value = new JValue(renderer.enabled); }
                else if(kind=="audio_volume"||kind=="audio_playing")
                {
                    var source=ToolCatalog.FindComponent(id) as AudioSource;
                    if(source==null)throw new ArgumentException("AudioSource component ID required");
                    value=kind=="audio_volume"?new JValue(source.volume):new JValue(source.isPlaying);
                }
                else if(kind=="udon_variable") value=UdonIntegration.ObserveVariable(id,ToolCatalog.Required(a,"name"));
                else if (kind == "animator_bool") { var animator = ReadyAnimator(id); string name = ToolCatalog.Required(a,"parameter"); RequireBool(animator,name); value = new JValue(animator.GetBool(name)); }
                else if (kind == "material_slot") { var renderer=ClipOps.ResolveRenderer(id); int slot=a.Value<int?>("slot")??0; var materials=renderer.sharedMaterials; if(slot<0||slot>=materials.Length)throw new ArgumentException("Material slot out of range"); value=new JValue(materials[slot]==null?"":AssetDatabase.GetAssetPath(materials[slot])); }
                else if (kind == "animator_state") { var animator=ToolCatalog.ResolveComponent<Animator>(id); int layer=a.Value<int?>("layer")??0; if(animator==null||!animator.isInitialized||layer<0||layer>=animator.layerCount)throw new ArgumentException("Initialized Animator and valid layer required"); state=animator.GetCurrentAnimatorStateInfo(layer); layerName=animator.GetLayerName(layer); value=new JValue(state.Value.fullPathHash); }
                else throw new ArgumentException("Unsupported observation kind.");
                var result = new JObject { ["id"] = id, ["kind"] = kind, ["value"] = value, ["frame"] = Time.frameCount,["domain"]=BridgeServer.Domain,["scene_token"]=BridgeServer.SceneToken };
                if(kind=="audio_volume"||kind=="audio_playing")result["note"]="AudioSource property observation only; not proof of audible output, attenuation or mixer routing.";
                if(kind=="udon_variable"){result["name"]=a.Value<string>("name");result["note"]="Live public Udon program variable; not multiplayer evidence.";}
                if(a["min"]!=null||a["max"]!=null)
                {
                    if(kind!="audio_volume"&&kind!="udon_variable")throw new ArgumentException("min/max supported only for numeric audio_volume or udon_variable");
                    if(a["expected"]!=null||(value.Type!=JTokenType.Float&&value.Type!=JTokenType.Integer))throw new ArgumentException("Numeric range requires numeric observation and no expected value");
                    double? min=a["min"]==null?(double?)null:EditorOps.Number(a["min"]),max=a["max"]==null?(double?)null:EditorOps.Number(a["max"]);
                    if(min.HasValue&&max.HasValue&&min.Value>max.Value)throw new ArgumentException("min exceeds max");
                    double actual=value.Value<double>();result["passed"]=(!min.HasValue||actual>=min.Value)&&(!max.HasValue||actual<=max.Value);return result;
                }
                if(state.HasValue){result["layer_name"]=layerName;result["short_name_hash"]=state.Value.shortNameHash;result["full_path_hash"]=state.Value.fullPathHash;}
                if (a["expected"] != null) {
                    if(state.HasValue && a["expected"].Type==JTokenType.String){string expected=ToolCatalog.Required(a,"expected");bool full=expected.Contains(".");result["passed"]=full?state.Value.IsName(expected):state.Value.shortNameHash==Animator.StringToHash(expected);result["assertion_kind"]=full?"full_state_path":"short_state_name_hash";}
                    else if((kind=="audio_volume"||kind=="udon_variable")&&(value.Type==JTokenType.Float||value.Type==JTokenType.Integer)&&(a["expected"].Type==JTokenType.Float||a["expected"].Type==JTokenType.Integer)) {double expected=a["expected"].Value<double>(),actual=value.Value<double>();double tolerance=a["tolerance"]==null?0:EditorOps.Number(a["tolerance"]);if(double.IsNaN(expected)||double.IsInfinity(expected)||tolerance<0)throw new ArgumentException("Invalid numeric expectation or tolerance");result["passed"]=Math.Abs(actual-expected)<=tolerance;}
                    else {if (a["expected"].Type != value.Type) throw new ArgumentException("Expected value must match observation type: "+value.Type); result["passed"] = JToken.DeepEquals(value,a["expected"]);}
                }
                return result;
            }
            throw new ArgumentException("Unknown runtime test action.");
        }
    }
}
