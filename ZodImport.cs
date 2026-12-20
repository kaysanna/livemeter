using System.Reflection;
using System.Text.Json;

namespace LiveMeter;

// Stable server PlayerSave protobuf (not the game's versioned network protocol).
static class ZodImport
{
    public sealed record Result(byte[] Save,int Characters,int AddedCharacters,int Discs,int Engines,string Notice);
    static string Norm(string s)=>new(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
    static Stream Resource(string name)=>Assembly.GetExecutingAssembly().GetManifestResourceStream(name) ?? throw new InvalidDataException("Missing conversion catalog.");
    static Dictionary<string,int> Map(JsonElement e)=>e.EnumerateObject().ToDictionary(p=>Norm(p.Name),p=>p.Value.GetInt32());
    static string Str(JsonElement e,string key)=>e.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString():"";
    static int Num(JsonElement e,string key,int low,int high,int fallback=0){int n=fallback;if(e.TryGetProperty(key,out var v)){if(v.ValueKind!=JsonValueKind.Number||!v.TryGetInt32(out n))throw new InvalidDataException($"{key} must be a whole number.");}if(n<low||n>high)throw new InvalidDataException($"Invalid {key}: {n} (expected {low}–{high}).");return n;}
    static int Lookup(Dictionary<string,int> map,string name,string kind)=>map.TryGetValue(Norm(name),out int id)?id:throw new InvalidDataException($"Unknown {kind}: {name}. Update the app before importing this inventory.");
    static readonly Dictionary<string,string> statNames=new(){["hp"]="Flat HP",["hp_"]="HP%",["atk"]="Flat ATK",["atk_"]="ATK%",["def"]="Flat DEF",["def_"]="DEF%",["pen"]="Flat PEN",["pen_"]="PEN Ratio",["crit_"]="Crit Rate",["crit_dmg_"]="Crit DMG",["anomProf"]="Anomaly Proficiency",["anomMas_"]="Anomaly Mastery",["enerRegen_"]="Energy Regen",["impact_"]="Impact",["physical_dmg_"]="Physical",["fire_dmg_"]="Fire",["ice_dmg_"]="Ice",["electric_dmg_"]="Electric",["ether_dmg_"]="Ether",["wind_dmg_"]="Wind"};
    public static Result Convert(string json)
    {
        if(string.IsNullOrWhiteSpace(json)||json.Length>16*1024*1024)throw new InvalidDataException("Paste a ZOD inventory smaller than 16 MB.");
        using var doc=JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=32});var root=doc.RootElement;
        if(root.ValueKind!=JsonValueKind.Object||Str(root,"format")!="ZOD"||Num(root,"version",1,1)!=1)throw new InvalidDataException("Expected a version 1 ZOD JSON export.");
        JsonElement Array(string name){if(!root.TryGetProperty(name,out var a)||a.ValueKind!=JsonValueKind.Array)throw new InvalidDataException($"Missing {name}. Enable Agents, Discs and W-engines in the capture tool and copy ZOD JSON again.");return a;}
        var characters=Array("characters");var discs=Array("discs");var engines=Array("wengines");
        if(discs.GetArrayLength()>3000||engines.GetArrayLength()>2000)throw new InvalidDataException("This server supports at most 3,000 discs and 2,000 W-Engines. Export a smaller inventory.");
        using var catalog=JsonDocument.Parse(Resource("ctl.json"));var c=catalog.RootElement;
        var agents=Map(c.GetProperty("avatars"));var sets=Map(c.GetProperty("disks"));var weapons=Map(c.GetProperty("weapons"));
        // Older exports can retain provisional names; keep them out of the visible picker.
        if(c.TryGetProperty("weaponAliases",out var aliases))foreach(var alias in Map(aliases))weapons.TryAdd(alias.Key,alias.Value);
        var stats=c.GetProperty("stats").EnumerateArray().ToDictionary(x=>Str(x,"name"),x=>x.Clone());
        var chars=new Dictionary<int,JsonElement>();foreach(var ch in characters.EnumerateArray()){int id=Lookup(agents,Str(ch,"key"),"character");if(!chars.TryAdd(id,ch))throw new InvalidDataException("Duplicate character: "+Str(ch,"key"));if(Num(ch,"potential",0,6)>0)throw new InvalidDataException("This ZOD Potential field cannot be converted reliably. Export without Potential overrides.");}
        var engineBindings=new Dictionary<int,int>();var discBindings=new Dictionary<int,int[]>();var engineIds=new HashSet<string>();
        int Location(string name){
            if(name.Length==0)return 0;
            int owner=Lookup(agents,name,"equipped character");
            if(!chars.ContainsKey(owner))throw new InvalidDataException($"Equipment is assigned to {name}, but that character is missing from the live export. Enable Agents and export the inventory again.");
            return owner;
        }
        using var weaponSave=new MemoryStream();int uid=0;
        foreach(var w in engines.EnumerateArray()){
            int id=Lookup(weapons,Str(w,"key"),"W-Engine"),current=++uid,owner=Location(Str(w,"location"));
            string exportId=Str(w,"id");if(exportId.Length>0&&!engineIds.Add(exportId))throw new InvalidDataException("Duplicate W-Engine instance: "+exportId);
            if(owner!=0&&!engineBindings.TryAdd(owner,0x10000+current))throw new InvalidDataException("Two W-Engines assigned to the same character.");
            // The exporter can represent a level-one unused engine as zero. Server levels start at one.
            Message(weaponSave,1,Scalars((1,current),(2,id),(3,Math.Max(1,Num(w,"level",0,60))),(4,Num(w,"modification",0,5)),(5,Num(w,"phase",1,5,1))));
        }
        using var equipSave=new MemoryStream();uid=0;
        byte[] Stat(string key,bool main,int slot,int rolls){
            if(!statNames.TryGetValue(key,out var name)||!stats.TryGetValue(name,out var st)||!st.TryGetProperty(main?"main":"sub",out var value)||value.ValueKind!=JsonValueKind.Number)throw new InvalidDataException("Unsupported disc stat: "+key);
            if(main&&!st.GetProperty("slots").EnumerateArray().Any(v=>v.GetInt32()==slot))throw new InvalidDataException($"Invalid main stat {key} for slot {slot}.");
            return Scalars((1,st.GetProperty("id").GetInt32()),(2,value.GetInt32()),(3,rolls));
        }
        foreach(var d in discs.EnumerateArray()){
            if(Str(d,"rarity")!="S")throw new InvalidDataException("Only S-rank discs are supported by this converter. Filter the capture export to S-rank discs; lower-rank stat values must not be guessed.");
            int set=Lookup(sets,Str(d,"setKey"),"disc set"),slot=int.TryParse(Str(d,"slotKey"),out var sl)&&sl>=1&&sl<=6?sl:throw new InvalidDataException("Disc slot must be 1–6."),current=++uid,owner=Location(Str(d,"location"));
            if(owner!=0){if(!discBindings.TryGetValue(owner,out var slots))discBindings[owner]=slots=new int[6];if(slots[slot-1]!=0)throw new InvalidDataException("Two discs assigned to the same character and slot.");slots[slot-1]=0x20000+current;}
            using var item=new MemoryStream();item.Write(Scalars((1,current),(2,set*100+40+slot),(3,Num(d,"level",0,15)),(4,5)));
            string main=Str(d,"mainStatKey");Message(item,5,Stat(main,true,slot,0));var used=new HashSet<string>{main};int count=0;
            if(!d.TryGetProperty("substats",out var subs)||subs.ValueKind!=JsonValueKind.Array)throw new InvalidDataException("Disc has no substats array.");
            foreach(var sub in subs.EnumerateArray()){
                string key=Str(sub,"key");int rolls=Num(sub,"upgrades",0,6);if(key.Length==0&&rolls==0)continue;
                if(rolls<1||!used.Add(key)||++count>4)throw new InvalidDataException("Invalid or duplicate disc substat.");
                // ZOD upgrades is the captured total roll count, including the initial roll.
                Message(item,5,Stat(key,false,slot,rolls));
            }
            Message(equipSave,1,item.ToArray());
        }
        using var avatarSave=new MemoryStream();foreach(int id in chars.Keys.Order()){
            var ch=chars[id];int Get(string key,int lo,int hi,int fallback)=>Num(ch,key,lo,hi,fallback);
            using var avatar=new MemoryStream();avatar.Write(Scalars((1,id),(2,Get("level",1,60,60)),(4,Get("promotion",0,5,5)+1),(5,Get("mindscape",0,6,6)),(10,engineBindings.GetValueOrDefault(id)),(15,255)));
            foreach(int skill in new[]{Get("basic",1,12,12),Get("special",1,12,12),Get("dodge",1,12,12),Get("chain",1,12,12),12,Get("core",0,6,6)+1,Get("assist",1,12,12)})Scalar(avatar,8,(ulong)skill);
            foreach(int disc in discBindings.GetValueOrDefault(id)??new int[6])Scalar(avatar,11,(ulong)disc);
            Message(avatarSave,1,avatar.ToArray());
        }
        using var starter=Resource("clone.starter.bin");using var raw=new MemoryStream();starter.CopyTo(raw);
        using var save=new MemoryStream();foreach(var f in Fields(raw.ToArray()))if(f.Number is not (2 or 3 or 4)){
            // The starter's selected hub agent must not expose an unowned agent.
            // Keep the protagonist and other account fields, and return to the
            // protagonist when that starter guise was not captured as owned.
            if(f.Number==1){
                var basic=Fields(f.Data);ulong guise=basic.FirstOrDefault(x=>x.Number==4)?.Value??0;
                if(guise!=0&&(guise>int.MaxValue||!chars.ContainsKey((int)guise))){
                    using var selected=new MemoryStream();foreach(var part in basic)if(part.Number is not (4 or 5))selected.Write(part.Raw);
                    Scalar(selected,4,0);Scalar(selected,5,0);Message(save,1,selected.ToArray());continue;
                }
            }
            save.Write(f.Raw);
        }
        Message(save,2,avatarSave.ToArray());Message(save,3,weaponSave.ToArray());Message(save,4,equipSave.ToArray());
        return new(save.ToArray(),chars.Count,0,discs.GetArrayLength(),engines.GetArrayLength(),"Only characters present in the live export are included. Disc lock/trash flags and unexported live-account progress are not represented in this server save.");
    }
    internal sealed record Field(int Number,int Wire,ulong Value,byte[] Data,byte[] Raw);
    internal static List<Field> Fields(byte[] data){var fields=new List<Field>();int i=0;ulong Read(){ulong v=0;for(int shift=0;shift<64;shift+=7){if(i>=data.Length)throw new InvalidDataException("Truncated save.");byte b=data[i++];v|=(ulong)(b&127)<<shift;if(b<128)return v;}throw new InvalidDataException("Invalid save integer.");}while(i<data.Length){int start=i;ulong tag=Read();int n=(int)(tag>>3),wire=(int)(tag&7);ulong value=0;byte[] bytes=Array.Empty<byte>();if(n==0)throw new InvalidDataException("Invalid save field.");if(wire==0)value=Read();else{int length=wire switch{2=>checked((int)Read()),1=>8,5=>4,_=>throw new InvalidDataException("Invalid save wire type.")};if(length<0||length>data.Length-i)throw new InvalidDataException("Truncated save field.");bytes=data.AsSpan(i,length).ToArray();i+=length;}fields.Add(new(n,wire,value,bytes,data.AsSpan(start,i-start).ToArray()));}return fields;}
    static void Var(Stream s,ulong n){while(n>=128){s.WriteByte((byte)((n&127)|128));n>>=7;}s.WriteByte((byte)n);}
    static void Scalar(Stream s,int number,ulong value){Var(s,(ulong)number<<3);Var(s,value);}
    static byte[] Scalars(params (int n,int v)[] fields){using var s=new MemoryStream();foreach(var (n,v) in fields)Scalar(s,n,checked((ulong)v));return s.ToArray();}
    static void Message(Stream s,int number,byte[] bytes){Var(s,((ulong)number<<3)|2);Var(s,(ulong)bytes.Length);s.Write(bytes);}
}
