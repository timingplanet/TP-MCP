using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

namespace TimingPlanet.ProjectBridge
{
    public sealed class SourceSyntaxTests
    {
        [Test]
        public void UnitySourceHasNoCompilerLocalScopeCollisions()
        {
            // Unlike parsing alone, binding detects CS0136. Unity references are intentionally
            // absent; restrict this check to local declaration collisions, not SDK semantics.
            var root=new DirectoryInfo(AppContext.BaseDirectory);
            while(root!=null&&!Directory.Exists(Path.Combine(root.FullName,"com.timingplanet.projectbridge")))root=root.Parent;
            Assert.IsNotNull(root);
            var trees=Directory.GetFiles(Path.Combine(root.FullName,"com.timingplanet.projectbridge"),"*.cs",SearchOption.AllDirectories)
                .Select(path=>CSharpSyntaxTree.ParseText(File.ReadAllText(path),new CSharpParseOptions(LanguageVersion.CSharp9),path)).ToArray();
            var refs=((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")).Split(Path.PathSeparator).Select(path=>MetadataReference.CreateFromFile(path));
            var compilation=CSharpCompilation.Create("ScopeAudit",trees,refs,new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            var errors=compilation.GetDiagnostics().Where(d=>d.Severity==DiagnosticSeverity.Error&&(d.Id=="CS0136"||d.Id=="CS0128"||d.Id=="CS0841")).Select(d=>d.ToString()).ToArray();
            Assert.IsEmpty(errors,string.Join(Environment.NewLine,errors));
        }

        [Test]
        public void EveryUnitySourceParsesAtCSharp9()
        {
            var root=new DirectoryInfo(AppContext.BaseDirectory);
            while(root!=null&&!Directory.Exists(Path.Combine(root.FullName,"com.timingplanet.projectbridge")))root=root.Parent;
            Assert.IsNotNull(root,"Cannot locate repository source root");
            var package=Path.Combine(root.FullName,"com.timingplanet.projectbridge");
            var files=Directory.GetFiles(package,"*.cs",SearchOption.AllDirectories);
            Assert.GreaterOrEqual(files.Length,39);
            var errors=files.SelectMany(path=>CSharpSyntaxTree.ParseText(File.ReadAllText(path),new CSharpParseOptions(LanguageVersion.CSharp9),path).GetDiagnostics().Where(d=>d.Severity==DiagnosticSeverity.Error)).Select(d=>d.ToString()).ToArray();
            Assert.IsEmpty(errors,string.Join(Environment.NewLine,errors));
        }
    }
}
