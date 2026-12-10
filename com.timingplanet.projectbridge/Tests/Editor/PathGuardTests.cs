using System;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace TimingPlanet.ProjectBridge.Tests
{
    // Validation only (create=false). No files or folders are created or read beyond existence checks.
    public class PathGuardTests
    {
        static string Check(string path, string extension = ".mat") => EditorOps.AssetPath(new JObject { ["p"] = path }, "p", extension);

        [TestCase("Packages/com.example/x.mat")]
        [TestCase("assets/x.mat")]
        [TestCase("/Assets/x.mat")]
        [TestCase("Assets/../ProjectSettings/x.mat")]
        [TestCase("Assets/./x.mat")]
        [TestCase("Assets//x.mat")]
        [TestCase("Assets\\x.mat")]
        [TestCase("Assets/C:/x.mat")]
        [TestCase("Assets/a*b.mat")]
        [TestCase("Assets/x.png")]
        [TestCase("Assets/x.mat/")]
        [TestCase("Assets/CON.mat")]
        [TestCase("Assets/alias./x.mat")]
        [TestCase("Assets/alias /x.mat")]
        public void RejectsUnsafeOrWrongPaths(string path)
        {
            Assert.Throws<ArgumentException>(() => Check(path));
        }

        [Test]
        public void RejectsMissingPath()
        {
            Assert.Throws<ArgumentException>(() => EditorOps.AssetPath(new JObject(), "p", ".mat"));
            Assert.Throws<ArgumentException>(() => Check("   "));
        }

        [Test]
        public void AcceptsAssetsRelativePathWithoutTouchingIt()
        {
            const string path = "Assets/TPMCP_PathGuardTest_DoesNotExist/Sub/Material.MAT";
            Assert.AreEqual(path, Check(path));
            Assert.AreEqual("Assets/Folder/Any.asset", Check("Assets/Folder/Any.asset", null));
        }
    }
}
