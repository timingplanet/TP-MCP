using System;
using System.Globalization;

namespace TimingPlanet.ProjectBridge
{
    // Pure, executable policy shared with portable regression tests.
    internal static class DeveloperWorkflowPolicy
    {
        internal static bool IsOfficialRegistry(bool isDefault,string url)
        {
            return isDefault&&Uri.TryCreate(url,UriKind.Absolute,out var uri)&&uri.Scheme=="https"&&
                string.Equals(uri.Host,"packages.unity.com",StringComparison.OrdinalIgnoreCase)&&uri.IsDefaultPort&&
                string.IsNullOrEmpty(uri.UserInfo)&&string.IsNullOrEmpty(uri.Query)&&string.IsNullOrEmpty(uri.Fragment)&&uri.AbsolutePath=="/";
        }

        internal static bool CanReconcileNewSource(string state,bool sameHash,bool newSource,string originalDomain,string currentDomain,
            bool busy,bool concrete,bool importedTextMatches,bool compilerErrors,string compilationState,string requestedUtc,string observedUtc)
        {
            if(state!="queued"||!sameHash||!newSource||string.IsNullOrEmpty(originalDomain)||string.IsNullOrEmpty(currentDomain)||
                originalDomain==currentDomain||busy||!concrete||!importedTextMatches||compilerErrors||compilationState!="finished")return false;
            return DateTimeOffset.TryParse(requestedUtc,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var requested)&&
                DateTimeOffset.TryParse(observedUtc,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var observed)&&observed>=requested;
        }
    }
}
