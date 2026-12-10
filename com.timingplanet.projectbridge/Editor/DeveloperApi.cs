using System;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace TimingPlanet.ProjectBridge
{
    internal static class DeveloperApi
    {
        // Main-thread domain-local cache: cache only complete, non-dynamic reflection results.
        static readonly Dictionary<Assembly,Type[]> typeCache=new Dictionary<Assembly,Type[]>();
        static int cachedTypes;
        static Type[] Types(Assembly asm)
        {
            if(typeCache.TryGetValue(asm,out var cached))return cached;
            Type[] Visible(IEnumerable<Type> types)=>types.Where(t=>t!=null&&t.IsVisible&&t.FullName!=null).ToArray();
            try{var rows=Visible(asm.GetTypes());if(!asm.IsDynamic&&typeCache.Count<512&&cachedTypes+rows.Length<=100000){typeCache.Add(asm,rows);cachedTypes+=rows.Length;}return rows;}
            catch(ReflectionTypeLoadException e){return Visible(e.Types);}catch{return Array.Empty<Type>();}
        }
        internal static JObject Run(string action,JObject a)
        {
            int offset=Math.Max(0,a.Value<int?>("offset")??0),limit=ToolCatalog.Limit(a,40,100);
            var assemblies=AppDomain.CurrentDomain.GetAssemblies().Where(x=>a["assembly"]==null||x.GetName().Name==a.Value<string>("assembly")).ToArray();
            if(action=="search")
            {
                string q=ToolCatalog.Required(a,"query");if(q.Length<2||q.Length>160)throw new ArgumentException("Query requires 2–160 characters");
                var matches=assemblies.SelectMany(Types).Where(t=>t.IsVisible&&t.FullName!=null&&t.FullName.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0).OrderBy(t=>t.FullName).ThenBy(t=>t.Assembly.GetName().Name).ToArray();
                return new JObject{["total"]=matches.Length,["offset"]=offset,["next_offset"]=(long)offset+limit<matches.Length?new JValue(offset+limit):JValue.CreateNull(),["types"]=new JArray(matches.Skip(offset).Take(limit).Select(t=>new JObject{["type"]=t.FullName,["assembly"]=t.Assembly.GetName().Name}))};
            }
            string name=ToolCatalog.Required(a,"type");var types=assemblies.Select(x=>x.GetType(name,false,false)).Where(t=>t!=null&&t.IsVisible).ToArray();
            if(types.Length!=1)throw new ArgumentException("Require one exact visible type; inspect search results and specify assembly if ambiguous");
            var type=types[0];var members=type.GetMembers(BindingFlags.Public|BindingFlags.Instance|BindingFlags.Static).Where(m=>m is MethodInfo||m is ConstructorInfo||m is PropertyInfo||m is FieldInfo||m is EventInfo).OrderBy(m=>m.Name).ThenBy(m=>m.ToString()).ToArray();
            return new JObject{["type"]=type.FullName,["assembly"]=type.Assembly.GetName().Name,["base_type"]=type.BaseType?.FullName,["total"]=members.Length,["offset"]=offset,["next_offset"]=(long)offset+limit<members.Length?new JValue(offset+limit):JValue.CreateNull(),["members"]=new JArray(members.Skip(offset).Take(limit).Select(m=>new JObject{["name"]=m.Name,["kind"]=m.MemberType.ToString(),["signature"]=m.ToString(),["declaring_type"]=m.DeclaringType?.FullName})),["note"]="Public CLR signatures only; not proof an API is exposed to Udon or supported at runtime."};
        }
        internal static JToken Fallback(JObject a)
        {
            string name=ToolCatalog.Required(a,"tool");
            if(!ToolCatalog.IsBuiltIn(name)||!DeveloperWorkflowPolicy.FallbackAllowed(name))throw new ArgumentException("Fallback supports built-in tools except project, batch and editor_code; extensions use extension_call.");
            if(a.Value<bool?>("confirm")!=true||!(a["arguments"] is JObject args))throw new ArgumentException("confirm=true and arguments required");
            var current=ToolCatalog.CatalogSummary().Value<string>("catalog_sha256");
            if(a.Value<string>("known_catalog_sha256")!=current)throw new InvalidOperationException("Catalog fingerprint missing or changed. Inspect project.schema (tool="+name+") and pass known_catalog_sha256=\""+current+"\" after reviewing the current schema.");
            return ToolCatalog.Call(name,args);
        }
    }
}
