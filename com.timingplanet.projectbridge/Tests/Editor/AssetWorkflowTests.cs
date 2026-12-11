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
        public void VolumeOutputEvidenceRequiresPersistentIdentifiedTextures()
        {
            var tex=new JObject{["persistent"]=true,["identity_observed"]=true,["width"]=5,["height"]=5,["path"]="Assets/Fixture.asset"};
            var atlas=new JObject{["atlas_base"]=tex.DeepClone(),["atlas"]=tex.DeepClone()};
            Assert.IsTrue(OptionalLightingOps.VolumeOutputsReady(atlas,false,1));
            atlas["atlas"]["identity_observed"]=false;
            Assert.IsFalse(OptionalLightingOps.VolumeOutputsReady(atlas,false,1));
            var shadow=new JObject{["target_textures"]=new JObject{["1"]=tex.DeepClone()}};
            Assert.IsTrue(OptionalLightingOps.VolumeOutputsReady(shadow,true,1));
            Assert.IsFalse(OptionalLightingOps.VolumeOutputsReady(shadow,true,2));
            shadow["target_textures"]["1"]["persistent"]=false;
            Assert.IsFalse(OptionalLightingOps.VolumeOutputsReady(shadow,true,1));
        }
        [Test]
        public void InstalledLightVolumesOutputApisResolveWithoutInvocation()
        {
            var package=UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().FirstOrDefault(p=>p.name=="red.sim.lightvolumes");
            if(package==null||package.version!="3.0.1")Assert.Ignore("Requires Light Volumes 3.0.1");
            foreach(bool shadows in new[]{false,true})
            {
                var method=OptionalLightingOps.VolumeMethod(shadows);
                Assert.IsNotNull(method,shadows?"Shadow API":"Atlas API");
                Assert.IsTrue(method.IsPublic&&method.IsStatic);
                Assert.AreEqual(typeof(void),method.ReturnType);
                Assert.AreEqual(1,method.GetParameters().Length);
                Assert.AreEqual(shadows?"BakeShadowMaps":"GenerateAtlas",method.Name);
            }
        }
        [Test]
        public void InstalledUdonSdkSelectsNonGenericProgramVariableGetter()
        {
            var type=VrchatTools.FindType("VRC.Udon.UdonBehaviour");
            if(type==null)Assert.Ignore("Worlds SDK unavailable");
            var getter=DeveloperWorkflowPolicy.UdonVariableGetter(type);
            Assert.IsNotNull(getter);Assert.IsFalse(getter.IsGenericMethod);Assert.AreEqual(typeof(object),getter.ReturnType);
            Assert.AreEqual(typeof(string),getter.GetParameters()[0].ParameterType);
        }
        [Test]
        public void ButtonLabelLayoutResetsDepthUnderTranslatedRotatedCanvas()
        {
            var scene=EditorSceneManager.NewPreviewScene();
            try
            {
                var canvas=new GameObject("Canvas",typeof(RectTransform));SceneManager.MoveGameObjectToScene(canvas,scene);
                canvas.transform.position=new Vector3(260,80,265);canvas.transform.rotation=Quaternion.Euler(14,37,12);canvas.transform.localScale=Vector3.one*.007f;
                var button=new GameObject("Button",typeof(RectTransform));SceneManager.MoveGameObjectToScene(button,scene);button.transform.SetParent(canvas.transform,false);
                ((RectTransform)button.transform).sizeDelta=new Vector2(290,72);
                var label=new GameObject("Label",typeof(RectTransform));SceneManager.MoveGameObjectToScene(label,scene);label.transform.SetParent(button.transform,true);
                var rect=(RectTransform)label.transform;WorkflowOps.LayoutButtonLabel(rect);
                Assert.That(rect.anchoredPosition3D.magnitude,Is.LessThan(.001f));
                Assert.That(rect.localPosition.z,Is.EqualTo(0f).Within(.001f));
                Assert.AreEqual(new Vector2(8,4),rect.offsetMin);Assert.AreEqual(new Vector2(-8,-4),rect.offsetMax);
                Assert.That(Quaternion.Angle(rect.localRotation,Quaternion.identity),Is.LessThan(.001f));Assert.AreEqual(Vector3.one,rect.localScale);
            }
            finally{EditorSceneManager.ClosePreviewScene(scene);}
        }
        [Test]
        public void PersistentListenerInspectionDistinguishesBoolArguments()
        {
            var buttonType=VrchatTools.FindType("UnityEngine.UI.Button");if(buttonType==null)Assert.Ignore("Unity UI unavailable");
            var scene=EditorSceneManager.NewPreviewScene();
            try
            {
                var go=new GameObject("Button",typeof(RectTransform));SceneManager.MoveGameObjectToScene(go,scene);var button=go.AddComponent(buttonType);
                var target=new GameObject("Target");SceneManager.MoveGameObjectToScene(target,scene);
                var click=(UnityEngine.Events.UnityEventBase)buttonType.GetProperty("onClick").GetValue(button,null);
                UnityEditor.Events.UnityEventTools.AddBoolPersistentListener(click,target.SetActive,false);
                UnityEditor.Events.UnityEventTools.AddBoolPersistentListener(click,target.SetActive,true);
                var calls=new SerializedObject(button).FindProperty("m_OnClick.m_PersistentCalls.m_Calls");
                Assert.AreEqual(2,calls.arraySize);
                var first=WorkflowOps.PersistentListener(calls.GetArrayElementAtIndex(0));var second=WorkflowOps.PersistentListener(calls.GetArrayElementAtIndex(1));
                Assert.AreEqual("Bool",first.Value<string>("mode"));Assert.AreEqual(JTokenType.Boolean,first["argument"].Type);
                Assert.IsFalse(first.Value<bool>("argument"));Assert.IsTrue(second.Value<bool>("argument"));Assert.IsTrue(first.Value<bool>("argument_observed"));
                Assert.AreEqual(target.GetInstanceID(),first.Value<int>("target_id"));
            }
            finally{EditorSceneManager.ClosePreviewScene(scene);}
        }
        [Test]
        public void ColliderAuditSkipsGeneratedTextGeometry()
        {
            var scene=EditorSceneManager.NewPreviewScene();
            try
            {
                var go=new GameObject("Sign",typeof(TextMesh));SceneManager.MoveGameObjectToScene(go,scene);
                Assert.AreEqual("generated_text_mesh",ToolCatalog.ColliderSkip(go,0,out _,out _));
                Assert.AreEqual("generated_text_mesh",PrefabWorkflow.ColliderSkip(go,go,out _));
            }
            finally{EditorSceneManager.ClosePreviewScene(scene);}
        }
        [Test]
        public void ClipBindingAuditReportsMissingAndAmbiguousHierarchyTargets()
        {
            var scene=EditorSceneManager.NewPreviewScene();var clip=new AnimationClip();
            try
            {
                var root=new GameObject("Root");SceneManager.MoveGameObjectToScene(root,scene);
                foreach(string name in new[]{"Good","Duplicate","Duplicate"})
                {
                    var child=new GameObject(name);SceneManager.MoveGameObjectToScene(child,scene);child.transform.SetParent(root.transform,false);
                }
                foreach(string path in new[]{"Good","Missing","Duplicate"})
                    AnimationUtility.SetEditorCurve(clip,EditorCurveBinding.FloatCurve(path,typeof(GameObject),"m_IsActive"),AnimationCurve.Constant(0,1,1));
                var row=ClipOps.AuditBindings(clip,root,0,20);
                Assert.AreEqual(3,row.Value<int>("binding_count"));Assert.AreEqual(2,row.Value<int>("unresolved_count"));
                var bindings=((JArray)row["bindings"]).OfType<JObject>().ToDictionary(x=>x.Value<string>("relative_path"),x=>x.Value<string>("status"));
                Assert.AreEqual("resolved_target",bindings["Good"]);Assert.AreEqual("missing_path",bindings["Missing"]);Assert.AreEqual("ambiguous_path",bindings["Duplicate"]);
            }
            finally{Object.DestroyImmediate(clip);EditorSceneManager.ClosePreviewScene(scene);}
        }
        [TestCase(true)]
        [TestCase(false)]
        public void InstalledExpressionRevisionDetectsUnsavedNativeEdits(bool menu)
        {
            var type=VrchatTools.FindType(menu?"VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu":"VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionParameters");
            if(type==null)Assert.Ignore("Avatars SDK not installed");
            string path="Assets/TPMCP_ExpressionRevision_"+Guid.NewGuid().ToString("N")+".asset";
            var asset=ScriptableObject.CreateInstance(type);
            try
            {
                AssetDatabase.CreateAsset(asset,path);
                var so=new SerializedObject(asset);var entries=so.FindProperty(menu?"controls":"parameters");
                entries.arraySize=0;so.ApplyModifiedPropertiesWithoutUndo();AssetDatabase.SaveAssetIfDirty(asset);
                string before=VrcCreation.ExpressionRevision(asset);Assert.AreEqual(before,VrcCreation.ExpressionRevision(asset));
                if(menu){so.Update();entries=so.FindProperty("controls");entries.InsertArrayElementAtIndex(0);entries.GetArrayElementAtIndex(0).FindPropertyRelative("name").stringValue="Unsaved";so.ApplyModifiedPropertiesWithoutUndo();}
                else{VrcCreation.AppendFreshParameter(asset,0);EditorUtility.SetDirty(asset);}
                string after=VrcCreation.ExpressionRevision(asset);Assert.AreNotEqual(before,after);
                Assert.Throws<InvalidOperationException>(()=>VrcCreation.RequireExpressionRevision(asset,before));
                VrcCreation.RequireExpressionRevision(asset,after);
                so.Update();Assert.AreEqual(1,so.FindProperty(menu?"controls":"parameters").arraySize);
            }
            finally{AssetDatabase.DeleteAsset(path);if(asset!=null)Object.DestroyImmediate(asset);}
        }
        [TestCase("Bool",1f)]
        [TestCase("Int",2f)]
        [TestCase("Float",.5f)]
        public void InstalledStockExpressionDefaultCanBeUpdated(string kind,float value)
        {
            var type=VrchatTools.FindType("VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionParameters");
            if(type==null)Assert.Ignore("Avatars SDK not installed");
            var asset=ScriptableObject.CreateInstance(type);
            try
            {
                var so=new SerializedObject(asset);so.FindProperty("parameters").arraySize=0;so.ApplyModifiedPropertiesWithoutUndo();
                VrcCreation.AppendFreshParameter(asset,0);so.Update();var item=so.FindProperty("parameters").GetArrayElementAtIndex(0);
                var valueType=item.FindPropertyRelative("valueType");valueType.enumValueIndex=Array.IndexOf(valueType.enumNames,kind);
                item.FindPropertyRelative("defaultValue").floatValue=0;item.FindPropertyRelative("saved").boolValue=false;item.FindPropertyRelative("networkSynced").boolValue=false;so.ApplyModifiedPropertiesWithoutUndo();so.Update();
                item=so.FindProperty("parameters").GetArrayElementAtIndex(0);var before=VrcCreation.ParameterRows(asset);
                VrcCreation.SetParameterDefault(asset,item,kind,value,false);so.ApplyModifiedPropertiesWithoutUndo();so.Update();
                item=so.FindProperty("parameters").GetArrayElementAtIndex(0);Assert.AreEqual(value,item.FindPropertyRelative("defaultValue").floatValue);
                Assert.IsFalse(item.FindPropertyRelative("saved").boolValue);Assert.IsTrue(JToken.DeepEquals(before,VrcCreation.ParameterRows(asset)));
            }
            finally{Object.DestroyImmediate(asset);}
        }
        [Test]
        public void InstalledMenuControlRetainsValueOnOmittedUpdate()
        {
            var type=VrchatTools.FindType("VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu");
            if(type==null)Assert.Ignore("Avatars SDK not installed");
            var asset=ScriptableObject.CreateInstance(type);
            try
            {
                var so=new SerializedObject(asset);var entries=so.FindProperty("controls");entries.arraySize=1;
                var item=entries.GetArrayElementAtIndex(0);var controlType=item.FindPropertyRelative("type");controlType.enumValueIndex=Array.IndexOf(controlType.enumNames,"Button");
                VrcCreation.SetControlValue(item,true,"Button","Button",new JValue(2));so.ApplyModifiedPropertiesWithoutUndo();so.Update();
                item=so.FindProperty("controls").GetArrayElementAtIndex(0);VrcCreation.SetControlValue(item,false,"Button","Button",null);so.ApplyModifiedPropertiesWithoutUndo();so.Update();
                Assert.AreEqual(2f,so.FindProperty("controls").GetArrayElementAtIndex(0).FindPropertyRelative("value").floatValue);
            }
            finally{Object.DestroyImmediate(asset);}
        }
        [Test]
        public void InstalledAvatarSdkFreshParameterDoesNotClonePreviousEntry()
        {
            var type=VrchatTools.FindType("VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionParameters");
            if(type==null)Assert.Ignore("Avatars SDK not installed; run in avatar project");
            var asset=ScriptableObject.CreateInstance(type);
            try
            {
                var so=new SerializedObject(asset);var array=so.FindProperty("parameters");
                Assert.IsNotNull(array);array.arraySize=0;so.ApplyModifiedPropertiesWithoutUndo();
                VrcCreation.AppendFreshParameter(asset,0);so.Update();array=so.FindProperty("parameters");
                var item=array.GetArrayElementAtIndex(0);item.FindPropertyRelative("name").stringValue="TPMCP_QA_First";item.FindPropertyRelative("networkSynced").boolValue=false;so.ApplyModifiedPropertiesWithoutUndo();
                var before=VrcCreation.ParameterRows(asset);
                VrcCreation.AppendFreshParameter(asset,1);
                var after=VrcCreation.ParameterRows(asset);Assert.AreEqual(2,after.Count);
                Assert.IsTrue(JToken.DeepEquals(before[0],after[0]));
                Assert.AreNotEqual("TPMCP_QA_First",after[1].Value<string>("name"));
                var cost=VrcCreation.Budget(asset,8);
                Assert.IsNotNull(cost["sync_budget_source"]);
                if(cost.Value<string>("sync_budget_source")=="sdk_public_cost")Assert.GreaterOrEqual(cost.Value<int>("estimated_synced_bits"),0);
                else Assert.AreEqual(JTokenType.Null,cost["estimated_sync_budget_exceeded"].Type);
            }
            finally{Object.DestroyImmediate(asset);}
        }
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
                var mesh=new Mesh();mesh.vertices=actual.Vertices;mesh.triangles=actual.Triangles;Assert.IsTrue(actual.Matches(mesh));
                AssetDatabase.CreateAsset(mesh,folder+"/Collision.asset");
                var child=new GameObject("TPMCP_Collision_ProBuilderFixture");SceneManager.MoveGameObjectToScene(child,scene);child.transform.SetParent(go.transform,false);child.AddComponent<MeshCollider>().sharedMesh=mesh;
                saved=PrefabUtility.SaveAsPrefabAsset(go,folder+"/Fixture.prefab",out ok);Assert.IsTrue(ok);Assert.IsNotNull(saved);
                var paths=PrefabWorkflow.AuthoredProBuilderPaths(saved);Assert.IsTrue(paths.Contains("."));
                var before=PrefabWorkflow.ReferenceSnapshot(saved,paths);var ids=PrefabWorkflow.FileIds(saved);
                var loaded=PrefabUtility.LoadPrefabContents(folder+"/Fixture.prefab");
                try
                {
                    Assert.IsTrue(PrefabWorkflow.SameReferences(before,PrefabWorkflow.ReferenceSnapshot(loaded,paths)));
                    loaded.SetActive(false);loaded.transform.GetChild(0).localPosition=Vector3.right*.125f;
                    Assert.IsTrue(PrefabWorkflow.SameReferences(before,PrefabWorkflow.ReferenceSnapshot(loaded,paths)));
                    var after=PrefabUtility.SaveAsPrefabAsset(loaded,folder+"/Fixture.prefab",out ok);Assert.IsTrue(ok);Assert.IsNotNull(after);
                    Assert.IsTrue(DeveloperWorkflowPolicy.PreservesIdentities(ids,PrefabWorkflow.FileIds(after)));
                    Assert.IsTrue(PrefabWorkflow.SameReferences(before,PrefabWorkflow.ReferenceSnapshot(after,paths)));
                    Assert.AreSame(mesh,after.transform.GetChild(0).GetComponent<MeshCollider>().sharedMesh);
                    Assert.IsFalse(after.activeSelf);
                }
                finally{PrefabUtility.UnloadPrefabContents(loaded);}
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
