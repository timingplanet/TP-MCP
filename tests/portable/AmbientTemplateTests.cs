using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;
using TimingPlanet.ProjectBridge;

namespace TimingPlanet.ProjectBridge.Tests
{
    public class AmbientTemplateTests
    {
        private Type probe;
        [OneTimeSetUp]
        public void CompileGeneratedSourceAgainstSyntheticApi()
        {
            var syntax = new[]{CSharpSyntaxTree.ParseText(UdonTemplates.Source("ambient_zones","TestAmbient")),CSharpSyntaxTree.ParseText(Stubs),CSharpSyntaxTree.ParseText(Harness)};
            var refs=((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")).Split(Path.PathSeparator).Select(p=>MetadataReference.CreateFromFile(p));
            var compilation=CSharpCompilation.Create("AmbientSynthetic_"+Guid.NewGuid().ToString("N"),syntax,refs,new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            using var output=new MemoryStream();
            var result=compilation.Emit(output);
            Assert.IsTrue(result.Success,string.Join("\n",result.Diagnostics.Where(d=>d.Severity==DiagnosticSeverity.Error)));
            probe=Assembly.Load(output.ToArray()).GetType("Probe");
        }
        [TestCase("default")]
        [TestCase("interior")]
        [TestCase("priority")]
        [TestCase("tie")]
        [TestCase("edge")]
        [TestCase("sphere")]
        [TestCase("disabled_zone")]
        [TestCase("lifecycle")]
        [TestCase("duplicate_source")]
        public void GeneratedAmbientLogic(string name)
        {
            try{probe.GetMethod("Run").Invoke(null,new object[]{name});}
            catch(TargetInvocationException e){Assert.Fail(e.InnerException?.Message??e.Message);}
        }

        const string Stubs=@"
using System;
namespace UnityEngine {
 public class GameObject { public bool activeInHierarchy=true; }
 public class AudioClip {}
 public class AudioSource {
  public AudioClip clip=new AudioClip(); public bool enabled=true,playOnAwake,loop; public GameObject gameObject=new GameObject();
  public float volume; public int plays,stops;
  public void Play(){plays++;} public void Stop(){stops++;}
 }
 public struct Vector3 {
  public float x,y,z;
  public Vector3(float a,float b,float c){x=a;y=b;z=c;}
  public float magnitude=>(float)Math.Sqrt(x*x+y*y+z*z);
 }
 public class Transform {
  public GameObject gameObject=new GameObject(); public Vector3 position;
  public Vector3 InverseTransformPoint(Vector3 p)=>new Vector3(p.x-position.x,p.y-position.y,p.z-position.z);
 }
 public static class Mathf {
  public static float Clamp(float v,float lo,float hi)=>Math.Min(hi,Math.Max(lo,v));
  public static float Clamp01(float v)=>Clamp(v,0,1);
  public static float Max(float a,float b)=>Math.Max(a,b);
  public static float Abs(float a)=>Math.Abs(a);
  public static float Exp(float a)=>(float)Math.Exp(a);
  public static float Lerp(float a,float b,float t)=>a+(b-a)*Clamp01(t);
 }
 public static class Time { public static float deltaTime=.1f; }
 public static class Debug {public static void Log(string s){} public static void LogWarning(string s){}}
}
namespace UdonSharp {
 public enum BehaviourSyncMode {None}
 public sealed class UdonBehaviourSyncModeAttribute:Attribute {public UdonBehaviourSyncModeAttribute(BehaviourSyncMode m){}}
 public class UdonSharpBehaviour {}
}
namespace VRC.Udon {public class Placeholder{}}
namespace VRC.SDKBase {
 public class Player { public UnityEngine.Vector3 position; public UnityEngine.Vector3 GetPosition()=>position;}
 public static class Networking { public static Player LocalPlayer=new Player();}
 public static class Utilities {public static bool IsValid(object x)=>x!=null;}
}";
        const string Harness=@"
using System;
using System.Reflection;
using UnityEngine;
using VRC.SDKBase;
public static class Probe {
 static void Call(TestAmbient a,string m)=>typeof(TestAmbient).GetMethod(m,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(a,null);
 static void Check(bool value,string msg){if(!value)throw new Exception(msg);}
 static void Approx(float actual,float expected){Check(Math.Abs(actual-expected)<.001f,""Expected ""+expected+"" got ""+actual);}
 public static void Run(string test) {
  var a=new TestAmbient {
   sources=new[]{new AudioSource(),new AudioSource(),new AudioSource()},
   zones=new[]{new Transform(),new Transform()},
   gains=new[]{1f,.8f,.6f},shapes=new[]{0,0},priorities=new[]{0,0},edgeWidths=new[]{.25f,.25f},fadeSeconds=.02f
  };
  a.zones[1].position=new Vector3(10,0,0);
  Networking.LocalPlayer.position=new Vector3(0,0,0);
  if(test==""default"")Networking.LocalPlayer.position=new Vector3(20,0,0);
  if(test==""priority""||test==""tie""){a.zones[1].position=new Vector3();a.priorities[1]=test==""priority""?2:0;}
  if(test==""edge"")Networking.LocalPlayer.position=new Vector3(.375f,0,0);
  if(test==""sphere""){a.shapes[0]=1;Networking.LocalPlayer.position=new Vector3(.4f,.4f,0);}
  if(test==""disabled_zone"")a.zones[0].gameObject.activeInHierarchy=false;
  if(test==""duplicate_source"")a.sources[2]=a.sources[1];
  Call(a,""OnEnable"");Call(a,""Start"");
  if(test==""duplicate_source""){Check(a.sources[0].plays==0,""Invalid wiring started playback"");return;}
  foreach(var s in a.sources)Check(s.plays==1,""Did not start exactly once"");
  for(int i=0;i<30;i++)Call(a,""Update"");
  if(test==""default""||test==""sphere""||test==""disabled_zone""){Approx(a.sources[0].volume,1f);Approx(a.sources[1].volume,0f);Check(a.activeZone==-1,""Unexpected active zone"");}
  if(test==""interior""){Approx(a.sources[0].volume,0f);Approx(a.sources[1].volume,.8f);Check(a.activeZone==0,""Wrong active zone"");}
  if(test==""priority""){Approx(a.sources[1].volume,0f);Approx(a.sources[2].volume,.6f);Check(a.activeZone==1,""Wrong priority"");}
  if(test==""tie""){Approx(a.sources[1].volume,.4f);Approx(a.sources[2].volume,.3f);}
  if(test==""edge""){Approx(a.sources[0].volume,.5f);Approx(a.sources[1].volume,.4f);}
  Approx(a.currentWeights[0]+a.currentWeights[1]+a.currentWeights[2],1f);
  if(test==""lifecycle""){
   Call(a,""OnDisable"");foreach(var s in a.sources){Check(s.stops==1,""Did not stop"");Approx(s.volume,0f);}
   Call(a,""OnEnable"");foreach(var s in a.sources)Check(s.plays==2,""Did not restart"");
  }
 }
}";
    }
}
