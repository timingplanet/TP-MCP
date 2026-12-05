// Deliberately fail if a portable fixture crosses into Unity or live editor state.
// This harness compiles linked production code, not a copy or simulated implementation.
using System;

namespace UnityEngine
{
    internal enum RuntimePlatform { WindowsEditor }
    internal static class Application { internal static RuntimePlatform platform => throw new NotSupportedException("Unity required"); }
    internal static class Debug { internal static void LogException(Exception e) => throw new NotSupportedException("Unity required",e); }
}
namespace UnityEditor
{
    internal static class EditorPrefs
    {
        internal static bool GetBool(string key,bool fallback) => throw new NotSupportedException("Unity required");
        internal static void SetBool(string key,bool value) => throw new NotSupportedException("Unity required");
    }
    internal static class EditorApplication
    {
        internal static bool isCompiling => throw new NotSupportedException("Unity required");
        internal static bool isUpdating => throw new NotSupportedException("Unity required");
        internal static bool isPlayingOrWillChangePlaymode => throw new NotSupportedException("Unity required");
    }
}
namespace TimingPlanet.ProjectBridge
{
    internal static class BridgeServer { internal const string Version = "portable-test"; }
}
