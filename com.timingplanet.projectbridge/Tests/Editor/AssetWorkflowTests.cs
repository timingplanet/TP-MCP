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
        public void AssetReviewTokenBindsExactDestination()
        {
            Assert.AreNotEqual(AssetWorkflow.PlanToken("move","Assets/A.mat","Assets/B.mat","g","rev"),AssetWorkflow.PlanToken("move","Assets/A.mat","Assets/C.mat","g","rev"));
        }
    }
}
