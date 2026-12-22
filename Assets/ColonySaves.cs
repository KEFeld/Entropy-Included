using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using EntropyIncluded;
using UnityEngine;

// The original single slot is import-only. A named save never overwrites it.
// Display names are data, never paths. The directory itself is the native index.
internal static class ColonySaves
{
    internal const int NameLimit=32;
    private const string LegacyKey="EntropyIncluded.Sandbox.v1";
    private static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
    internal sealed class Slot
    {
        internal string Name;
        internal DateTime ModifiedUtc;
        internal bool Legacy;
        internal string Caption=>Legacy?"Previous sandbox":Name;
    }

    internal static string Clean(string text)
    {
        string name=(text??"").Trim();
        if(name.Length==0 || name.Length>NameLimit)
            throw new ArgumentException("Enter a save name of 1 to "+NameLimit+" characters.");
        foreach(char c in name)if(char.IsControl(c) || c=='\u2028' || c=='\u2029')
            throw new ArgumentException("Keep the save name on one line.");
        if(!name.IsNormalized())name=name.Normalize();
        if(name.Length>NameLimit)throw new ArgumentException("Please choose a shorter name.");
        return name;
    }

    private static string Code(string name)=>BitConverter.ToString(Utf8.GetBytes(Clean(name))).Replace("-","");
    private static string DecodeName(string code)
    {
        if(code.Length==0 || code.Length%2!=0 || code.Length>NameLimit*6)return null;
        var bytes=new byte[code.Length/2];
        for(int i=0;i<bytes.Length;i++)
            if(!byte.TryParse(code.Substring(2*i,2),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out bytes[i]))return null;
        try
        {
            var name=Utf8.GetString(bytes);
            return Code(name)==code?name:null;
        }
        catch(ArgumentException){return null;}
    }

    internal static List<Slot> List()
    {
        var slots=new List<Slot>();
        bool legacy=PlayerPrefs.HasKey(LegacyKey);
        #if UNITY_WEBGL && !UNITY_EDITOR
        foreach(var item in BrowserEntries())
        {
            var fields=item.Split('|');
            slots.Add(new Slot{Name=DecodeName(fields[0]),ModifiedUtc=new DateTime(long.Parse(fields[1],CultureInfo.InvariantCulture),DateTimeKind.Utc)});
        }
        #else
        legacy|=File.Exists(OldPath) || File.Exists(OldPath+".bak");
        if(Directory.Exists(Folder))
        {
            foreach(string path in Directory.GetFiles(Folder,"*.eisave*"))
            {
                bool backup=path.EndsWith(".eisave.bak",StringComparison.Ordinal);
                string primary=backup?path.Substring(0,path.Length-4):path;
                if(!primary.EndsWith(".eisave",StringComparison.Ordinal) || backup && File.Exists(primary))continue;
                string name=DecodeName(Path.GetFileNameWithoutExtension(primary));
                if(name!=null)slots.Add(new Slot{Name=name,ModifiedUtc=File.GetLastWriteTimeUtc(path)});
            }
        }
        #endif
        slots.Sort((a,b)=>a.ModifiedUtc!=b.ModifiedUtc?b.ModifiedUtc.CompareTo(a.ModifiedUtc):StringComparer.Ordinal.Compare(a.Name,b.Name));
        if(legacy)slots.Add(new Slot{Legacy=true});
        return slots;
    }

    #if UNITY_WEBGL && !UNITY_EDITOR
    // Commit data and names together, within the existing browser budget.
    private const string BrowserKey="EntropyIncluded.Colonies.v1";
    private static List<string> BrowserEntries()
    {
        var entries=new List<string>();
        string data=PlayerPrefs.GetString(BrowserKey);
        if(string.IsNullOrEmpty(data))return entries;
        foreach(var row in data.Split('\n'))
        {
            var fields=row.Split('|');
            if(fields.Length!=3 || DecodeName(fields[0])==null ||
                !long.TryParse(fields[1],NumberStyles.None,CultureInfo.InvariantCulture,out long ticks) || ticks>DateTime.MaxValue.Ticks)
                throw new InvalidDataException("The browser save list is damaged.");
            entries.Add(row);
        }
        return entries;
    }
    #else
    private static string Folder=>Path.Combine(Application.persistentDataPath,"Colonies");
    private static string OldPath=>Path.Combine(Application.persistentDataPath,"EntropyIncluded-Sandbox.eisave");
    private static string PathFor(string name)=>Path.Combine(Folder,Code(name)+".eisave");
    #endif

    internal static void Write(string name,byte[] packed)
    {
        #if UNITY_WEBGL && !UNITY_EDITOR
        string prefix=Code(name)+"|";
        var entries=BrowserEntries();
        entries.RemoveAll(row=>row.StartsWith(prefix,StringComparison.Ordinal));
        entries.Add(prefix+DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture)+"|"+Convert.ToBase64String(packed));
        string data=string.Join("\n",entries);
        if(data.Length>850000)throw new InvalidOperationException("Browser storage is full. Try replacing a larger save.");
        PlayerPrefs.SetString(BrowserKey,data);
        PlayerPrefs.Save();
        #else
        SaveFileStore.WriteAtomic(PathFor(name),packed);
        #endif
    }

    // A complete restore (including material validation) must succeed before
    // accepting a candidate. A valid gzip stream alone isn't sufficient.
    internal static T Read<T>(Slot slot,Func<byte[],T> restore,out bool recovered)
    {
        recovered=false;
        Exception failure=null;
        #if UNITY_WEBGL && !UNITY_EDITOR
        if(!slot.Legacy)
        {
            string prefix=Code(slot.Name)+"|";
            foreach(string row in BrowserEntries())
                if(row.StartsWith(prefix,StringComparison.Ordinal))return restore(Convert.FromBase64String(row.Split('|')[2]));
        }
        #else
        string primary=slot.Legacy?OldPath:PathFor(slot.Name);
        foreach(string path in new[]{primary,primary+".bak"})
        {
            if(!File.Exists(path))continue;
            try
            {
                T value=restore(SaveFileStore.Read(path));
                recovered=path!=primary;
                return value;
            }
            catch(Exception error){failure=error;}
        }
        #endif
        if(slot.Legacy && PlayerPrefs.HasKey(LegacyKey))
            return restore(Convert.FromBase64String(PlayerPrefs.GetString(LegacyKey)));
        throw new InvalidDataException(failure==null?"Save not found.":"Cannot open this save. "+failure.Message);
    }
}
