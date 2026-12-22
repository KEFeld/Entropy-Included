using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;

namespace EntropyIncluded
{
    // Explicit null markers avoid Unity's inline serialization of the recursive
    // MaterialStack <-> packed equipment graph. No serialized runtime type names
    // are accepted: the declared WorldSnapshot field graph is the entire schema.
    public static class SaveCodec
    {
        const uint Magic=0x31424945,End=0x21444e45; // EIB1 / END!
        public const int MaximumPackedBytes=64*1024*1024;
        public const int MaximumExpandedBytes=128*1024*1024;
        const int MaximumArrayLength=1048576,MaximumStringBytes=65536,MaximumDepth=32;
        static readonly Dictionary<Type,FieldInfo[]> fieldCache=new Dictionary<Type,FieldInfo[]>();
        static FieldInfo[] Fields(Type type)
        {
            lock(fieldCache)
            {
                FieldInfo[] fields;if(fieldCache.TryGetValue(type,out fields))return fields;
                var list=new List<FieldInfo>();foreach(var f in type.GetFields(BindingFlags.Instance|BindingFlags.Public))if(!Attribute.IsDefined(f,typeof(NonSerializedAttribute)))list.Add(f);
                list.Sort((a,b)=>StringComparer.Ordinal.Compare(a.Name,b.Name));fields=list.ToArray();fieldCache[type]=fields;return fields;
            }
        }
        static bool ObjectType(Type type){return type.Assembly==typeof(WorldSnapshot).Assembly && type.Namespace==typeof(WorldSnapshot).Namespace && Attribute.IsDefined(type,typeof(SerializableAttribute)) && !type.IsAbstract;}
        static void Text(BinaryWriter writer,string value)
        {
            byte[] bytes=Encoding.UTF8.GetBytes(value);if(bytes.Length>MaximumStringBytes)throw new InvalidDataException("Save text is too long.");writer.Write(bytes.Length);writer.Write(bytes);
        }
        static string Text(BinaryReader reader)
        {
            int count=reader.ReadInt32();if(count<0 || count>MaximumStringBytes || count>reader.BaseStream.Length-reader.BaseStream.Position)throw new InvalidDataException("Invalid save text length.");
            byte[] bytes=reader.ReadBytes(count);return new UTF8Encoding(false,true).GetString(bytes);
        }
        static void Write(BinaryWriter writer,Type type,object value,int depth,HashSet<object> path)
        {
            if(depth>MaximumDepth || writer.BaseStream.Position>MaximumExpandedBytes)throw new InvalidDataException("Save object graph is too large or too deeply nested.");
            if(type==typeof(bool)){writer.Write((bool)value);return;}if(type.IsEnum){writer.Write(Convert.ToInt32(value));return;}
            if(type==typeof(int)){writer.Write((int)value);return;}if(type==typeof(double)){writer.Write((double)value);return;}
            if(type==typeof(float)){writer.Write((float)value);return;}
            if(!type.IsValueType){writer.Write(value!=null);if(value==null)return;}
            if(type==typeof(string)){Text(writer,(string)value);return;}
            if(type.IsArray)
            {
                var array=(Array)value;if(array.Rank!=1 || array.Length>MaximumArrayLength)throw new InvalidDataException("Unsupported save array.");writer.Write(array.Length);
                foreach(var item in array)Write(writer,type.GetElementType(),item,depth+1,path);return;
            }
            if(!ObjectType(type) || value.GetType()!=type)throw new InvalidDataException("Unsupported save field type: "+type.Name);
            if(!type.IsValueType && !path.Add(value))throw new InvalidDataException("Save contains a reference cycle.");
            var fields=Fields(type);writer.Write(fields.Length);
            foreach(var field in fields)
            {
                Text(writer,field.Name);long lengthAt=writer.BaseStream.Position;writer.Write(0);long start=writer.BaseStream.Position;
                Write(writer,field.FieldType,field.GetValue(value),depth+1,path);long end=writer.BaseStream.Position;writer.BaseStream.Position=lengthAt;writer.Write(checked((int)(end-start)));writer.BaseStream.Position=end;
            }
            if(!type.IsValueType)path.Remove(value);
        }
        static object Read(BinaryReader reader,Type type,int depth,long limit)
        {
            if(depth>MaximumDepth || reader.BaseStream.Position>=limit)throw new InvalidDataException("Truncated or excessively nested save.");
            object value;
            if(type==typeof(bool)){value=reader.ReadBoolean();}
            else if(type.IsEnum){value=Enum.ToObject(type,reader.ReadInt32());}
            else if(type==typeof(int)){value=reader.ReadInt32();}
            else if(type==typeof(double)){value=reader.ReadDouble();}
            else if(type==typeof(float)){value=reader.ReadSingle();}
            else
            {
                if(!type.IsValueType && !reader.ReadBoolean())return null;
                if(type==typeof(string))value=Text(reader);
                else if(type.IsArray)
                {
                    int count=reader.ReadInt32();if(type.GetArrayRank()!=1 || count<0 || count>MaximumArrayLength || count>limit-reader.BaseStream.Position)throw new InvalidDataException("Invalid save array length.");
                    Type element=type.GetElementType();var array=Array.CreateInstance(element,count);for(int i=0;i<count;i++)array.SetValue(Read(reader,element,depth+1,limit),i);value=array;
                }
                else
                {
                    if(!ObjectType(type))throw new InvalidDataException("Unsupported save field type.");
                    value=Activator.CreateInstance(type);int count=reader.ReadInt32();if(count<0 || count>256)throw new InvalidDataException("Invalid save field count.");
                    var fields=Fields(type);var seen=new HashSet<string>();
                    for(int i=0;i<count;i++)
                    {
                        string name=Text(reader);if(!seen.Add(name))throw new InvalidDataException("Duplicate save field.");int length=reader.ReadInt32();long end=reader.BaseStream.Position+(long)length;
                        if(length<0 || end>limit)throw new InvalidDataException("Invalid save field length.");FieldInfo field=Array.Find(fields,f=>f.Name==name);
                        if(field!=null){field.SetValue(value,Read(reader,field.FieldType,depth+1,end));if(reader.BaseStream.Position!=end)throw new InvalidDataException("Invalid save field data.");}
                        reader.BaseStream.Position=end;
                    }
                }
            }
            if(reader.BaseStream.Position>limit)throw new InvalidDataException("Truncated save value.");return value;
        }
        public static byte[] Encode(WorldSnapshot snapshot)
        {
            using(var raw=new MemoryStream())
            {
                using(var writer=new BinaryWriter(raw,Encoding.UTF8,true)){writer.Write(Magic);Write(writer,typeof(WorldSnapshot),snapshot,0,new HashSet<object>());writer.Write(End);}
                if(raw.Length>MaximumExpandedBytes)throw new InvalidDataException("Save exceeds the supported snapshot size.");
                using(var packed=new MemoryStream()){using(var gzip=new GZipStream(packed,CompressionMode.Compress,true)){raw.Position=0;raw.CopyTo(gzip);}if(packed.Length>MaximumPackedBytes)throw new InvalidDataException("Compressed save exceeds the supported size.");return packed.ToArray();}
            }
        }
        public static WorldSnapshot Decode(byte[] packed,Func<string,WorldSnapshot> legacyJson)
        {
            if(packed==null || packed.Length==0 || packed.Length>MaximumPackedBytes)throw new InvalidDataException("Invalid compressed save size.");
            using(var input=new MemoryStream(packed))using(var gzip=new GZipStream(input,CompressionMode.Decompress))using(var raw=new MemoryStream())
            {
                byte[] block=new byte[8192];int n;while((n=gzip.Read(block,0,block.Length))>0){if(raw.Length+n>MaximumExpandedBytes)throw new InvalidDataException("Save expands past the 128 MiB recovery limit.");raw.Write(block,0,n);}raw.Position=0;
                if(raw.Length>=4)
                {
                    using(var reader=new BinaryReader(raw,Encoding.UTF8,true))if(reader.ReadUInt32()==Magic)
                    {
                        var snapshot=(WorldSnapshot)Read(reader,typeof(WorldSnapshot),0,raw.Length-4);if(reader.ReadUInt32()!=End || raw.Position!=raw.Length)throw new InvalidDataException("Invalid or trailing save data.");return snapshot;
                    }
                }
                if(legacyJson==null)throw new InvalidDataException("Legacy JSON saves need the Unity JSON importer.");
                var old=legacyJson(Encoding.UTF8.GetString(raw.ToArray()));if(old==null)throw new InvalidDataException("Invalid legacy save.");NormalizeLegacy(old);return old;
            }
        }
        // Unity's old inline serializer represents null serializable classes by
        // zero-valued objects. Only impossible empty placeholders are discarded.
        public static void NormalizeLegacy(WorldSnapshot snapshot)
        {
            Action<SimulationDevice> device=d=>
            {
                if(d==null)return;
                if(EmptyCell(d.CartridgeBody))d.CartridgeBody=null;
                if(d.VoltagePerKelvin==0)d.VoltagePerKelvin=.2;
                if(d.VoltsPerKilopascal==0)d.VoltsPerKilopascal=.24;
            };
            Action<MaterialStack> stack=p=>
            {
                if(p==null)return;if(p.PackedDevice!=null && p.PackedDevice.Kind==DeviceKind.None)p.PackedDevice=null;
                if(p.PackedMover!=null && (p.Equipment!=DeviceKind.AirMoverKit || p.PackedMover.Efficiency<=0))p.PackedMover=null;
                device(p.PackedDevice);if(p.PackedMover!=null && EmptyStack(p.PackedMover.Body))p.PackedMover.Body=null;
            };
            if(snapshot.Devices!=null)foreach(var d in snapshot.Devices)device(d);
            if(snapshot.AirMovers!=null)foreach(var m in snapshot.AirMovers)if(m!=null){if(EmptyStack(m.Body))m.Body=null;stack(m.Body);}
            if(snapshot.Colonists!=null)foreach(var c in snapshot.Colonists)if(c!=null){if(EmptyStack(c.Cargo))c.Cargo=null;stack(c.Cargo);}
            if(snapshot.Work!=null)
            {
                if(snapshot.Work.Structures!=null)for(int i=0;i<snapshot.Work.Structures.Length;i++){if(EmptyStack(snapshot.Work.Structures[i]))snapshot.Work.Structures[i]=null;stack(snapshot.Work.Structures[i]);}
                if(snapshot.Work.Piles!=null)foreach(var p in snapshot.Work.Piles)stack(p);
                if(snapshot.Work.Jobs!=null)foreach(var j in snapshot.Work.Jobs)if(j!=null){if(EmptyStack(j.Delivered))j.Delivered=null;stack(j.Delivered);}
            }
            foreach(var layer in new[]{snapshot.GasPipes,snapshot.LiquidPipes})if(layer!=null)for(int i=0;i<layer.Length;i++)
            {
                var pipe=layer[i];if(pipe==null)continue;if(pipe.EdgeWalls==null && (pipe.Wall==null || EmptyStack(pipe.Wall)) && (pipe.Contents==null || EmptyCell(pipe.Contents))){layer[i]=null;continue;}stack(pipe.Wall);if(pipe.EdgeWalls!=null)foreach(var wall in pipe.EdgeWalls)stack(wall);
            }
        }
        static bool EmptyStack(MaterialStack p){return p!=null && p.Mass==0 && p.Energy==0 && p.Kind==SolidKind.None && p.Equipment==DeviceKind.None;}
        static bool EmptyCell(CellState c){return c!=null && c.Solid==SolidKind.None && c.SolidMass==0 && c.LiquidMass==0 && c.IceMass==0 && c.DissolvedNitrogen==0 && c.DissolvedAmmonia==0 && c.AmmoniumCarbonate==0 && c.DissolvedCO2==0 && c.Energy==0 && (c.Moles==null || Array.TrueForAll(c.Moles,n=>n==0));}
    }
    public static class SaveFileStore
    {
        public static byte[] Read(string path){var info=new FileInfo(path);if(info.Length<=0 || info.Length>SaveCodec.MaximumPackedBytes)throw new InvalidDataException("Invalid save file size.");return File.ReadAllBytes(path);}
        public static void WriteAtomic(string path,byte[] bytes)
        {
            string directory=Path.GetDirectoryName(path);if(!string.IsNullOrEmpty(directory))Directory.CreateDirectory(directory);string temp=path+".tmp",backup=path+".bak";
            try
            {
                using(var stream=new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None)){stream.Write(bytes,0,bytes.Length);stream.Flush();}
                if(!File.Exists(path)){File.Move(temp,path);return;}
                try{File.Replace(temp,path,backup);}
                catch(PlatformNotSupportedException){ReplaceWithBackup(temp,path,backup);}
                catch(IOException){ReplaceWithBackup(temp,path,backup);}
            }
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
        static void ReplaceWithBackup(string temp,string path,string backup){File.Copy(path,backup,true);File.Delete(path);File.Move(temp,path);}
    }
}
