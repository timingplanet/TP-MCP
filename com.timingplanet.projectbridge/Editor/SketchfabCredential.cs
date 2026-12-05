using System;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace TimingPlanet.ProjectBridge
{
    internal static class SketchfabCredential
    {
        const string Target="TimingPlanet/TP-MCP/Sketchfab";
        static string sessionToken;
        static bool loaded;
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct Credential { public uint Flags,Type; public string TargetName,Comment; public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten; public uint CredentialBlobSize; public IntPtr CredentialBlob; public uint Persist,AttributeCount; public IntPtr Attributes; public string TargetAlias,UserName; }
        [DllImport("advapi32.dll",EntryPoint="CredReadW",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool CredRead(string target,uint type,uint flags,out IntPtr credential);
        [DllImport("advapi32.dll",EntryPoint="CredWriteW",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool CredWrite(ref Credential credential,uint flags);
        [DllImport("advapi32.dll",EntryPoint="CredDeleteW",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool CredDelete(string target,uint type,uint flags);
        [DllImport("advapi32.dll")] static extern void CredFree(IntPtr credential);
        internal static bool PersistentAvailable=>Application.platform==RuntimePlatform.WindowsEditor;
        internal static string Get()
        {
            if(loaded)return sessionToken;loaded=true;if(!PersistentAvailable)return null;
            try{if(!CredRead(Target,1,0,out var ptr))return null;try{var c=Marshal.PtrToStructure<Credential>(ptr);if(c.CredentialBlobSize==0||c.CredentialBlobSize>1024)return null;var bytes=new byte[(int)c.CredentialBlobSize];try{Marshal.Copy(c.CredentialBlob,bytes,0,bytes.Length);sessionToken=Encoding.UTF8.GetString(bytes);}finally{Array.Clear(bytes,0,bytes.Length);}}finally{CredFree(ptr);}}catch{sessionToken=null;}
            return sessionToken;
        }
        internal static void Store(string token)
        {
            token=(token??"").Trim();if(token.Length<8||token.Length>256||!System.Text.RegularExpressions.Regex.IsMatch(token,@"\A[A-Za-z0-9_\-]+\z"))throw new ArgumentException("Enter a valid personal Sketchfab API token");
            if(PersistentAvailable){var bytes=Encoding.UTF8.GetBytes(token);var ptr=Marshal.AllocHGlobal(bytes.Length);try{Marshal.Copy(bytes,0,ptr,bytes.Length);var c=new Credential{Type=1,TargetName=Target,CredentialBlobSize=(uint)bytes.Length,CredentialBlob=ptr,Persist=2,UserName="Sketchfab"};if(!CredWrite(ref c,0))throw new InvalidOperationException("Windows Credential Manager could not save the token");}finally{Array.Clear(bytes,0,bytes.Length);Marshal.Copy(bytes,0,ptr,bytes.Length);Marshal.FreeHGlobal(ptr);}}
            sessionToken=token;loaded=true;
        }
        internal static void Forget(){if(PersistentAvailable&&!CredDelete(Target,1,0)&&Marshal.GetLastWin32Error()!=1168)throw new InvalidOperationException("Windows Credential Manager could not remove the token");sessionToken=null;loaded=true;}
    }
}
