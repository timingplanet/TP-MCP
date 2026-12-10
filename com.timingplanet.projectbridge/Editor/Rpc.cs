using System;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace TimingPlanet.ProjectBridge
{
    internal static class Rpc
    {
        private static JObject Result(JToken id, JToken result) => new JObject { ["jsonrpc"] = "2.0", ["id"] = id?.DeepClone() ?? JValue.CreateNull(), ["result"] = result };
        internal static JObject Error(JToken id, int code, string message) => new JObject { ["jsonrpc"] = "2.0", ["id"] = id?.DeepClone() ?? JValue.CreateNull(), ["error"] = new JObject { ["code"] = code, ["message"] = message } };
        internal static JObject Health(JToken id) => Result(id, ToolResult(BridgeServer.HealthSnapshot(), false));
        internal static JObject Receipt(JToken id,string operationId)=>Result(id,ToolResult(BridgeServer.CachedOperationStatus(operationId),false));
        internal static JObject TransportError(JToken id,int code,string message,string operationId,string dispatchState)
        {
            var result=Error(id,code,message);result["error"]["data"]=new JObject{["operation_id"]=operationId==null?JValue.CreateNull():new JValue(operationId),["dispatch_state"]=dispatchState};return result;
        }
        internal static JObject Handle(JObject request)
        {
            var id = request["id"]; var p = request["params"] as JObject ?? new JObject();
            switch (request.Value<string>("method"))
            {
                case "initialize":
                    string version = p.Value<string>("protocolVersion");
                    if (version != "2025-03-26" && version != "2025-06-18" && version != "2025-11-25") version = "2025-11-25";
                    return Result(id, new JObject { ["protocolVersion"] = version, ["capabilities"] = new JObject { ["tools"] = new JObject() }, ["serverInfo"] = new JObject { ["name"] = "project-bridge", ["version"] = BridgeServer.Version }, ["instructions"] = "TP-MCP (formerly Project Bridge), VRChat-first Unity editor. The legacy server identifier project-bridge is retained for compatibility. Inspect project and world/avatar before editing. Use object instance IDs from scene results. Save explicitly. Reacquire instance IDs after reload. Built-in object results include domain; pass expected_domain on scene-authoring requests to reject stale instance IDs before execution. Use expected_scene_token from scene results to reject stale scene identities even without domain reload. Bakery acceptance invalidates that token; save edits first, call bake separately, wait for terminal status then resolve paths again. Prefer exact scene paths in author builds. For uncertain calls, project.operation_status with the operation_id reports a bounded cached receipt even while the editor queue is blocked; omit operation_id to list recent receipts. For direct mutations optionally set request_id to a fresh 32-character lowercase hexadecimal ID before sending; do not replay unknown outcomes. project.context combines current scene setup, permission flags and job indicators. project.schema index_only=true lists compact tool/action names; returned_error may include partial changes. No receipt is not evidence of cancellation. During Unity reload the HTTP endpoint can briefly disappear. Wait for editor idle and reconnect to the same URL; do not resend mutations. If editor requests time out, project.health bypasses the editor queue and returns cached observations. project.schema returns the live catalog or a named tool schema, including enabled extensions. If the client caches extension names, project.extension_call is a confirmed fallback using the same trusted extension permission gates. This stateless HTTP server does not push tool-list notifications. For Udon source writes, poll udonsharp status; do not attach before compiled_type_available. program_created is not attachment; inspect compilation and verify actual runtime effects. Do not retry unknown mutations blindly after reload. confirm=true, expected hashes and expected GUIDs/paths guard against accidental or stale mutations; they are not human approval or authorization, and the local Permissions page is the only authorization boundary. Use the endpoint host 127.0.0.1 exactly as copied. After upgrading, reopen the MCP client to refresh tools/list. For disposable material/prefab/controller/clip cleanup use assets.dirty to identify unsaved assets, then assets.trash_preview then assets.trash with expected_guid and confirm=true; delete is not an assets action. Project status includes the live asset_actions enum. Poly Haven is optional and disabled by default. Review a plan, poll job status, confirm download, then confirm import and poll again. Never retry an unknown import or overwrite existing assets. Component add/set, material mutations, GameObject create/update and ProBuilder create return compact results by default; response_detail=full restores detailed fields. Use vrchat_world.set_spawns or world_network.set_spawns with replace=true to replace the spawn list. ProBuilder arch supports pivot_mode=arc_center. Use author.build for repeated scene creation with shared defaults, symbolic parents and native patterns; author.validate preflights without writing. If a script import is stale, inspect the job receipt, explicitly reimport without changing source, or cancel an undispatched job in Control Center Activity. For stale client schemas use project.schema and project.tool_call with matching catalog hash, object arguments and confirmation; project, batch and editor_code are excluded." });
                case "ping": return Result(id, new JObject());
                case "tools/list": return Result(id, new JObject { ["tools"] = ToolCatalog.Describe() });
                case "tools/call":
                    if (p["name"]?.Type != JTokenType.String) return Error(id, -32602, "Tool name must be a string");
                    string name = p.Value<string>("name");
                    if (!ToolCatalog.Exists(name)) return Error(id, -32602, "Unknown tool: " + name);
                    if (p["arguments"] != null && !(p["arguments"] is JObject)) return Error(id, -32602, "arguments must be an object");
                    var args = p["arguments"] as JObject ?? new JObject(); var watch = System.Diagnostics.Stopwatch.StartNew(); bool ok = false;
                    string operationId=null;bool tracked=false;
                    try {
                        operationId=OperationJournal.PrepareCall(p,Guid.NewGuid().ToString("N"));
                        if(operationId!=null)
                        {
                            if(!OperationJournal.ValidId(operationId))throw new ArgumentException("Invalid operation receipt ID");
                            if(!BridgeServer.BeginOperation(operationId))
                                return Result(id,ToolResult(new JObject{["code"]="DUPLICATE_OPERATION",["executed"]=false,["receipt"]=BridgeServer.OperationStatus(operationId)},true));
                            tracked=true;
                        }
                        if(TestRunnerOps.BlocksRemote)
                        {
                            string act=args.Value<string>("action");
                            bool statusOnly=(name=="project"&&new[]{"health","schema","status","operation_status","context"}.Contains(act))||
                                (name=="test_runner"&&new[]{"status","acknowledge"}.Contains(act))||
                                (name=="project"&&act=="tool_call"&&args.Value<string>("tool")=="test_runner"&&new[]{"status","acknowledge"}.Contains((args["arguments"] as JObject)?.Value<string>("action")))||name=="console";
                            if(!statusOnly)throw new InvalidOperationException("Unity test run active or outcome unknown; inspect test_runner.status before other calls.");
                        }
                        var result=ToolCatalog.Call(name, args); string effective=name=="project"&&args.Value<string>("action")=="tool_call"?args.Value<string>("tool"):name;
                        bool error = (effective=="batch" && result["failed_index"]!=null)||((effective=="batch"||effective=="author")&&result.Value<bool?>("ok")==false)||(effective=="udonsharp"&&(result.Value<string>("outcome")=="partial_or_unknown"||result.Value<string>("status")=="source_written_import_unconfirmed")); ok=!error; if(ToolCatalog.IsBuiltIn(name)&&result is JObject body){body["domain"]=BridgeServer.Domain;body["scene_token"]=BridgeServer.SceneToken;if(tracked)body["operation_id"]=operationId;} return Result(id, ToolResult(result, error)); }
                    catch (ToolCatalog.SceneTokenMismatchException e) { return Result(id,ToolResult(new JObject{["code"]="STALE_SCENE",["error"]=e.Message,["domain"]=BridgeServer.Domain,["scene_token"]=BridgeServer.SceneToken,["operation_id"]=tracked?operationId:null,["executed"]=false},true)); }
                    catch (ToolCatalog.DomainMismatchException e) { return Result(id,ToolResult(new JObject{["code"]="STALE_DOMAIN",["error"]=e.Message,["domain"]=BridgeServer.Domain,["operation_id"]=tracked?operationId:null,["executed"]=false},true)); }
                    catch (Exception e) { return Result(id, ToolResult(new JObject { ["error"] = e.GetBaseException().Message, ["domain"]=BridgeServer.Domain, ["operation_id"]=tracked?operationId:null }, true)); }
                    finally { if(tracked){try{BridgeServer.FinishOperation(operationId,!ok);}catch{/* Missing receipt is unknown, not permission to replay. */}} BridgeActivity.Record(name, args["action"]?.Type==JTokenType.String && System.Text.RegularExpressions.Regex.IsMatch(args.Value<string>("action"), "^[a-z_]{1,32}$") ? args.Value<string>("action") : null, ok, watch.ElapsedMilliseconds,tracked?operationId:null); }
                default: return Error(id, -32601, "Method not found");
            }
        }
        private static JObject ToolResult(JToken result, bool error)
        {
            var content = new JArray();
            if(result is JObject obj && obj["image_base64"] != null) { content.Add(new JObject{["type"]="image",["data"]=obj.Value<string>("image_base64"),["mimeType"]=obj.Value<string>("mime_type")}); obj.Remove("image_base64"); }
            content.Add(new JObject{["type"]="text",["text"]=result.ToString(Formatting.None)});
            return new JObject{["content"]=content,["isError"]=error};
        }
    }
}
