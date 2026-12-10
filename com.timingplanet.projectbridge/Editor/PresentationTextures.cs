using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace TimingPlanet.ProjectBridge
{
    internal static class PresentationTextures
    {
        static void Keys(JObject a,params string[] keys){if(a.Properties().Any(p=>!keys.Contains(p.Name)))throw new ArgumentException("Unknown texture setting");}
        static int Size(JObject s,string key,int fallback)
        {if(s[key]==null)return fallback;if(s[key].Type!=JTokenType.Integer)throw new ArgumentException("Integer size required");int n=s.Value<int>(key);if(n<32||n>2048||(n&(n-1))!=0)throw new ArgumentException("Use power-of-two size 32–2048");return n;}
        static bool Bool(JObject s,string key,bool fallback){if(s[key]==null)return fallback;if(s[key].Type!=JTokenType.Boolean)throw new ArgumentException("Boolean required: "+key);return s.Value<bool>(key);}
        static void Import(string path,int size,bool srgb,bool mipmaps,bool cube,TextureImporterCompression compression)
        {
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            var importer=AssetImporter.GetAtPath(path) as TextureImporter??throw new InvalidOperationException("Texture importer unavailable");
            importer.textureType=TextureImporterType.Default;importer.textureShape=cube?TextureImporterShape.TextureCube:TextureImporterShape.Texture2D;
            if(cube)importer.generateCubemap=TextureImporterGenerateCubemap.AutoCubemap;
            importer.sRGBTexture=srgb;importer.mipmapEnabled=mipmaps;importer.maxTextureSize=size;importer.textureCompression=compression;importer.isReadable=false;
            importer.SaveAndReimport();
        }
        internal static JObject Run(string action,JObject a)
        {
            bool cube=action.StartsWith("cubemap_",StringComparison.Ordinal),preview=action.EndsWith("_preview",StringComparison.Ordinal);
            if(a["settings"]!=null&&!(a["settings"] is JObject))throw new ArgumentException("settings must be object");
            var s=a["settings"] as JObject??new JObject();
            string source=null,revision=null,kind=null,dest;int width=0,height=0,size;Color c0=Color.black,c1=Color.white;bool srgb,mips;
            if(cube)
            {
                Keys(s,"max_size","srgb","mipmaps","compression");
                source=EditorOps.AssetPath(a,"path",null);
                var ext=Path.GetExtension(source).ToLowerInvariant();
                if(!new[]{".png",".jpg",".jpeg",".exr",".hdr",".tga"}.Contains(ext)||!(AssetImporter.GetAtPath(source) is TextureImporter importer))throw new ArgumentException("Use original imported image (lat-long or supported cubemap layout), not native .cubemap");
                dest=EditorOps.AssetPath(a,"destination",ext,true);revision=AssetWorkflow.Revision(source);size=Size(s,"max_size",1024);srgb=Bool(s,"srgb",importer.sRGBTexture);mips=Bool(s,"mipmaps",true);
            }
            else
            {
                Keys(s,"width","height","pattern","color_a","color_b","srgb","mipmaps","compression");
                dest=EditorOps.AssetPath(a,"destination",".png",true);width=Size(s,"width",256);height=Size(s,"height",256);size=Math.Max(width,height);
                kind=s.Value<string>("pattern")??"gradient";if(!new[]{"gradient","radial","checker","solid"}.Contains(kind))throw new ArgumentException("pattern must be gradient, radial, checker or solid");
                if(s["color_a"]!=null)c0=EditorOps.ColorValue(s["color_a"]);if(s["color_b"]!=null)c1=EditorOps.ColorValue(s["color_b"]);
                srgb=Bool(s,"srgb",false);mips=Bool(s,"mipmaps",true);
            }
            string compressionName=s.Value<string>("compression")??"Compressed";
            if(!new[]{"Compressed","Uncompressed","CompressedHQ"}.Contains(compressionName)||!Enum.TryParse<TextureImporterCompression>(compressionName,out var compression))throw new ArgumentException("compression must be Compressed, Uncompressed or CompressedHQ");
            string token=DeveloperWorkflowPolicy.ReviewToken("presentation-texture-v1",cube?"cube":"texture",source,revision,dest,s.ToString(Newtonsoft.Json.Formatting.None));
            var result=new JObject{["destination"]=dest,["source"]=source,["source_revision"]=revision,["plan_token"]=token,["max_size"]=size,["srgb"]=srgb,["mipmaps"]=mips,["compression"]=compressionName,["note"]=cube?"New image copy imported as cube using Unity layout detection; inspect face orientation, HDR and compression before manually replacing references. Original unchanged.":"New procedural PNG; compressed importer by default. Review mask precision before using in a material."};
            if(preview)return result;
            ToolCatalog.Write();AssetWorkflow.StableInspection();
            if(a.Value<bool?>("confirm")!=true||a.Value<string>("plan_token")!=token)throw new ArgumentException("Require matching reviewed preview token and confirm");
            if(cube)AssetWorkflow.Clean(source);
            byte[] bytes;
            if(cube){if(new FileInfo(source).Length>268435456)throw new ArgumentException("Source image exceeds limit");bytes=File.ReadAllBytes(source);if(AssetWorkflow.Revision(source)!=revision)throw new InvalidOperationException("Source changed");}
            else
            {
                var texture=new Texture2D(width,height,TextureFormat.RGBA32,false,!srgb);
                try
                {
                    var pixels=new Color32[width*height];
                    for(int y=0;y<height;y++)for(int x=0;x<width;x++){float u=(float)x/(width-1),v=(float)y/(height-1);float t=kind=="solid"?0:kind=="checker"?((x*8/width+y*8/height)%2):kind=="radial"?Mathf.Clamp01(Vector2.Distance(new Vector2(u,v),new Vector2(.5f,.5f))*2):v;pixels[y*width+x]=Color.Lerp(c0,c1,t);}
                    texture.SetPixels32(pixels);texture.Apply();bytes=texture.EncodeToPNG();
                }
                finally{UnityEngine.Object.DestroyImmediate(texture);}
            }
            if(bytes==null||bytes.Length==0)throw new InvalidOperationException("Texture source encoding failed");
            EditorOps.AssetPath(a,"destination",Path.GetExtension(dest),true);
            using(var f=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None))f.Write(bytes,0,bytes.Length);
            try
            {
                Import(dest,size,srgb,mips,cube,compression);
                var imported=AssetDatabase.LoadMainAssetAtPath(dest);
                if(cube?!(imported is Cubemap):!(imported is Texture2D))throw new InvalidOperationException("Imported texture type differs; inspect output/layout manually");
                var texture=(Texture)imported;result["created"]=true;result["width"]=texture.width;result["height"]=texture.height;result["graphics_format"]=texture.graphicsFormat.ToString();result["mip_count"]=texture.mipmapCount;result["asset"]=EditorOps.Info(imported);result["identity"]=AssetWorkflow.Identity(dest);return result;
            }
            catch(Exception e){throw new InvalidOperationException("New file may remain at "+dest+"; original unchanged. Inspect before retry: "+e.GetBaseException().Message,e);}
        }
    }
}
