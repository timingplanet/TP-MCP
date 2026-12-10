using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace TimingPlanet.ProjectBridge.Tests
{
    // Run these native round-trip tests in a disposable, saved project.
    public class AssetWorkflowTests
    {
        [Test]
        public void PrefabColliderAuditDistinguishesMeshAndEmptyObjects()
        {
            string folder="Assets/TPMCP_Test_"+Guid.NewGuid().ToString("N");
            Assert.IsFalse(string.IsNullOrEmpty(AssetDatabase.CreateFolder("Assets",folder.Substring(7))));
            var scene=EditorSceneManager.NewPreviewScene();
            try
            {
                var root=new GameObject("Root");SceneManager.MoveGameObjectToScene(root,scene);
                var cube=GameObject.CreatePrimitive(PrimitiveType.Cube);SceneManager.MoveGameObjectToScene(cube,scene);
                cube.transform.SetParent(root.transform,false);Object.DestroyImmediate(cube.GetComponent<Collider>());
                var copied=Object.Instantiate(cube.GetComponent<MeshFilter>().sharedMesh);AssetDatabase.CreateAsset(copied,folder+"/Mesh.asset");cube.GetComponent<MeshFilter>().sharedMesh=copied;
                var saved=PrefabUtility.SaveAsPrefabAsset(root,folder+"/Audit.prefab",out bool ok);
                Assert.IsTrue(ok);Assert.IsNotNull(saved);
                Assert.AreEqual("missing_mesh_filter",PrefabWorkflow.ColliderSkip(saved,saved,out _));
                Assert.IsNull(PrefabWorkflow.ColliderSkip(saved,saved.transform.GetChild(0).gameObject,out var mesh));
                Assert.IsNotNull(mesh);
                var audit=new JObject();PrefabWorkflow.PopulateColliderAudit(audit,new[]{new JObject{["object_path"]=".",["skip_reason"]=new JValue(PrefabWorkflow.ColliderSkip(saved,saved,out _))},new JObject{["object_path"]="Cube",["skip_reason"]=new JValue(PrefabWorkflow.ColliderSkip(saved,saved.transform.GetChild(0).gameObject,out _))}},new JObject{["include_skipped"]=true});
                Assert.AreEqual(1,audit.Value<int>("candidate_count"));Assert.AreEqual(JTokenType.Null,audit["candidates"][0]["skip_reason"].Type);Assert.AreEqual(1,audit["skipped_counts"].Value<int>("missing_mesh_filter"));
                var loaded=PrefabUtility.LoadPrefabContents(folder+"/Audit.prefab");
                try{Assert.IsNull(PrefabWorkflow.ColliderSkip(loaded,loaded.transform.GetChild(0).gameObject,out var loadedMesh));Assert.AreSame(mesh,loadedMesh);}
                finally{PrefabUtility.UnloadPrefabContents(loaded);}
            }
            finally{EditorSceneManager.ClosePreviewScene(scene);AssetDatabase.DeleteAsset(folder);}
        }
        [Test]
        public void ProBuilderAuthoredGeometryCanBeReadWithoutPersistentRenderMesh()
        {
            var generator=VrchatTools.FindType("UnityEngine.ProBuilder.ShapeGenerator");var pivot=VrchatTools.FindType("UnityEngine.ProBuilder.PivotLocation");if(generator==null||pivot==null)Assert.Ignore("Optional ProBuilder unavailable");
            var method=generator.GetMethod("GenerateCube",new[]{pivot,typeof(Vector3)});if(method==null)Assert.Ignore("Installed public ProBuilder cube API unavailable");
            string folder="Assets/TPMCP_Test_"+Guid.NewGuid().ToString("N");Assert.IsFalse(string.IsNullOrEmpty(AssetDatabase.CreateFolder("Assets",folder.Substring(7))));var scene=EditorSceneManager.NewPreviewScene();GameObject go=null;
            try{
                var pb=method.Invoke(null,new object[]{Enum.Parse(pivot,"Center"),new Vector3(1,2,3)}) as Component;Assert.IsNotNull(pb);go=pb.gameObject;SceneManager.MoveGameObjectToScene(go,scene);go.name="ProBuilderFixture";foreach(var c in go.GetComponents<Collider>())Object.DestroyImmediate(c);
                var expected=ProBuilderOps.ReadCollisionGeometry(go);Assert.IsNotNull(expected);Assert.AreEqual(12,expected.Triangles.Length/3);
                var saved=PrefabUtility.SaveAsPrefabAsset(go,folder+"/Fixture.prefab",out bool ok);Assert.IsTrue(ok);Assert.IsNotNull(saved);
                var actual=ProBuilderOps.ReadCollisionGeometry(saved);Assert.IsNotNull(actual);Assert.AreEqual(expected.Fingerprint,actual.Fingerprint);
                Assert.IsNull(PrefabWorkflow.ColliderSkip(saved,saved,out _));
                var mesh=new Mesh();try{mesh.vertices=actual.Vertices;mesh.triangles=actual.Triangles;Assert.IsTrue(actual.Matches(mesh));}finally{Object.DestroyImmediate(mesh);}
            }finally{if(go!=null&&go.scene!=scene)Object.DestroyImmediate(go);EditorSceneManager.ClosePreviewScene(scene);AssetDatabase.DeleteAsset(folder);}
        }
        [Test]
        public void DrawCoverageDistinguishesZeroCountersFromMissingCounters()
        {
            var row=RuntimeBenchmark.DrawCoverage(new[]{0.0,0.0,100.0},3,90,89.9,0);
            Assert.AreEqual(1,row.Value<int>("positive_draw_samples"));Assert.AreEqual(2,row.Value<int>("zero_draw_samples"));
            Assert.AreEqual("mixed_positive_and_zero_draw_samples",row.Value<string>("rendering_evidence"));
            Assert.IsTrue(row.Value<bool>("near_configured_target_fps"));
            Assert.AreEqual("unavailable",RuntimeBenchmark.DrawCoverage(Array.Empty<double>(),3,90,89.9,0).Value<string>("rendering_evidence"));
        }
        [Test]
        public void AmbientTemplateUsesLocalPlayerAndNoNetworkSync()
        {
            var source=UdonTemplates.Source("ambient_zones","TestAmbient");
            StringAssert.Contains("class TestAmbient",source);StringAssert.Contains("BehaviourSyncMode.None",source);
            StringAssert.Contains("Networking.LocalPlayer.GetPosition()",source);
            StringAssert.Contains("InverseTransformPoint",source);StringAssert.DoesNotContain("RequestSerialization",source);
        }
        [Test]
        public void PrefabWithoutLodCanBeInspected()
        {
            string folder="Assets/TPMCP_Test_"+Guid.NewGuid().ToString("N");
            Assert.IsFalse(string.IsNullOrEmpty(AssetDatabase.CreateFolder("Assets",folder.Substring(7))));
            var scene=EditorSceneManager.NewPreviewScene();
            try
            {
                var root=new GameObject("Root");SceneManager.MoveGameObjectToScene(root,scene);
                var saved=PrefabUtility.SaveAsPrefabAsset(root,folder+"/NoLod.prefab",out bool ok);
                Assert.IsTrue(ok);Assert.IsNotNull(saved);
                Assert.AreEqual(JTokenType.Null,PrefabWorkflow.Row(saved,saved)["lod_group"].Type);
            }
            finally{EditorSceneManager.ClosePreviewScene(scene);AssetDatabase.DeleteAsset(folder);}
        }
        [Test]
        public void CurrentFormatTexturePayloadCountsKnownMipLayout()
        {
            var texture=new Texture2D(16,16,TextureFormat.RGBA32,false);
            try{Assert.AreEqual(1024L,PerformanceInventory.TexturePayload(texture));}
            finally{Object.DestroyImmediate(texture);}
            Assert.IsNull(PerformanceInventory.TexturePayload(null));
        }
        [Test]
        public void EmptyRuntimeTimingReportMarksCounterUnavailable()
        {
            var row=RuntimeBenchmark.Stats(Array.Empty<double>());
            Assert.AreEqual(0,row.Value<int>("samples"));Assert.IsFalse(row.Value<bool>("available"));Assert.IsNull(row["p95"]);
        }
        [Test]
        public void PrefabSaveRetainsExistingLocalIdsAndObservedReferences()
        {
            string folder="Assets/TPMCP_Test_"+Guid.NewGuid().ToString("N");
            Assert.IsFalse(string.IsNullOrEmpty(AssetDatabase.CreateFolder("Assets",folder.Substring(7))));
            var scene=EditorSceneManager.NewPreviewScene();GameObject contents=null;
            try
            {
                var root=new GameObject("Root");SceneManager.MoveGameObjectToScene(root,scene);
                var child=new GameObject("Child");SceneManager.MoveGameObjectToScene(child,scene);child.transform.SetParent(root.transform,false);
                var render=child.AddComponent<MeshRenderer>();
                var group=root.AddComponent<LODGroup>();group.SetLODs(new[]{new LOD(.5f,new Renderer[]{render})});
                string path=folder+"/Fixture.prefab";
                var saved=PrefabUtility.SaveAsPrefabAsset(root,path,out bool ok);Assert.IsTrue(ok);Assert.IsNotNull(saved);
                PrefabWorkflow.CheckNames(saved);
                var before=PrefabWorkflow.FileIds(saved);
                var references=PrefabWorkflow.ReferenceSnapshot(saved);
                contents=PrefabUtility.LoadPrefabContents(path);
                Assert.IsTrue(PrefabWorkflow.SameReferences(references,PrefabWorkflow.ReferenceSnapshot(contents)));
                contents.transform.GetChild(0).localPosition=new Vector3(1,2,3);
                var after=PrefabUtility.SaveAsPrefabAsset(contents,path,out ok);Assert.IsTrue(ok);Assert.IsNotNull(after);
                Assert.IsTrue(DeveloperWorkflowPolicy.PreservesIdentities(before,PrefabWorkflow.FileIds(after)));
                Assert.IsTrue(PrefabWorkflow.SameReferences(references,PrefabWorkflow.ReferenceSnapshot(after)));
                Assert.AreEqual(new Vector3(1,2,3),after.transform.GetChild(0).localPosition);
            }
            finally
            {
                if(contents!=null)PrefabUtility.UnloadPrefabContents(contents);
                EditorSceneManager.ClosePreviewScene(scene);AssetDatabase.DeleteAsset(folder);
            }
        }
        [Test]
        public void LodsRejectDuplicateAndOutOfOrderRenderersBeforeCreation()
        {
            var scene=EditorSceneManager.NewPreviewScene();
            try
            {
                var root=new GameObject("Root");SceneManager.MoveGameObjectToScene(root,scene);
                var child=new GameObject("Child");SceneManager.MoveGameObjectToScene(child,scene);child.transform.SetParent(root.transform,false);
                var renderer=child.AddComponent<MeshRenderer>();
                JObject Level(float height)=>new JObject{["transition_height"]=height,["renderers"]=new JArray(renderer.GetInstanceID())};
                var args=new JObject{["levels"]=new JArray(Level(.5f),Level(.25f))};
                Assert.Throws<ArgumentException>(()=>LodWorkflow.Configure(root,args,t=>renderer,false));Assert.IsNull(root.GetComponent<LODGroup>());
                args["levels"]=new JArray(Level(.5f));
                var lod=LodWorkflow.Configure(root,args,t=>renderer,false);
                Assert.AreEqual(.5f,lod.GetLODs().Single().screenRelativeTransitionHeight);
                Assert.AreSame(renderer,lod.GetLODs().Single().renderers.Single());
            }
            finally{EditorSceneManager.ClosePreviewScene(scene);}
        }
        [Test]
        public void ScenarioMapsInteractionAndEventWithoutNestedDispatch()
        {
            var interact=new JObject{["action"]="interact",["arguments"]=new JObject{["id"]=1}};
            Assert.AreEqual("udon_behaviour",ScenarioOps.StepTool("interact"));
            Assert.AreEqual("interact",ScenarioOps.RuntimeArgs(interact).Value<string>("action"));
            ScenarioOps.ValidateStep(interact);
            var evt=new JObject{["action"]="udon_event",["arguments"]=new JObject{["id"]=1,["event"]="Toggle"}};
            Assert.AreEqual("send_event",ScenarioOps.RuntimeArgs(evt).Value<string>("action"));
            Assert.IsTrue(ScenarioOps.RuntimeArgs(evt).Value<bool>("verify_export"));
            ScenarioOps.ValidateStep(evt);
            ((JObject)interact["arguments"])["event"]="Toggle";
            Assert.Throws<ArgumentException>(()=>ScenarioOps.ValidateStep(interact));
        }
        [Test]
        public void TeleportInheritsConfirmationButRejectsExplicitFalse()
        {
            var args=new JObject{["position"]=new JArray(1,2,3)};
            var step=new JObject{["action"]="teleport_local_player",["arguments"]=args};
            Assert.IsTrue(ScenarioOps.RuntimeArgs(step).Value<bool>("confirm"));
            Assert.IsNull(args["confirm"]);
            ScenarioOps.ValidateStep(step);
            args["confirm"]=true;ScenarioOps.ValidateStep(step);
            args["confirm"]=false;Assert.Throws<ArgumentException>(()=>ScenarioOps.ValidateStep(step));
            args["confirm"]="true";Assert.Throws<ArgumentException>(()=>ScenarioOps.ValidateStep(step));
        }
        [Test]
        public void AssetReviewTokenBindsExactDestination()
        {
            Assert.AreNotEqual(AssetWorkflow.PlanToken("move","Assets/A.mat","Assets/B.mat","g","rev"),AssetWorkflow.PlanToken("move","Assets/A.mat","Assets/C.mat","g","rev"));
        }
    }
}
