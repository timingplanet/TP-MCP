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
        private Type probe,probeV2;
        [OneTimeSetUp]
        public void CompileGeneratedSourceAgainstSyntheticApi()
        {
            var syntax = new[]{CSharpSyntaxTree.ParseText(UdonTemplates.Source("ambient_zones","TestAmbient")),CSharpSyntaxTree.ParseText(UdonTemplates.Source("ambient_zones_v2","TestAmbientV2")),CSharpSyntaxTree.ParseText(Stubs),CSharpSyntaxTree.ParseText(Harness),CSharpSyntaxTree.ParseText(HarnessV2)};
            var refs=((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")).Split(Path.PathSeparator).Select(p=>MetadataReference.CreateFromFile(p));
            var compilation=CSharpCompilation.Create("AmbientSynthetic_"+Guid.NewGuid().ToString("N"),syntax,refs,new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            using var output=new MemoryStream();
            var result=compilation.Emit(output);
            Assert.IsTrue(result.Success,string.Join("\n",result.Diagnostics.Where(d=>d.Severity==DiagnosticSeverity.Error)));
            var assembly=Assembly.Load(output.ToArray());probe=assembly.GetType("Probe");probeV2=assembly.GetType("ProbeV2");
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

        [TestCase("floor_box")]
        [TestCase("feet")]
        [TestCase("head")]
        [TestCase("horizontal_edge")]
        [TestCase("vertical_edge")]
        [TestCase("sphere")]
        [TestCase("no_head")]
        public void MetreAmbientLogic(string name)
        {
            try{probeV2.GetMethod("Run").Invoke(null,new object[]{name});}
            catch(TargetInvocationException e){Assert.Fail(e.InnerException?.Message??e.Message);}
        }
        const string HarnessV2=@"
using System;
using System.Reflection;
using UnityEngine;
using VRC.SDKBase;
public static class ProbeV2 {
 static void Call(TestAmbientV2 a,string m)=>typeof(TestAmbientV2).GetMethod(m,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(a,null);
 static void Approx(float a,float b){if(Math.Abs(a-b)>.001f)throw new Exception(""Expected ""+b+"" got ""+a);}
 public static void Run(string test){
  var a=new TestAmbientV2{sources=new[]{new AudioSource(),new AudioSource()},gains=new[]{1f,.8f},zones=new[]{new Transform{position=new Vector3(0,2.6f,0),lossyScale=new Vector3(24,5.2f,12)}},shapes=new[]{0},priorities=new[]{1},edgeMetres=new[]{.5f},fadeSeconds=.02f};
  var player=Networking.LocalPlayer;player.position=new Vector3(0,.15f,0);player.head=new Vector3(0,1.75f,0);
  float weight=1f;
  if(test==""feet""){a.samplingMode=2;weight=.3f;}
  if(test==""head"")a.samplingMode=1;
  if(test==""horizontal_edge""){player.position.x=11.75f;player.head.x=11.75f;weight=.5f;}
  if(test==""vertical_edge""){player.position.y=.05f;player.head.y=.45f;weight=.5f;}
  if(test==""sphere""){a.shapes[0]=1;a.zones[0].position=new Vector3();a.zones[0].lossyScale=new Vector3(4,4,4);a.samplingMode=2;player.position=new Vector3(1.75f,0,0);weight=.5f;}
  if(test==""no_head"")player.head=player.position;
  Call(a,""OnEnable"");Call(a,""Start"");for(int i=0;i<30;i++)Call(a,""Update"");
  Approx(a.sources[0].volume,1-weight);Approx(a.sources[1].volume,.8f*weight);Approx(a.currentWeights[0]+a.currentWeights[1],1f);
 }
}";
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
  public static Vector3 up=>new Vector3(0,1,0);
  public static Vector3 operator +(Vector3 a,Vector3 b)=>new Vector3(a.x+b.x,a.y+b.y,a.z+b.z);
  public static Vector3 operator -(Vector3 a,Vector3 b)=>new Vector3(a.x-b.x,a.y-b.y,a.z-b.z);
  public static Vector3 operator *(Vector3 a,float b)=>new Vector3(a.x*b,a.y*b,a.z*b);
  public static float Distance(Vector3 a,Vector3 b)=>(a-b).magnitude;
  public static Vector3 Lerp(Vector3 a,Vector3 b,float t)=>a+(b-a)*t;
 }
 public class Transform {
  public GameObject gameObject=new GameObject(); public Vector3 position;public Vector3 lossyScale=new Vector3(1,1,1);
  public Vector3 InverseTransformPoint(Vector3 p)=>new Vector3((p.x-position.x)/lossyScale.x,(p.y-position.y)/lossyScale.y,(p.z-position.z)/lossyScale.z);
 }
 public static class Mathf {
  public static float Clamp(float v,float lo,float hi)=>Math.Min(hi,Math.Max(lo,v));
  public static float Clamp01(float v)=>Clamp(v,0,1);
  public static float Max(float a,float b)=>Math.Max(a,b);
  public static float Min(float a,float b)=>Math.Min(a,b);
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
 public class VRCPlayerApi { public UnityEngine.Vector3 position,head;public enum TrackingDataType{Head} public struct TrackingData{public UnityEngine.Vector3 position;} public UnityEngine.Vector3 GetPosition()=>position;public TrackingData GetTrackingData(TrackingDataType type)=>new TrackingData{position=head};}
 public static class Networking { public static VRCPlayerApi LocalPlayer=new VRCPlayerApi();}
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
