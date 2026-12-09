using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace TimingPlanet.ProjectBridge.Tests
{
    // Needs the full Unity-backed catalog. Each Call case fails validation before dispatch.
    public class CatalogTests
    {
        [TestCase("UnityEngine.dll", true)]
        [TestCase("UnityEngine.CoreModule.dll", false)]
        [TestCase("UnityEditor.dll", false)]
        public void TrustedCodeExcludesOnlyLegacyEngineAggregate(string path, bool legacy)
        {
            Assert.AreEqual(legacy, AdvancedCode.IsLegacyEngineReference(path));
        }

        [Test]
        public void OptionalLightingEnumUsesInstalledOptionIndices()
        {
            Assert.AreEqual(1, OptionalLightingOps.EnumIndex(new JValue(1), 2));
            Assert.Throws<ArgumentException>(() => OptionalLightingOps.EnumIndex(new JValue(-1), 2));
            Assert.Throws<ArgumentException>(() => OptionalLightingOps.EnumIndex(new JValue(2), 2));
            Assert.Throws<ArgumentException>(() => OptionalLightingOps.EnumIndex(new JValue("1"), 2));
        }

        [Test]
        public void CallRejectsBadArgumentsBeforeDispatch()
        {
            Assert.Throws<ArgumentException>(() => ToolCatalog.Call("console", new JObject { ["limit"] = "5" }));
            Assert.Throws<ArgumentException>(() => ToolCatalog.Call("console", new JObject { ["not_a_field"] = 1 }));
            Assert.Throws<ArgumentException>(() => ToolCatalog.Call("batch", new JObject()));
            Assert.Throws<ArgumentException>(() => ToolCatalog.Call("gameobject", new JObject { ["action"] = "explode" }));
        }

        [Test]
        public void BuiltInCatalogHas41StrictObjectSchemas()
        {
            var builtIns = ToolCatalog.Describe().OfType<JObject>().Where(t => ToolCatalog.IsBuiltIn(t.Value<string>("name"))).ToArray();
            Assert.AreEqual(41, builtIns.Length);
            Assert.AreEqual(41, builtIns.Select(t => t.Value<string>("name")).Distinct().Count());
            foreach (var tool in builtIns)
            {
                var schema = (JObject)tool["inputSchema"];
                Assert.AreEqual("object", schema.Value<string>("type"), tool.Value<string>("name"));
                Assert.AreEqual(false, schema.Value<bool>("additionalProperties"), tool.Value<string>("name"));
                Assert.IsInstanceOf<JObject>(schema["properties"], tool.Value<string>("name"));
                Assert.IsFalse(string.IsNullOrWhiteSpace(tool.Value<string>("description")), tool.Value<string>("name"));
            }
        }

        [TestCase("queued", false, false, false, 1000, "canceled_before_dispatch")]
        [TestCase("dispatching", false, false, false, 1000, "dispatching")]
        [TestCase("awaiting_activity", false, false, false, 119, "awaiting_activity")]
        [TestCase("awaiting_activity", false, false, false, 121, "no_activity_observed")]
        [TestCase("awaiting_activity", true, false, false, 121, "running")]
        [TestCase("running", false, true, false, 1, "idle_without_completion_event")]
        [TestCase("running", false, true, true, 1, "completion_event_observed")]
        [TestCase("running", true, true, true, 1, "running")]
        [TestCase("running", null, true, true, 121, "busy_state_unknown")]
        [TestCase("reviewed_unknown", false, false, false, 1000, "reviewed_unknown")]
        [TestCase("queued", false, false, false, 29, "queued")]
        [TestCase("queued", false, false, false, 30, "canceled_before_dispatch")]
        public void BakeryObservationNeverInventsCompletion(string state,bool? busy,bool sawRunning,bool completion,int elapsed,string expected)
        {
            Assert.AreEqual(expected,OptionalLightingOps.ObserveBakery(state,busy,sawRunning,completion,elapsed));
        }

        [Test]
        public void AstralCompatibilityOptionsAreAdvertised()
        {
            var tools=ToolCatalog.Describe().OfType<JObject>().ToDictionary(t=>t.Value<string>("name"));
            Assert.IsTrue(tools["component"]["inputSchema"]["properties"]["response_detail"]["enum"].Values<string>().Contains("full"));
            Assert.IsTrue(tools["material"]["inputSchema"]["properties"]["response_detail"]["enum"].Values<string>().Contains("compact"));
            Assert.IsTrue(tools["probuilder"]["inputSchema"]["properties"]["pivot_mode"]["enum"].Values<string>().Contains("arc_center"));
            Assert.IsTrue(tools["vrchat_world"]["inputSchema"]["properties"]["action"]["enum"].Values<string>().Contains("set_spawns"));
        }

        [Test]
        public void SweepAndLoftSupportConcaveProfileAndRejectInvalidPolygons()
        {
            var profile=new[]{new UnityEngine.Vector2(0,0),new UnityEngine.Vector2(2,0),new UnityEngine.Vector2(2,1),new UnityEngine.Vector2(1,1),new UnityEngine.Vector2(1,2),new UnityEngine.Vector2(0,2)};
            Assert.AreEqual(12,ProBuilderOps.TriangulateProfile(profile).Length);
            var sections=ProBuilderOps.SweepSections(profile,new[]{UnityEngine.Vector3.zero,new UnityEngine.Vector3(0,0,3)},UnityEngine.Vector3.up);
            var vertices=new System.Collections.Generic.List<UnityEngine.Vector3>();var faces=new System.Collections.Generic.List<int[]>();
            ProBuilderOps.LoftGeometry(sections,true,vertices,faces);
            Assert.AreEqual(8,faces.Count);Assert.AreEqual(36,vertices.Count);
            Assert.AreEqual(3f,vertices.Max(v=>v.z),.0001f);
            var firstCap=faces[6];Assert.Less(UnityEngine.Vector3.Cross(vertices[firstCap[1]]-vertices[firstCap[0]],vertices[firstCap[2]]-vertices[firstCap[0]]).z,0);
            var bad=new[]{new UnityEngine.Vector2(0,0),new UnityEngine.Vector2(1,1),new UnityEngine.Vector2(0,1),new UnityEngine.Vector2(1,0)};
            Assert.Throws<ArgumentException>(()=>ProBuilderOps.TriangulateProfile(bad));
        }

        [Test]
        public void FieldProjectionKeepsIdentityAndAllowsExplicitFields()
        {
            var row=new JObject{["id"]=7,["name"]="Wall",["position"]=new JArray(0,1,2),["components"]=new JArray("MeshRenderer")};
            var compact=ToolCatalog.ProjectFields(row,new JObject(),new[]{"name"},"id");
            Assert.AreEqual(2,compact.Count);Assert.AreEqual(7,compact.Value<int>("id"));
            var explicitFields=ToolCatalog.ProjectFields(row,new JObject{["fields"]=new JArray("position")},new[]{"name"},"id");
            Assert.IsNotNull(explicitFields["position"]);Assert.IsNull(explicitFields["components"]);
            Assert.Throws<ArgumentException>(()=>ToolCatalog.ProjectFields(row,new JObject{["fields"]=new JArray("typo")},new[]{"name"},"id"));
        }

        [Test]
        public void CompactPolyHavenResultRetainsDestinationAndWarnings()
        {
            var source=new JObject{["destination"]="Assets/Test",["files"]=new JArray(new JObject{["url"]="https://example.invalid/file",["sha256"]="fixture"}),["warnings"]=new JArray("test warning"),["imported_assets"]=new JArray(new JObject{["path"]="Assets/Test/material.mat"})};
            var compact=PolyHavenOps.CompactDownloadResult(source);
            Assert.IsNull(compact["files"]);Assert.AreEqual(1,compact.Value<int>("file_count"));
            Assert.AreEqual("Assets/Test",compact.Value<string>("destination"));
            Assert.AreEqual("test warning",compact["warnings"][0].Value<string>());
            Assert.IsNotNull(compact["imported_assets"]);Assert.IsNotNull(source["files"]);
        }

        [Test]
        public void SketchfabDownloadUsesPersonalTokenByDefault()
        {
            Assert.AreEqual("personal_token",SketchfabOps.SelectDownloadAuth(null,true,true));
            Assert.AreEqual("personal_token",SketchfabOps.SelectDownloadAuth("auto",true,false));
            Assert.AreEqual("oauth",SketchfabOps.SelectDownloadAuth("auto",false,true));
            Assert.AreEqual("oauth",SketchfabOps.SelectDownloadAuth("oauth",true,true));
            Assert.Throws<ArgumentException>(()=>SketchfabOps.SelectDownloadAuth("personal_token",false,true));
            Assert.Throws<ArgumentException>(()=>SketchfabOps.SelectDownloadAuth("auto",false,false));
            Assert.Throws<ArgumentException>(()=>SketchfabOps.SelectDownloadAuth("unknown",true,true));
            Assert.AreEqual("Token fixture",SketchfabOps.AuthorizationHeader("fixture",false));
            Assert.AreEqual("Bearer fixture",SketchfabOps.AuthorizationHeader("fixture",true));
            Assert.IsNull(SketchfabOps.AuthorizationHeader(null,false));
        }

        [Test]
        public void SketchfabLicenseAllowlistRejectsUnknownOrRestrictedTerms()
        {
            Assert.IsTrue(SketchfabOps.SupportedLicense("https://creativecommons.org/licenses/by/4.0/"));
            Assert.IsTrue(SketchfabOps.SupportedLicense("https://creativecommons.org/publicdomain/zero/1.0/"));
            Assert.IsFalse(SketchfabOps.SupportedLicense("https://creativecommons.org/licenses/by-nc/4.0/"));
            Assert.IsFalse(SketchfabOps.SupportedLicense("https://creativecommons.org.evil.example/licenses/by/4.0/"));
            Assert.IsFalse(SketchfabOps.SupportedLicense("http://creativecommons.org/licenses/by/4.0/"));
            Assert.Catch<InvalidOperationException>(()=>SketchfabOps.ValidateGlb(new byte[24]));
            byte[] Fixture(string json)
            {
                while(json.Length%4!=0)json+=" ";
                byte[] text=System.Text.Encoding.UTF8.GetBytes(json);
                using(var memory=new System.IO.MemoryStream())using(var writer=new System.IO.BinaryWriter(memory))
                {
                    writer.Write(0x46546c67u);writer.Write(2u);writer.Write((uint)(28+text.Length+4));writer.Write((uint)text.Length);writer.Write(0x4e4f534au);writer.Write(text);writer.Write(4u);writer.Write(0x004e4942u);writer.Write(0u);return memory.ToArray();
                }
            }
            var valid=Fixture("{\"asset\":{\"version\":\"2.0\"},\"buffers\":[{\"byteLength\":4}],\"meshes\":[{}]}");
            Assert.AreEqual(1,SketchfabOps.ValidateGlb(valid).Value<int>("mesh_count"));
            string digest;using(var hash=System.Security.Cryptography.SHA256.Create())digest=BitConverter.ToString(hash.ComputeHash(valid)).Replace("-","").ToLowerInvariant();
            var staged=new JObject{["uid"]=new string('a',32),["creator"]="Fixture",["downloadable"]=true,["license"]=new JObject{["url"]="https://creativecommons.org/licenses/by/4.0/"},["bytes"]=valid.Length,["sha256"]=digest};
            Assert.DoesNotThrow(()=>SketchfabOps.VerifyStagedDownload(staged,valid));
            staged["sha256"]=new string('0',64);
            Assert.Throws<System.IO.IOException>(()=>SketchfabOps.VerifyStagedDownload(staged,valid));
            var external=Fixture("{\"asset\":{\"version\":\"2.0\"},\"buffers\":[{\"byteLength\":4,\"uri\":\"https://example.invalid/file.bin\"}]}");
            Assert.Catch<InvalidOperationException>(()=>SketchfabOps.ValidateGlb(external));
            var model=SketchfabOps.Model(new JObject{["uid"]=new string('a',32),["license"]=new JObject{["url"]="http://creativecommons.org/licenses/by/4.0/"}});
            Assert.AreEqual("https://creativecommons.org/licenses/by/4.0/",model["license"].Value<string>("url"));
        }

        [Test]
        public void HydraulicErosionIsDeterministicAndFinite()
        {
            var a=new float[33,33];for(int z=0;z<33;z++)for(int x=0;x<33;x++)a[z,x]=.2f+.6f*x/32;
            var b=(float[,])a.Clone();var original=(float[,])a.Clone();
            AuthoringOps.HydraulicErode(a,42,1000,.6f);AuthoringOps.HydraulicErode(b,42,1000,.6f);
            CollectionAssert.AreEqual(a.Cast<float>().ToArray(),b.Cast<float>().ToArray());
            Assert.IsTrue(a.Cast<float>().All(x=>x>=0&&x<=1));Assert.IsTrue(a.Cast<float>().Zip(original.Cast<float>(),(x,y)=>Math.Abs(x-y)).Any(d=>d>.00001f));
        }

        [Test]
        public void DomainGuardRejectsOldTokens()
        {
            Assert.DoesNotThrow(()=>ToolCatalog.RequireDomain(null,"new"));
            Assert.DoesNotThrow(()=>ToolCatalog.RequireDomain("same","same"));
            Assert.Throws<ToolCatalog.DomainMismatchException>(()=>ToolCatalog.RequireDomain("old","new"));
        }

        [Test]
        public void RevolvedHemisphereHasOpenBaseAndNondegeneratePoles()
        {
            var profile=ProBuilderOps.HemisphereProfile(2,8);
            Assert.AreEqual(new UnityEngine.Vector2(2,0),profile[0]);Assert.AreEqual(new UnityEngine.Vector2(0,2),profile[8]);
            var vertices=new System.Collections.Generic.List<UnityEngine.Vector3>();var faces=new System.Collections.Generic.List<int[]>();
            ProBuilderOps.RevolvedGeometry(profile,24,false,vertices,faces);
            Assert.AreEqual(192,faces.Count);Assert.AreEqual(24,faces.Count(f=>f.Length==3));
            Assert.That(vertices.All(v=>v.y>=0&&v.y<=2));
            foreach(var face in faces)for(int i=0;i<face.Length;i+=3)
            {
                var a=vertices[face[i]];var b=vertices[face[i+1]];var c=vertices[face[i+2]];
                var normal=UnityEngine.Vector3.Cross(b-a,c-a);
                Assert.Greater(normal.sqrMagnitude,1e-10f);
                Assert.Greater(UnityEngine.Vector3.Dot(normal,(a+b+c)/3),0f);
            }
            ProBuilderOps.RevolvedGeometry(profile,24,true,vertices,faces);
            Assert.AreEqual(384,faces.Count);
            var f0=faces[192];Assert.Less(UnityEngine.Vector3.Dot(UnityEngine.Vector3.Cross(vertices[f0[1]]-vertices[f0[0]],vertices[f0[2]]-vertices[f0[0]]),vertices[f0[0]]),0f);
        }
        [Test]
        public void ClosedLatheWrapsProfileAndRejectsAxis()
        {
            var p=new[]{new UnityEngine.Vector2(1,0),new UnityEngine.Vector2(2,0),new UnityEngine.Vector2(2,1),new UnityEngine.Vector2(1,1)};
            var v=new System.Collections.Generic.List<UnityEngine.Vector3>();var f=new System.Collections.Generic.List<int[]>();
            ProBuilderOps.RevolvedGeometry(p,12,false,v,f,true);
            Assert.AreEqual(48,f.Count);
            Assert.IsTrue(f.All(x=>x.Length==6));
            Assert.IsTrue(v.All(x=>x.x*x.x+x.z*x.z>=.99f));
            p[0]=UnityEngine.Vector2.zero;
            Assert.Throws<ArgumentException>(()=>ProBuilderOps.RevolvedGeometry(p,12,false,v,f,true));
        }
        [Test]
        public void ReferenceResolutionRequiresUniqueCompatibleComponent()
        {
            var go=new UnityEngine.GameObject("reference-test");
            try
            {
                Assert.AreSame(go.transform,ToolCatalog.ResolvePropertyReference(go,typeof(UnityEngine.Transform)));
                var source=go.AddComponent<UnityEngine.AudioSource>();
                Assert.AreSame(source,ToolCatalog.ResolvePropertyReference(go,typeof(UnityEngine.AudioSource)));
                go.AddComponent<UnityEngine.AudioSource>();
                Assert.Throws<ArgumentException>(()=>ToolCatalog.ResolvePropertyReference(go,typeof(UnityEngine.AudioSource)));
                Assert.AreSame(source,ToolCatalog.ResolvePropertyReference(source,typeof(UnityEngine.AudioSource)));
            }
            finally{UnityEngine.Object.DestroyImmediate(go);}
        }
        [Test]
        public void PackedTerrainIsLittleEndianAndBounded()
        {
            var samples=new float[64,64];samples[0,1]=.5f;samples[1,0]=1f;
            var packed=AuthoringOps.PackHeights(samples);var bytes=Convert.FromBase64String(packed);
            Assert.AreEqual(16384,bytes.Length);Assert.Less(packed.Length,25000);
            CollectionAssert.AreEqual(new byte[]{0,0,0,63},bytes.Skip(4).Take(4).ToArray());
            CollectionAssert.AreEqual(new byte[]{0,0,128,63},bytes.Skip(256).Take(4).ToArray());
        }

        [Test]
        public void NativeAuthorPatternsAreBoundedAndDeterministic()
        {
            var p=WorkflowOps.ExpandPattern(new JObject{["type"]="linear",["start"]=new JArray(1,2,3),["step"]=new JArray(2,0,-1),["count"]=3});
            Assert.AreEqual(3,p.Count);Assert.AreEqual(5f,p[2]["position"][0].Value<float>());Assert.AreEqual(1f,p[2]["position"][2].Value<float>());
            var r=WorkflowOps.ExpandPattern(new JObject{["type"]="radial",["center"]=new JArray(0,1,0),["radius"]=2,["count"]=4,["orient"]="radial"});
            Assert.AreEqual(4,r.Count);Assert.AreEqual(2f,r[0]["position"][0].Value<float>(),.001f);Assert.AreEqual(2f,r[1]["position"][2].Value<float>(),.001f);Assert.AreEqual(-2f,r[2]["position"][0].Value<float>(),.001f);
            var grid=WorkflowOps.ExpandPattern(new JObject{["type"]="grid",["counts"]=new JArray(2,1,3),["start"]=new JArray(0,0,0),["step"]=new JArray(1,1,2)});
            Assert.AreEqual(6,grid.Count);Assert.AreEqual(4f,grid[5]["position"][2].Value<float>());
            Assert.Throws<ArgumentException>(()=>WorkflowOps.ExpandPattern(new JObject{["type"]="linear",["count"]=257,["start"]=new JArray(0,0,0),["step"]=new JArray(1,0,0)}));
            Assert.Throws<ArgumentException>(()=>WorkflowOps.ExpandPattern(new JObject{["type"]="grid",["counts"]=new JArray(16,16,2),["start"]=new JArray(0,0,0),["step"]=new JArray(1,1,1)}));
        }

        [Test]
        public void PackagePrefabPathsAreReadScopedAndBatchLightingIsLimited()
        {
            Assert.IsNull(EditorOps.PackagePrefabId("Packages",true));
            Assert.AreEqual("example.viz",EditorOps.PackagePrefabId("Packages/example.viz/Prefabs/Screen.prefab",false));
            Assert.Throws<ArgumentException>(()=>EditorOps.PackagePrefabId("Packages/example.viz/../Other.prefab",false));
            Assert.Throws<ArgumentException>(()=>EditorOps.PackagePrefabId("Packages/example.viz/file.cs",false));
            Assert.Throws<ArgumentException>(()=>EditorOps.PackagePrefabId("Assets/Screen.prefab",false));
            Assert.IsTrue(WorkflowOps.LightingBatchAllowed("lighting_add_many"));
            Assert.IsTrue(WorkflowOps.LightingBatchAllowed("lighting_configure"));
            Assert.IsFalse(WorkflowOps.LightingBatchAllowed("bakery_start"));
            Assert.IsFalse(WorkflowOps.LightingBatchAllowed("lighting_generate_atlas"));
            Assert.IsFalse(WorkflowOps.LightingBatchAllowed("place_prefab"));
        }

        [Test]
        public void MixedAuthorDefaultsAndVizVidScope()
        {
            var args=new JObject{["action"]="validate",["defaults"]=new JObject{["collider"]="none"},["items"]=new JArray(new JObject{["kind"]="primitive"},new JObject{["kind"]="text",["text"]="QA"})};
            var result=WorkflowOps.Author(args);
            Assert.IsTrue(result.Value<bool>("ok"),result.ToString());
            Assert.That(result["skipped_defaults"].Values<string>(),Does.Contain("text:collider"));
            args["items"][1]["collider"]="none";
            Assert.IsFalse(WorkflowOps.Author(args).Value<bool>("ok"));
            Assert.IsTrue(WorkflowOps.IntegrationBatchAllowed("vizvid_playlist_append"));
            Assert.IsFalse(WorkflowOps.IntegrationBatchAllowed("bakery_start"));
            Assert.AreEqual("https://example.com/video",IntegrationOps.PlaylistUrl("https://example.com/video"));
            Assert.Throws<ArgumentException>(()=>IntegrationOps.PlaylistUrl("file:///video.mp4"));
            Assert.Throws<ArgumentException>(()=>IntegrationOps.PlaylistUrl("https://user:secret@example.com/video"));
        }

        [Test]
        public void BoundsAndComponentTypeSummaryUseLiveSceneGeometry()
        {
            var go=UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
            try
            {
                go.transform.position=new UnityEngine.Vector3(12,3,0);
                Assert.IsTrue(ToolCatalog.OverlapsBounds(go,new UnityEngine.Bounds(go.transform.position,UnityEngine.Vector3.one),"renderer"));
                Assert.IsFalse(ToolCatalog.OverlapsBounds(go,new UnityEngine.Bounds(UnityEngine.Vector3.zero,UnityEngine.Vector3.one),"renderer"));
                var row=ToolCatalog.ObjectListRow(go,new JObject{["fields"]=new JArray("component_types")});
                Assert.That(row["component_types"].Values<string>(),Does.Contain("UnityEngine.MeshRenderer"));Assert.IsNull(row["components"]);
            }
            finally{UnityEngine.Object.DestroyImmediate(go);}
        }

        [Test]
        public void SceneIdentityAndBoundsFilters()
        {
            Assert.DoesNotThrow(()=>ToolCatalog.RequireSceneToken(null,"new"));
            Assert.DoesNotThrow(()=>ToolCatalog.RequireSceneToken("same","same"));
            Assert.Throws<ToolCatalog.SceneTokenMismatchException>(()=>ToolCatalog.RequireSceneToken("old","new"));
            var go=UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
            try
            {
                go.transform.localScale=new UnityEngine.Vector3(20,1,1);
                var bounds=new UnityEngine.Bounds(go.transform.position,UnityEngine.Vector3.one);
                Assert.IsTrue(ToolCatalog.OverlapsBounds(go,bounds,"renderer"));
                Assert.IsFalse(ToolCatalog.OverlapsBounds(go,bounds,"renderer",5));
            }
            finally{UnityEngine.Object.DestroyImmediate(go);}
            Assert.IsTrue(ToolCatalog.HasToolArgument("component","target_path"));
            Assert.IsTrue(ToolCatalog.HasToolArgument("gameobject","target_paths"));
            Assert.IsTrue(ToolCatalog.HasToolArgument("integrations","expected_scene_token"));
        }

        [Test]
        public void BatchDryRunRejectsUnknownArgumentsWithoutCreating()
        {
            var result=WorkflowOps.Batch(new JObject{["validate_only"]=true,["calls"]=new JArray(
                new JObject{["tool"]="gameobject",["arguments"]=new JObject{["action"]="create",["name"]="DryRunOnly"}},
                new JObject{["tool"]="gameobject",["arguments"]=new JObject{["action"]="create",["typo"]=true}})});
            Assert.IsFalse(result.Value<bool>("ok"));Assert.AreEqual(1,result.Value<int>("validated"));Assert.AreEqual(1,((JArray)result["errors"]).Count);
        }

        [Test]
        public void BulkTextUsesScalarScaleAndDenseMeshPlansAreBounded()
        {
            var text=WorkflowOps.Author(new JObject{["action"]="validate",["items"]=new JArray(new JObject{["kind"]="text",["scale"]=.25,["text"]="QA"})});
            Assert.IsTrue(text.Value<bool>("ok"),text.ToString());
            var tooDense=WorkflowOps.Author(new JObject{["action"]="validate",["on_error"]="continue",["items"]=new JArray(new JObject{
                ["kind"]="probuilder",["shape"]="hemisphere",["segments"]=64,["rings"]=32,["faces"]="both",
                ["pattern"]=new JObject{["type"]="linear",["count"]=64,["start"]=new JArray(0,0,0),["step"]=new JArray(1,0,0)}
            })});
            Assert.IsFalse(tooDense.Value<bool>("ok"));Assert.AreEqual(0,tooDense.Value<int>("created"));
            Assert.That(tooDense.Value<string>("note"),Does.Contain("mesh work limit"));
            Assert.Less(ProBuilderOps.EstimateCreationWork(new JObject{["shape"]="cube"})*256,500000);
        }

        [Test]
        public void StandardMaterialMapsClearAndResyncKeywords()
        {
            var shader=UnityEngine.Shader.Find("Standard");Assert.IsNotNull(shader);
            var material=new UnityEngine.Material(shader);var texture=new UnityEngine.Texture2D(2,2);
            try
            {
                material.SetTexture("_BumpMap",texture);material.SetTexture("_MetallicGlossMap",texture);
                EditorOps.SyncStandard(material);
                Assert.IsTrue(material.IsKeywordEnabled("_NORMALMAP"));Assert.IsTrue(material.IsKeywordEnabled("_METALLICGLOSSMAP"));
                EditorOps.ApplyMaterialProperty(material,"_BumpMap",new JObject{["value"]=""});
                EditorOps.ApplyMaterialProperty(material,"_MetallicGlossMap",new JObject{["value"]=JValue.CreateNull()});
                EditorOps.SyncStandard(material);
                Assert.IsNull(material.GetTexture("_BumpMap"));Assert.IsNull(material.GetTexture("_MetallicGlossMap"));
                Assert.IsFalse(material.IsKeywordEnabled("_NORMALMAP"));Assert.IsFalse(material.IsKeywordEnabled("_METALLICGLOSSMAP"));
                EditorOps.ApplyMaterialProperty(material,"_MainTex",new JObject{["tiling"]=new JArray(3,3),["offset"]=new JArray(.25,.5)});
                Assert.AreEqual(new UnityEngine.Vector2(3,3),material.GetTextureScale("_MainTex"));
                Assert.AreEqual(new UnityEngine.Vector2(.25f,.5f),material.GetTextureOffset("_MainTex"));
                material.SetTexture("_BumpMap",texture);
                EditorOps.ApplyMaterialProperty(material,"_BumpMap",new JObject{["value"]="null"});
                Assert.IsNull(material.GetTexture("_BumpMap"));
                material.globalIlluminationFlags=UnityEngine.MaterialGlobalIlluminationFlags.EmissiveIsBlack;
                material.SetColor("_EmissionColor",new UnityEngine.Color(4,1,0));
                EditorOps.SyncStandard(material);
                Assert.IsTrue(material.IsKeywordEnabled("_EMISSION"));
                Assert.AreEqual(UnityEngine.MaterialGlobalIlluminationFlags.None,material.globalIlluminationFlags);
                material.SetColor("_EmissionColor",UnityEngine.Color.black);EditorOps.SyncStandard(material);
                Assert.IsFalse(material.IsKeywordEnabled("_EMISSION"));
                material.globalIlluminationFlags=UnityEngine.MaterialGlobalIlluminationFlags.BakedEmissive|UnityEngine.MaterialGlobalIlluminationFlags.EmissiveIsBlack;
                material.SetColor("_EmissionColor",UnityEngine.Color.white);
                EditorOps.SyncStandard(material);
                Assert.IsTrue(material.IsKeywordEnabled("_EMISSION"));
                Assert.IsTrue((material.globalIlluminationFlags&UnityEngine.MaterialGlobalIlluminationFlags.BakedEmissive)!=0);
                material.SetFloat("_Mode",3);EditorOps.SyncStandard(material,true);
                Assert.IsTrue(material.IsKeywordEnabled("_ALPHAPREMULTIPLY_ON"));Assert.AreEqual(3000,material.renderQueue);Assert.AreEqual(0,material.GetInt("_ZWrite"));
                material.SetFloat("_Mode",0);EditorOps.SyncStandard(material,true);
                Assert.IsFalse(material.IsKeywordEnabled("_ALPHAPREMULTIPLY_ON"));Assert.AreEqual(1,material.GetInt("_ZWrite"));
            }
            finally{UnityEngine.Object.DestroyImmediate(material);UnityEngine.Object.DestroyImmediate(texture);}
        }

        [Test]
        public void StaticFlagsPreserveUnrelatedBitsAndRejectConflict()
        {
            var original=UnityEditor.StaticEditorFlags.OccluderStatic|UnityEditor.StaticEditorFlags.ReflectionProbeStatic;
            var merged=ToolCatalog.MergeStaticFlags(original,UnityEditor.StaticEditorFlags.ContributeGI,UnityEditor.StaticEditorFlags.ReflectionProbeStatic);
            Assert.AreEqual(UnityEditor.StaticEditorFlags.OccluderStatic|UnityEditor.StaticEditorFlags.ContributeGI,merged);
            Assert.Throws<ArgumentException>(()=>ToolCatalog.MergeStaticFlags(original,UnityEditor.StaticEditorFlags.ContributeGI,UnityEditor.StaticEditorFlags.ContributeGI));
        }

        [Test]
        public void PatternRotationsAndPackedReferencesPreserveIndices()
        {
            var pattern=WorkflowOps.ExpandPattern(new JObject{["type"]="linear",["count"]=3,["start"]=new JArray(0,0,0),["step"]=new JArray(1,0,0),["rotation_start"]=new JArray(0,10,0),["rotation_step"]=new JArray(0,30,0)});
            Assert.AreEqual(70f,pattern[2]["rotation"][1].Value<float>());
            var packed=WorkflowOps.PackPatternReferences(new JObject{["root"]=1,["posts[0]"]=7,["posts[2]"]=9},new[]{"root","posts[0]","posts[1]","posts[2]"});
            Assert.AreEqual(1,packed.Value<int>("root"));Assert.AreEqual(3,((JArray)packed["posts"]).Count);
            Assert.AreEqual(JTokenType.Null,packed["posts"][1].Type);Assert.AreEqual(9,packed["posts"][2].Value<int>());
        }

        [Test]
        public void AuthoringEfficiencySchemaOptionsAreAdvertised()
        {
            var tools=ToolCatalog.Describe().OfType<JObject>().ToDictionary(t=>t.Value<string>("name"));
            foreach(var name in new[]{"gameobject","probuilder","material"})Assert.IsNotNull(tools[name]["inputSchema"]["properties"]["response_detail"]);
            Assert.IsTrue(tools["scene"]["inputSchema"]["properties"]["action"]["enum"].Values<string>().Contains("resolve"));
            Assert.IsTrue(tools["material"]["inputSchema"]["properties"]["action"]["enum"].Values<string>().Contains("set_mode"));
        }

        [Test]
        public void ScriptExpiryIsBoundedAndNeverRequiresSourceChanges()
        {
            var now=new DateTime(2026,12,6,0,0,0,DateTimeKind.Utc);
            Assert.IsFalse(ScriptImports.Expired(now.AddSeconds(-29).ToString("o"),now,30));
            Assert.IsTrue(ScriptImports.Expired(now.AddSeconds(-30).ToString("o"),now,30));
            Assert.IsTrue(ScriptImports.Expired("invalid",now,30));
            Assert.IsFalse(ScriptImports.Expired(now.AddSeconds(-59).ToString("o"),now,60));
            Assert.IsTrue(ScriptImports.Expired(now.AddSeconds(-60).ToString("o"),now,60));
        }

        [Test]
        public void TerrainGenerationIsDeterministicAndPlateauIsFlat()
        {
            var settings=new JObject{["preset"]="summit",["seed"]=42,["plateau_radius"]=20,["plateau_blend"]=10,["plateau_height"]=.7,["erosion_iterations"]=2};
            var size=new UnityEngine.Vector3(200,100,200);
            var a=AuthoringOps.GenerateHeights(65,size,settings);
            var b=AuthoringOps.GenerateHeights(65,size,settings);
            Assert.AreEqual(.7f,a[32,32],.0001f);
            Assert.AreEqual(.7f,a[33,32],.0001f);
            for(int z=0;z<65;z++)for(int x=0;x<65;x++){Assert.AreEqual(a[z,x],b[z,x]);Assert.That(a[z,x],Is.InRange(0f,1f));}
            settings["seed"]=43;var c=AuthoringOps.GenerateHeights(65,size,settings);
            Assert.IsTrue(a.Cast<float>().Zip(c.Cast<float>(),(x,y)=>Math.Abs(x-y)).Any(d=>d>.001f));
        }

        [Test]
        public void TerrainResamplingAndBandsRespectAxesAndBounds()
        {
            var source=new float[,]{{0f,.25f},{.75f,1f}};
            var map=AuthoringOps.ResampleHeights(source,5);
            Assert.AreEqual(.25f,map[0,4]);Assert.AreEqual(.75f,map[4,0]);Assert.AreEqual(.5f,map[2,2],.00001f);
            Assert.AreEqual(1f,AuthoringOps.HeightBand(0,0,1,.1f,1));
            Assert.AreEqual(1f,AuthoringOps.HeightBand(1,0,1,.1f,1));
            Assert.AreEqual(0f,AuthoringOps.HeightBand(10,40,90,5,90));
            Assert.AreEqual(1f,AuthoringOps.HeightBand(50,40,90,5,90));
        }

        [Test]
        public void LightingDescriptionPointsToEnvironmentBake()
        {
            var lighting = ToolCatalog.Describe().OfType<JObject>().Single(t => t.Value<string>("name") == "lighting");
            StringAssert.Contains("environment.start_bake", lighting.Value<string>("description"));
        }
    }
}
