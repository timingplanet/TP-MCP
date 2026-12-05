using System.Runtime.CompilerServices;

// Lets the optional EditMode test assembly exercise internal pure logic.
// The test assembly only compiles when Unity defines UNITY_INCLUDE_TESTS for this package.
[assembly: InternalsVisibleTo("TimingPlanet.ProjectBridge.Editor.Tests")]
