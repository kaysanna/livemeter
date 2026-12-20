using System.Text.Json;
using System.Text.Json.Nodes;
using LiveMeter;
void Check(bool condition,string name){if(!condition)throw new Exception(name);}
string empty="{\"format\":\"ZOD\",\"version\":1,\"characters\":[],\"discs\":[],\"wengines\":[]}";
var clean=ZodImport.Convert(empty);Check(clean.Characters==0&&clean.AddedCharacters==0,"Empty live inventory adds no characters");
foreach (var (name,id) in new (string,int)[] { ("PerfectAudience",13024), ("RequiemAraneae",14165),
    ("Kafka Test W-Engine",14165), ("Kafka's signature W-Engine",14165),
    ("IridescentStarsong",14166), ("Robin's Exclusive W-Engine",14166),
    ("Lost Pearl of the Ocean's Heart",14167), ("Secilia's signature W-Engine",14167) })
{
    var export=JsonNode.Parse(empty);export["wengines"].AsArray().Add(new JsonObject { ["key"]=name });
    var save=ZodImport.Fields(ZodImport.Convert(export.ToJsonString()).Save);
    var weapon=ZodImport.Fields(ZodImport.Fields(save.Single(f=>f.Number==3).Data).Single().Data);
    Check(weapon.Single(f=>f.Number==2).Value==(ulong)id,"New/legacy engine alias: "+name);
}
var cleanTop=ZodImport.Fields(clean.Save);var cleanAv=ZodImport.Fields(cleanTop.Single(f=>f.Number==2).Data);Check(cleanAv.Count==0,"No catalog or starter avatars leak into an empty export");
string owned="""
{"format":"ZOD","version":1,"characters":[
 {"key":"Phoenix","level":21,"promotion":2,"mindscape":1,"basic":3,"special":4,"dodge":5,"chain":6,"core":2,"assist":7},
 {"key":"Remielle","level":11,"promotion":1,"mindscape":0,"basic":2,"special":2,"dodge":2,"chain":2,"core":1,"assist":2}],
 "wengines":[{"id":"w1","key":"Candlelit Scheme","level":20,"modification":1,"phase":2,"location":"Phoenix"},
 {"id":"w2","key":"Candlelit Scheme","level":0,"modification":0,"phase":1,"location":""}],
 "discs":[{"setKey":"Astral Voice","slotKey":"1","rarity":"S","level":3,"mainStatKey":"hp","substats":[{"key":"crit_","upgrades":1}],"location":"Remielle"}]}
""";
var imported=ZodImport.Convert(owned);var ownedTop=ZodImport.Fields(imported.Save);
var ownedAv=ZodImport.Fields(ownedTop.Single(f=>f.Number==2).Data).Select(f=>ZodImport.Fields(f.Data)).ToArray();
ulong Scalar(List<ZodImport.Field> fields,int number)=>fields.Single(f=>f.Number==number).Value;
Check(imported.Characters==2&&imported.AddedCharacters==0,"Only the two exported agents are counted");
Check(ownedAv.Select(f=>Scalar(f,1)).SequenceEqual(new ulong[]{1581,1641}),"Serialized ownership exactly matches the export, with no unowned catalog agents");
var phoenix=ownedAv.Single(f=>Scalar(f,1)==1641);var remielle=ownedAv.Single(f=>Scalar(f,1)==1581);
Check(Scalar(phoenix,2)==21&&Scalar(phoenix,4)==3&&Scalar(phoenix,5)==1,"Owned progression is preserved, not replaced by max defaults");
Check(phoenix.Where(f=>f.Number==8).Select(f=>f.Value).SequenceEqual(new ulong[]{3,4,5,6,12,3,7}),"Owned skill and core progression is preserved");
Check(Scalar(phoenix,10)==0x10001&&Scalar(remielle,10)==0,"Engine is linked only to its exported owner");
Check(remielle.Where(f=>f.Number==11).Select(f=>f.Value).SequenceEqual(new ulong[]{0x20001,0,0,0,0,0}),"Disc stays on its exported owner and slot");
Check(imported.Engines==2&&imported.Discs==1,"Equipped and unequipped exported items remain present");
Check(Scalar(ZodImport.Fields(ZodImport.Fields(ownedTop.Single(f=>f.Number==3).Data)[1].Data),3)==1,"Unused level-zero engine keeps the existing server level-one conversion");
Check(ZodImport.Fields(ownedTop.Single(f=>f.Number==4).Data).Count==1,"Only the captured disc is serialized");
Check(Scalar(ZodImport.Fields(ownedTop.Single(f=>f.Number==1).Data),4)==0,"Starter hub guise is cleared when that agent is not live-owned");
Check(Scalar(ZodImport.Fields(cleanTop.Single(f=>f.Number==1).Data),4)==0,"Empty export cannot select an unowned starter hub agent");
var withNorma=JsonNode.Parse(owned);withNorma["characters"].AsArray().Add(JsonNode.Parse("{\"key\":\"Norma\",\"level\":12,\"mindscape\":0}"));
var norma=ZodImport.Convert(withNorma.ToJsonString());
Check(Scalar(ZodImport.Fields(ZodImport.Fields(norma.Save).Single(f=>f.Number==1).Data),4)==1571,"Starter hub guise can remain when that agent really is live-owned");
void Reject(string json,string name){try{ZodImport.Convert(json);}catch(Exception ex)when(ex is InvalidDataException or JsonException){Console.WriteLine("PASS reject "+name);return;}throw new Exception("Accepted invalid "+name);}
Reject("{}","non-ZOD");Reject("{","malformed JSON");Reject(empty.Replace("\"version\":1","\"version\":2"),"unsupported version");Reject(empty.Replace("\"wengines\":[]","\"wrong\":[]"),"missing inventory category");
Reject(owned.Replace("\"location\":\"Phoenix\"","\"location\":\"Hughie\""),"equipped engine owner absent from live characters");
Reject(owned.Replace("\"location\":\"Remielle\"","\"location\":\"Hughie\""),"equipped disc owner absent from live characters");
var duplicate=JsonNode.Parse(owned);duplicate["characters"].AsArray().Add(duplicate["characters"][0].DeepClone());Reject(duplicate.ToJsonString(),"duplicate live character");
Console.WriteLine("PASS owned-only inventory, exact progression, item bindings, empty inventory and incomplete-export rejection");
if(args.Length==2){
 var json=File.ReadAllText(args[0]);using var src=JsonDocument.Parse(json);var r=ZodImport.Convert(json);var top=ZodImport.Fields(r.Save);
 List<List<ZodImport.Field>> Items(int n)=>ZodImport.Fields(top.Single(f=>f.Number==n).Data).Select(f=>ZodImport.Fields(f.Data)).ToList();
 var av=Items(2);var engines=Items(3);var discs=Items(4);Check(av.Count==src.RootElement.GetProperty("characters").GetArrayLength(),"Only the supplied live roster");Check(engines.Count==src.RootElement.GetProperty("wengines").GetArrayLength()&&discs.Count==src.RootElement.GetProperty("discs").GetArrayLength(),"Exact supplied inventory counts");
 ulong Value(List<ZodImport.Field> f,int n)=>f.FirstOrDefault(x=>x.Number==n)?.Value??0;
 Check(engines.Select(x=>Value(x,1)).Distinct().Count()==engines.Count,"Unique engine IDs");Check(discs.Select(x=>Value(x,1)).Distinct().Count()==discs.Count,"Unique disc IDs");
 foreach(var a in av){var wid=Value(a,10);Check(wid==0||(wid>=0x10000&&engines.Any(w=>Value(w,1)+0x10000==wid)),"Valid engine reference");var equipped=a.Where(x=>x.Number==11).ToArray();Check(equipped.Length==6,"Six equipped disc slots");for(int i=0;i<6;i++)if(equipped[i].Value!=0){var d=discs.Single(x=>Value(x,1)+0x20000==equipped[i].Value);Check(Value(d,2)%10==(ulong)i+1,"Correct disc slot");}}
 int index=0;foreach(var w in src.RootElement.GetProperty("wengines").EnumerateArray()){var target=engines[index++];Check(Value(target,3)==(ulong)Math.Max(1,w.GetProperty("level").GetInt32()),"Engine level");Check(Value(target,4)==(ulong)w.GetProperty("modification").GetInt32(),"Modification has no erroneous +1");Check(Value(target,5)==(ulong)w.GetProperty("phase").GetInt32(),"Engine phase");}
 index=0;foreach(var d in src.RootElement.GetProperty("discs").EnumerateArray()){var target=discs[index++];Check(Value(target,3)==(ulong)d.GetProperty("level").GetInt32(),"Disc level");var properties=target.Where(x=>x.Number==5).Select(x=>ZodImport.Fields(x.Data)).ToList();var subs=d.GetProperty("substats").EnumerateArray().Where(s=>s.GetProperty("key").GetString()!="").ToList();Check(properties.Count==1+subs.Count,"No invented substats");for(int i=0;i<subs.Count;i++)Check(Value(properties[i+1],3)==(ulong)subs[i].GetProperty("upgrades").GetInt32(),"Exact captured total rolls");}
 Check(r.AddedCharacters==0,"No characters added beyond live ownership");
 var bad=JsonNode.Parse(json);bad["discs"][0]["mainStatKey"]="invented";Reject(bad.ToJsonString(),"unknown stat");bad=JsonNode.Parse(json);bad["wengines"][1]["location"]=bad["wengines"][0]["location"].GetValue<string>();Reject(bad.ToJsonString(),"duplicate equipped engine");
 File.WriteAllBytes(args[1],r.Save);Console.WriteLine($"PASS supplied ZOD: {av.Count} agents, {discs.Count} discs, {engines.Count} engines; exact roll counts, levels, modification, phases and valid equipment links");
}
