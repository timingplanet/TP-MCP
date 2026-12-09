using System;
using System.Globalization;

namespace TimingPlanet.ProjectBridge
{
    // Pure, executable policy shared with portable regression tests.
    internal static class DeveloperWorkflowPolicy
    {
        internal const int ImportQueueSchema=2;
        internal static string RetireImportState(string state,int schema,bool hasDispatch,bool sameDomain,string requestedUtc,string assetWaitUtc,DateTime now)
        {
            if(state!="queued"&&state!="awaiting_asset"&&state!="importing")return null;
            if(schema!=ImportQueueSchema)
                return state=="queued"&&!hasDispatch?"upgrade_retired":"upgrade_interrupted";
            if(state=="importing"&&!sameDomain)return "import_interrupted";
            string timestamp=state=="awaiting_asset"?assetWaitUtc:requestedUtc;
            double timeout=state=="awaiting_asset"?30:120;
            if(state!="importing"&&(!DateTimeOffset.TryParse(timestamp,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var stamp)||
                (now.ToUniversalTime()-stamp.UtcDateTime).TotalSeconds>=timeout))
                return state=="queued"&&!hasDispatch?"queue_expired":"import_interrupted";
            return null;
        }
        internal static bool FallbackAllowed(string tool)
        {
            return tool!="project"&&tool!="batch"&&tool!="editor_code"&&!string.IsNullOrEmpty(tool);
        }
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
