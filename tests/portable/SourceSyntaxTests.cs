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
