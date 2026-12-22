using LiveMeter;

if (args.Length == 2 && args[0] == "--credit-replay") { OverkillChecks.Replay(args[1]); return; }
OverkillChecks.Run();
Logger344Checks.Run();
Logger345Checks.Run();
Logger350Checks.Run();
Logger351Checks.Run();
Logger353Checks.Run();
if (args.Length == 2 && args[0] == "--353-scores") Logger353Checks.ActualScores(args[1]);
Score352Checks.Run();
if (args.Length == 2 && args[0] == "--352-score") Score352Checks.Actual(args[1]);
if (args.Length == 2 && args[0] == "--351-battle") Logger351Checks.Replay(args[1]);
if (args.Length == 2 && args[0] == "--351-input") Logger351Checks.ReplayInput(args[1]);
if (args.Length == 2 && args[0] == "--345-battle") Logger345Checks.Replay(args[1]);
if (args.Length == 2 && args[0] == "--350-battle") Logger350Checks.Replay(args[1]);
UnsettledChecks.Run();
SunbringerStunChecks.Run();
if (args.Length == 2 && args[0] == "--344-settlement")
{
    if (SettlementScore.Read(File.ReadAllBytes(args[1]), "CNBetaWin3.4.4") != 64750)
        throw new Exception("Actual 3.4.4 completed settlement score differs from 64750");
    Console.WriteLine("PASS actual 3.4.4 completed settlement score: 64750");
    return;
}

var thunderBuff=new Engine();
thunderBuff.Feed("1\t1000\tk\tboss\t100\t0\t0\t0\tKafka_Normal\tKafka_AttackProperty\t0\t\tElectric\t0");
thunderBuff.State("1000\tmodN\tprovider\t\tSuit_Ability_50432400\t\t\t\t\t\t\tBuffModifier_Provider");
thunderBuff.State("1000\tmodN\teffect\t\tSuit_Ability_50432400\t\t\t\t\t\t\tBuffModifier_Effect");
thunderBuff.State("1000\tmodA\tprovider\tk\t\t\t\t1\t-1\t\t\tBuffModifier_Provider");
thunderBuff.State("1000\tmodA\teffect\tk\t\t\t\t1\t-1\t\t\tBuffModifier_Effect");
var thunderRows=thunderBuff.SetUptimes();
if(thunderRows.Count!=1 || thunderRows[0].Part!="ATK +28% while enemy is Shocked" || !thunderRows[0].Active)throw new Exception("Thunder Metal must show one actual ATK buff, not its controller");
thunderBuff.State("2000\tmodD\teffect\tk\t\t\t\t1\t-1\t\t\tBuffModifier_Effect");
if(thunderBuff.SetUptimes().Single().Active)throw new Exception("Thunder Metal provider must not keep the actual buff active");
Console.WriteLine("PASS Thunder Metal actual buff label, hidden controller, effect-driven active state");

// Native modifier names intentionally differ from their stats (e.g. Branch & Blade's ATK-named Crit buff).
foreach(var test in new (int set,string modifier,string label)[]{
    (318,"AddedDamageRatioModifier","Fire DMG +15%"),
    (318,"AddedDamageRatioModifier_Elec","Electric DMG +15%"),
    (318,"AddedDamageRatioModifier_Exsp_01","EX Special/Assist DMG +20% off-field"),
    (318,"AddedDamageRatioModifier_Exsp_02","EX Special/Assist DMG +20% (5 s)"),
    (327,"AddedBaseAttackRatioModifier","Crit Rate +12% (15 s)"),
    (330,"ElementMysteryModifier","AP +45 (8 s)"),
    (330,"EtherDamageModifier","Ether DMG +25% (8 s)"),
    (342,"CritBuff_Low","Crit Rate +8% (DEF 1000-1799)"),
    (343,"__DEFAULT_MODIFIER","Crit Rate +12%; Fire Sheer DMG ignores 16% DEF")})
{
    var e=new Engine();e.State($"1000\tmodN\tm\t\tSuit_Ability_504{test.set}00\t\t\t\t\t\t\t{test.modifier}");
    e.State($"1000\tmodA\tm\ta\t\t\t\t1\t-1\t\t\t{test.modifier}");
    if(e.SetUptimes().Single().Part!=test.label)throw new Exception($"Wrong actual set bonus: {test.set}/{test.modifier}");
}
foreach(var test in new (int set,string modifier)[]{(318,"AddedDamageRatioModifier_Exsp_02_CD"),(327,"ListenerModifier_50432700"),(330,"ListenerModifier_50433000"),(330,"ProtectModifier"),(343,"FutureUnknownModifier")})
{
    var e=new Engine();e.State($"1000\tmodN\tm\t\tSuit_Ability_504{test.set}00\t\t\t\t\t\t\t{test.modifier}");
    e.State($"1000\tmodA\tm\ta\t\t\t\t1\t-1\t\t\t{test.modifier}");
    var rows=e.SetUptimes();
    if(test.modifier=="FutureUnknownModifier") {if(rows.Single().Part!="Unidentified set bonus")throw new Exception("Unknown bonus must not expose internal class names");}
    else if(rows.Count!=0)throw new Exception($"Controller displayed as buff: {test.set}/{test.modifier}");
}
Console.WriteLine("PASS set bonus labels, current parameter values, specific modifier matching, real Crit buff and hidden controllers");

var resultScreenDps=new Engine();
resultScreenDps.Clock("0\t1\tupdate\t0");
resultScreenDps.Feed("1\t1000\tk\tboss\t100\t0\t0\t0\tKafka_Normal\tKafka_AttackProperty\t0\t\tElectric\t0");
resultScreenDps.Clock("11000\t1\tupdate\t11");
var finalDps=resultScreenDps.Damage(recordedClockOnly:true).rows.Single(r=>r.Name=="Team").Dps;
resultScreenDps.State("111000\tztag\tx\t\t\t\t\t\t\t\tEndScreenAnimation");
if(resultScreenDps.Damage(recordedClockOnly:true).rows.Single(r=>r.Name=="Team").Dps!=finalDps)throw new Exception("Result screen callbacks must not dilute DPS after recorded game clock stops");
resultScreenDps.Clock("12000\t1\tupdate\t12");
if(resultScreenDps.Damage(recordedClockOnly:true).rows.Single(r=>r.Name=="Team").Dps>=finalDps)throw new Exception("DPS must still advance with actual game clock");
Console.WriteLine("PASS DPS freezes with stopped game clock despite ongoing result-screen callbacks");

var buffBoundary=new Engine();
if(buffBoundary.LiveBuffsActive)throw new Exception("Buff overlay must wait for combat");
buffBoundary.Feed("1\t1000\tk\tboss\t100\t0\t0\t0\tKafka_Normal\tKafka_AttackProperty\t0\t\tElectric\t0");
if(!buffBoundary.LiveBuffsActive)throw new Exception("Buff overlay must show current fight");
buffBoundary.SetHudCaptureActive(false);
if(buffBoundary.LiveBuffsActive || buffBoundary.Team.Damage!=100)throw new Exception("Battle boundary must clear buff overlay while preserving report stats");
buffBoundary.Reset(newCapture:true);buffBoundary.SetHudCaptureActive(true);
if(buffBoundary.LiveBuffsActive)throw new Exception("Next header-only capture must not show old buffs");
buffBoundary.Feed("1\t2000\tk\tboss\t50\t0\t0\t0\tKafka_Normal\tKafka_AttackProperty\t0\t\tElectric\t0");
if(!buffBoundary.LiveBuffsActive)throw new Exception("Next fight must restore buff overlay");
buffBoundary.Frozen=true;
if(buffBoundary.LiveBuffsActive)throw new Exception("Historical fight must not appear as live buffs");
Console.WriteLine("PASS buff overlay battle boundary, waiting, next fight and historical suppression");

var nativeBuffTimer=new Engine();
nativeBuffTimer.Clock("0\t1\ttick\t0\t\t\t\t\t0");
nativeBuffTimer.State("0\tmodN\tv\t\tSuit_Ability_50433900\t\t\t\t\t\t\tSuit_50433900_DamageUpBuff");
nativeBuffTimer.State("0\tmodA\tv\ta\t\t\t\t1\t1\t\t\tSuit_50433900_DamageUpBuff");
if(nativeBuffTimer.SetUptimes().Single().Remaining!=null)throw new Exception("No native timer means no guessed countdown");
nativeBuffTimer.Clock("1000\t1\ttick\t1\t\t\t\t\t0");
nativeBuffTimer.State("1000\tmodT\tv\ta\t100\t40\t40\t1\t1\t39\t39\tSuit_50433900_DamageUpBuff");
nativeBuffTimer.Clock("11000\t1\ttick\t11\t\t\t\t\t0");
if(nativeBuffTimer.SetUptimes().Single().Remaining!=29)throw new Exception("Native buff timer must count down with game time");
nativeBuffTimer.Clock("12000\t1\ttick\t12\t\t\t\t\t1");
nativeBuffTimer.Clock("22000\t1\ttick\t12\t\t\t\t\t1");
if(nativeBuffTimer.SetUptimes().Single().Remaining!=28)throw new Exception("Native buff timer must freeze during game pause");
nativeBuffTimer.State("22000\tmodT\tv\ta\t100\t40\t40\t0\t1\t40\t28\tSuit_50433900_DamageUpBuff");
nativeBuffTimer.Clock("23000\t1\ttick\t12\t\t\t\t\t0");
nativeBuffTimer.Clock("33000\t1\ttick\t22\t\t\t\t\t0");
if(nativeBuffTimer.SetUptimes().Single().Remaining!=40)throw new Exception("Native timer refresh and stopped state must be respected");
nativeBuffTimer.State("33000\tmodD\tv\ta\t\t\t\t1\t1\t\t\tSuit_50433900_DamageUpBuff");
if(nativeBuffTimer.SetUptimes().Single().Remaining!=null)throw new Exception("Detached buff timer must be cleared");
Console.WriteLine("PASS native buff countdown, unavailable reading, game pause, refresh, stopped timer and detach");

if(args.Length==3 && args[0]=="--set-label-audit")
{
    using var inventory=System.Text.Json.JsonDocument.Parse(File.ReadAllText(args[1]));var output=new List<object>();
    foreach(var item in inventory.RootElement.EnumerateArray())
    {
        string file=item.GetProperty("path").GetString();
        if(!File.ReadLines(file).First().Contains("client=CNBetaWin3.4.3 "))throw new Exception("Wrong client in set audit");
        var setAuditEngine=new Engine();foreach(var line in File.ReadLines(Path.Combine(Path.GetDirectoryName(file),"state.tsv")))setAuditEngine.State(line);
        output.Add(new{folder=Path.GetDirectoryName(file),rows=setAuditEngine.SetUptimes()});
    }
    File.WriteAllText(args[2],System.Text.Json.JsonSerializer.Serialize(output,new System.Text.Json.JsonSerializerOptions{WriteIndented=true}));
    Console.WriteLine($"PASS set labels replayed from {output.Count} verified 3.4.3 captures");return;
}

if(args.Length==3 && args[0]=="--corpus-audit")
{
    // Inspect all moves, including those hidden by team-specific overlay preferences.
    OverlayCatalog.TeamMoves.Clear();
    foreach(var profile in OverlayCatalog.Agents.Values)OverlayCatalog.DefaultMoves[profile.Id]=profile.Major.Select(m=>m.Key).ToHashSet();
    using var inventory=System.Text.Json.JsonDocument.Parse(File.ReadAllText(args[1]));
    var output=new List<object>();int done=0;
    foreach(var item in inventory.RootElement.EnumerateArray())
    {
        string file=item.GetProperty("path").GetString(),client=item.GetProperty("client").GetString();
        if(item.GetProperty("schema").GetString()!="5" || client is not ("CNBetaWin3.4.2" or "CNBetaWin3.4.3" or "CNBetaWin3.4.4"))continue;
        string folder=Path.GetDirectoryName(file);
        try{
            var audit=new Engine();
            foreach(var (name,accept) in new (string,Action<string>)[]{("hits.tsv",audit.HitConfig),("events.tsv",audit.AnimationEvent),("state.tsv",audit.State),("input-live.tsv",audit.State)})
                if(File.Exists(Path.Combine(folder,name)))foreach(var line in File.ReadLines(Path.Combine(folder,name)))accept(line);
            foreach(var line in File.ReadLines(file))audit.Feed(line);
            var counters=audit.Hud().effects.Where(r=>!r.Key.StartsWith("anomaly:")).ToList();
            using var evidence=System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(audit.HudEvidence()));
            var old=new Dictionary<string,int>();var splits=new List<object>();
            foreach(var e in evidence.RootElement.EnumerateArray()){
                var moves=e.GetProperty("skills").EnumerateObject().Select(p=>int.Parse(p.Name)).Where(OverlayCatalog.MajorById.ContainsKey).Select(id=>OverlayCatalog.MajorById[id].Key).Distinct().ToArray();
                foreach(var key in moves)old[key]=old.GetValueOrDefault(key)+1;
                string name=e.GetProperty("name").GetString();
                if(name.EndsWith("_ApplyMod")||name.EndsWith("_BulletTypeDispatcher"))splits.Add(new{name,capture=e.GetProperty("capture").GetDouble(),moves});
            }
            var differences=counters.Where(r=>old.GetValueOrDefault(r.Key)!=(r.Stacks??0)).Select(r=>new{r.Key,r.Agent,r.Label,before=old.GetValueOrDefault(r.Key),after=r.Stacks}).ToList();
            output.Add(new{folder,client,rows=audit.FeedRows,totalDamage=audit.Team.Damage,counters,differences,internalCallbacks=splits});
        }catch(Exception ex){output.Add(new{folder,client,error=ex.ToString()});}
        if(++done%10==0)Console.WriteLine($"Audited {done} compatible captures");
    }
    File.WriteAllText(args[2],System.Text.Json.JsonSerializer.Serialize(output,new System.Text.Json.JsonSerializerOptions{WriteIndented=true}));Console.WriteLine($"Completed {done} compatible captures");return;
}

if(args.Length==3 && args[0]=="--move-audit")
{
    var audit=new Engine();
    foreach(var (file,accept) in new (string,Action<string>)[]{("hits.tsv",audit.HitConfig),("events.tsv",audit.AnimationEvent),("state.tsv",audit.State),("input-live.tsv",audit.State)})
        if(File.Exists(Path.Combine(args[1],file)))foreach(var line in File.ReadLines(Path.Combine(args[1],file)))accept(line);
    foreach(var line in File.ReadLines(Directory.GetFiles(args[1],"damage-result-*.tsv").Single()))audit.Feed(line);
    File.WriteAllText(args[2],System.Text.Json.JsonSerializer.Serialize(new{counters=audit.Hud().effects,evidence=audit.HudEvidence()},new System.Text.Json.JsonSerializerOptions{WriteIndented=true}));return;
}
if(args.Length==3 && args[0]=="--move-audit-tree")
{
    var results=new List<object>();
    foreach(var file in Directory.GetFiles(args[1],"damage-result-*.tsv",SearchOption.AllDirectories).Where(p=>!p.Contains(".diagnostics")))
    {
        string folder=Path.GetDirectoryName(file);var audit=new Engine();
        foreach(var (name,accept) in new (string,Action<string>)[]{("hits.tsv",audit.HitConfig),("events.tsv",audit.AnimationEvent),("state.tsv",audit.State),("input-live.tsv",audit.State)})
            if(File.Exists(Path.Combine(folder,name)))foreach(var line in File.ReadLines(Path.Combine(folder,name)))accept(line);
        foreach(var line in File.ReadLines(file))audit.Feed(line);
        results.Add(new{folder,counters=audit.Hud().effects,evidence=audit.HudEvidence()});
    }
    File.WriteAllText(args[2],System.Text.Json.JsonSerializer.Serialize(results));return;
}

var pyroisSequence=new CombatHud();pyroisSequence.Event("elapsed_ms\towner\ttrigger\tname");
for(int n=0;n<2;n++){
    int ms=1000+n*7000;
    pyroisSequence.Event($"{ms}\tp\t1\tPyrois_Normal");pyroisSequence.Hit("Pyrois","p","boss","",1551006,"",ms/1000.0+.1,"start"+n);
    pyroisSequence.Event($"{ms+900}\tp\t0\tPyrois_EnhanceNormal03_BulletTypeDispatcher");pyroisSequence.Hit("Pyrois","p","boss","",1551006,"",ms/1000.0+1,"bullet"+n);
    pyroisSequence.Event($"{ms+1500}\tp\t1\tPyrois_Normal");
    pyroisSequence.Hit("Pyrois","p","boss","",1551006,"",ms/1000.0+1.6,"tail"+n);
    pyroisSequence.Hit("Pyrois","p","boss","",1551007,"",ms/1000.0+1.9,"finish"+n);
}
if(pyroisSequence.Effects(t=>t,20,_=>"").Single(r=>r.Label=="Celestial Light").Stacks!=2)throw new Exception("Celestial Light stages split one sequence");
Console.WriteLine("PASS Pyrois full EBA sequences group start, dispatcher, trailing hits and finisher once each");
var normaPhases=new CombatHud();normaPhases.Event("elapsed_ms\towner\ttrigger\tname");
var normaDefaults=OverlayCatalog.DefaultMoves[1571];OverlayCatalog.DefaultMoves[1571]=new(){"1571:Ultimate: Doctrine of Superior Firepower"};
try{
    for(int n=0;n<2;n++){
        int ms=1000+n*10000;normaPhases.Event($"{ms}\tn\t1\tNorma_ExQTE");
        normaPhases.Event($"{ms}\tn\t1\tNorma_ExQTE_Bullet_01");
        for(int phase=0;phase<4;phase++){
            normaPhases.Event($"{ms+200+phase*100}\tn\t0\tNorma_ExQTE_Bullet_{phase+4:00}");
            normaPhases.Hit("Norma","n","boss","",1571019,"",(ms+210+phase*100)/1000.0,$"norma{n}-{phase}");
        }
    }
    if(normaPhases.Effects(t=>t,30,_=>"").Single(r=>r.Label=="Doctrine of Superior Firepower").Stacks!=2)throw new Exception("Ultimate bullet phases counted as separate casts");
}finally{OverlayCatalog.DefaultMoves[1571]=normaDefaults;}
Console.WriteLine("PASS Norma Ultimate bullet phases count once per root activation, separate Ultimates remain separate");
int majorCoverage=0;
// Hughie's EX variants share one right-pane counter, while the left input feed
// retains the exact move and its held-input semantics.
var hughieEx = OverlayCatalog.Agents[1691].Major.Single(m=>m.Icon=="EX");
int[] hughieExIds = {1691012,1691013,1691004,1691005,1691006,1691007,1691025,1691008};
if(hughieEx.Label!="EX Special Attack" || !hughieEx.Ids.Order().SequenceEqual(hughieExIds.Order()))
    throw new Exception("Hughie EX variants must share one complete counter");
var hughieCombined=new CombatHud();hughieCombined.Event("elapsed_ms\towner\ttrigger\tname");
hughieCombined.Event("1000\th\t1\tHugie_Normal");
foreach(int id in hughieExIds)hughieCombined.Hit("Hughie","h","boss","",id,"",1.1,"hughie-first-"+id);
hughieCombined.Event("1200\th\t0\tHugie_ApplyMod");
hughieCombined.Hit("Hughie","h","other","",1691008,"",1.3,"hughie-callback");
var hughieRows=hughieCombined.Effects(t=>t,5,_=>"");
if(hughieRows.Count!=1 || hughieRows[0].Stacks!=1)throw new Exception("EX variants or targets duplicate the same activation");
hughieCombined.Event("2000\th\t1\tHugie_Normal");
hughieCombined.Hit("Hughie","h","boss","",1691013,"",2.1,"hughie-second");
hughieCombined.Event("3000\th\t1\tHugie_QTE");
hughieCombined.Hit("Hughie","h","boss","",1691016,"",3.1,"hughie-chain");
hughieCombined.Event("4000\th\t1\tHugie_ExQTE");
hughieCombined.Hit("Hughie","h","boss","",1691017,"",4.1,"hughie-ultimate");
hughieRows=hughieCombined.Effects(t=>t,5,_=>"");
if(hughieRows.Count!=3 || hughieRows.Single(r=>r.Key==hughieEx.Key).Stacks!=2 ||
   hughieRows.Single(r=>r.Label=="Chain Attack").Stacks!=1 || hughieRows.Single(r=>r.Label=="Ultimate").Stacks!=1)
    throw new Exception("Combined EX must preserve independent activations, Chain and Ultimate");
if(OverlayCatalog.Skills[1691004].Name!="EX Special Attack: Aerial ALT Attack" || !OverlayCatalog.Skills[1691007].Hold)
    throw new Exception("Combining counters changed action-input detail");
Console.WriteLine("PASS Hughie combined EX counter: all eight IDs, activation/target dedup, independent uses and separate Chain/Ultimate; input details preserved");
var customBasic=OverlayCatalog.AvailableCounters.Values.Single(m=>m.Key.StartsWith("1691:custom:")&&m.Name=="Basic Attack");
var customHud=new CombatHud();customHud.Event("elapsed_ms\towner\ttrigger\tname");customHud.Event("1000\th\t1\tHugie_Normal");
customHud.Hit("Hughie","h","boss","",1691001,"",1.1,"custom-basic-1");customHud.Hit("Hughie","h","other","",1691002,"",1.2,"custom-basic-2");
if(customHud.Effects(t=>t,2,_=>"").Any(r=>r.Key==customBasic.Key))throw new Exception("Unselected extra skill leaked into defaults");
customHud.ConfigureCounters(new[]{customBasic.Key});
if(customHud.Effects(t=>t,2,_=>"").Single(r=>r.Key==customBasic.Key).Stacks!=1)throw new Exception("User-selected basic counter lost activation/AoE dedup");
customHud.ConfigureCounters(Array.Empty<string>());
if(customHud.Effects(t=>t,2,_=>"").Any(r=>r.Key==customBasic.Key))throw new Exception("Removed extra skill still appears");
var parryCounter=OverlayCatalog.AvailableCounters.Values.Single(m=>m.Ids.Contains(1691019)&&m.Name=="Defensive Assist");
var extraParryHud=new CombatHud();extraParryHud.ConfigureCounters(new[]{parryCounter.Key});
extraParryHud.State(new[]{"500","identity_live","h","0","","1691","","","","","",""});
extraParryHud.State(new[]{"1000","parry_live","h","other","","50","","","","","","switchtype=0"});
if(extraParryHud.Effects(t=>t,2,_=>"").Single(r=>r.Key==parryCounter.Key).Stacks!=1)throw new Exception("Explicit nondamaging assist counter was not counted");
var historyHud=new CombatHud();historyHud.State(new[]{"1000","action_live","h","0","","-1","","","","","","Hugie_Normal"});
historyHud.State(new[]{"3000","action_live","h","0","","-1","","","","","","Hugie_ExSp"});
if(historyHud.Actions(t=>t,5.5).Count!=1||historyHud.Actions(t=>t,5.5,20,10).Count!=2||historyHud.Actions(t=>t,5.5,1,10).Count!=1)
    throw new Exception("Action history settings changed defaults or failed to cap/extend history");
var ceceKeys=OverlayCatalog.MovesForTeam(new[]{1061,1481,1671});
if(!ceceKeys.Contains("1671:Synergy Basic Attack")||ceceKeys.Contains("1671:EX Special Attack 01"))throw new Exception("Cecilia exact-team damage ranking not used");
if(OverlayCatalog.MovesForTeam(new[]{1621,1631,1671}).Any(k=>k.StartsWith("1671:")))throw new Exception("Cecilia support damage below5% was promoted to a default");
if(OverlayCatalog.Skills.ContainsKey(1671013))throw new Exception("Unidentified Cecilia callback was guessed");
Console.WriteLine("PASS opt-in individual skill counters, deselection/cache invalidation, activation dedup and 3.5.1 Cecilia exact-team ranking with unknown ID left unmapped");
foreach(var profile in OverlayCatalog.Agents.Values)
foreach(var move in profile.Major.Where(m=>m.Ids.Any(OverlayCatalog.Skills.ContainsKey)))
{
    var defaults=OverlayCatalog.DefaultMoves[profile.Id];OverlayCatalog.DefaultMoves[profile.Id]=new(){move.Key};
    try{
        int id=move.Ids.First(OverlayCatalog.Skills.ContainsKey);string alias=OverlayCatalog.AnimatorAliases.First(p=>p.Value==profile.Id).Key;
        var check=new CombatHud();check.Event("elapsed_ms\towner\ttrigger\tname");
        check.Event($"1000\ta\t1\t{alias}_Normal");check.Hit(profile.Name,"a","boss","",id,"",1.1,"first");
        check.Event($"1200\ta\t0\t{alias}_ApplyMod");check.Hit(profile.Name,"a","other","",id,"",1.3,"internal");
        if(check.Effects(t=>t,5,_=>"").Single(r=>r.Key==move.Key).Stacks!=1)throw new Exception("Internal callback inflated "+move.Key);
        check.Event($"2000\ta\t1\t{alias}_Normal");check.Hit(profile.Name,"a","boss","",id,"",2.1,"second");
        if(check.Effects(t=>t,5,_=>"").Single(r=>r.Key==move.Key).Stacks!=2)throw new Exception("Independent use collapsed "+move.Key);
        majorCoverage++;
    }finally{OverlayCatalog.DefaultMoves[profile.Id]=defaults;}
}
Console.WriteLine($"PASS all {majorCoverage} catalogued major moves: internal callbacks do not add uses; distinct inputs remain separate");

static void Equal(double actual, double expected, string label)
{
    if (Math.Abs(actual - expected) > 1e-8) throw new Exception($"{label}: {actual} != {expected}");
}
if(args.Length==2 && args[0]=="--alice-replay")
{
    var aliceReplay=new Engine();
    foreach(var line in SharedLines(Path.Combine(args[1],"state.tsv")))aliceReplay.State(line);
    foreach(var line in SharedLines(Directory.GetFiles(args[1],"damage-result-*.tsv").Single()))aliceReplay.Feed(line);
    int count=aliceReplay.Hud().effects.Where(r=>r.Label=="Assault").Sum(r=>r.Stacks??0);
    if(count!=1)throw new Exception($"Alice Battle49 expected1 real Assault, got{count}");
    Console.WriteLine($"PASS Alice Battle49: Assault={count}; total damage={aliceReplay.Team.Damage:R}");return;
}
// Native tags captured in Alice Battle49: one Assault and ten passive ticks.
var aliceTicks=new Engine();
aliceTicks.Feed("1\t12906\ta\tboss\t520507\t0\t0\t0\tPlayer_ElementAbnormalBuff\t\t0\tBuff|Strike\tPhysical\t0");
for(int n=0;n<10;n++)aliceTicks.Feed($"{n+2}\t{13875+n*953}\ta\tboss\t13013\t0\t0\t0\tPlayer_ElementAbnormalBuff\t\t0\tBuff|Strike|Alice_TriggerBuffAttack|ExtraElementAbnormalAttack\tPhysical\t0");
if(aliceTicks.Hud().effects.Single(r=>r.Label=="Assault").Stacks!=1)throw new Exception("Alice passive ticks counted as Assault");
Equal(aliceTicks.Team.Damage,650637,"Alice passive damage preserved");
aliceTicks.Feed("20\t25000\ta\tboss\t500000\t0\t0\t0\tPlayer_ElementAbnormalBuff\t\t0\tBuff|Strike\tPhysical\t0");
if(aliceTicks.Hud().effects.Single(r=>r.Label=="Assault").Stacks!=2)throw new Exception("Subsequent real Assault lost");
Console.WriteLine("PASS Alice passive ticks excluded, damage preserved, subsequent Assault counted");
if(args.Length==2 && args[0]=="--hud-bench")
{
    var bench=new Engine();bench.LoadClock(args[1]);
    foreach(var (file,accept) in new (string,Action<string>)[]{("hits.tsv",bench.HitConfig),("events.tsv",bench.AnimationEvent),("state.tsv",bench.State)})
      foreach(var line in File.ReadLines(Path.Combine(args[1],file)))accept(line);
    var result=Directory.GetFiles(args[1],"damage-result-*.tsv").Single();
    foreach(var line in File.ReadLines(result))bench.Feed(line);
    var samples=new List<double>();
    for(int n=0;n<30;n++) {
      bench.AnimationEvent($"{1000000+n*1000}\tunused\t1\tchanged");
      // Restore real event header for the synthetic revision mutation.
      bench.AnimationEvent("elapsed_ms\towner\ttrigger\tname");bench.AnimationEvent($"{2000000+n*1000}\tunused\t1\tchanged");
      var watch=System.Diagnostics.Stopwatch.StartNew();bench.Hud();samples.Add(watch.Elapsed.TotalMilliseconds);
    }
    Console.WriteLine($"rows={bench.FeedRows} HUD rebuild median={samples.Order().ElementAt(15):F3}ms max={samples.Max():F3}ms");return;
}
static IEnumerable<string> SharedLines(string path)
{
    using var input=new StreamReader(new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete));
    while(input.ReadLine() is {} line)yield return line;
}
if(args.Length==2 && args[0]=="--polarity-replay")
{
    int normal=0,polarity=0,other=0;
    foreach(var file in Directory.GetFiles(args[1],"damage-result-*.tsv",SearchOption.AllDirectories))
    {
        var decoder=new ResultFeed();var hud=new Engine();int expected=0;
        foreach(var line in SharedLines(file))
        {
            var decoded=decoder.Normalize(line);if(decoded==null || decoded.StartsWith("#"))continue;
            var f=decoded.Split('\t');if(f.Length<14)continue;
            if(f[11].Split('|').Contains("Disorder"))
            {
                if(f[13]=="1"){expected++;polarity++;}else if(f[13]=="0")normal++;else other++;
            }
            hud.Feed(decoded);
        }
        int actual=hud.Hud().effects.Where(r=>r.Icon=="Polarity").Sum(r=>r.Stacks??0);
        if(actual!=expected)throw new Exception($"Raw replay Polarity mismatch {file}: {expected}/{actual}");
        if(hud.Hud().effects.Any(r=>r.Icon.StartsWith("Disorder:") && r.Icon.Contains("Wind")))throw new Exception("Raw replay fabricated Wind pair");
    }
    if(polarity==0)throw new Exception("Replay has no real Polarity events");
    Console.WriteLine($"PASS raw native captures: Polarity={polarity}, ordinary={normal}, other forced={other}; exact P totals and no Wind pairs");return;
}
if(args.Length==4 && args[0]=="--input-replay")
{
    var output=new List<object>();
    foreach(var cutoff in args[2].Split(',').Select(v=>double.Parse(v,System.Globalization.CultureInfo.InvariantCulture)))
    {
        var h=new CombatHud();
        void Read(string name,Action<string> accept)
        {
            string path=Path.Combine(args[1],name);if(!File.Exists(path))return;
            foreach(var line in SharedLines(path))
            {var f=line.Split('\t');if(f[0]=="elapsed_ms" || double.TryParse(f[0],out var t) && t<=cutoff*1000)accept(line);}
        }
        Read("events.tsv",h.Event);Read("hits.tsv",h.Config);Read("state.tsv",line=>h.State(line.Split('\t')));Read("input-live.tsv",line=>h.State(line.Split('\t')));
        var decoder=new ResultFeed();
        foreach(var file in Directory.GetFiles(args[1],"damage-result-*.tsv"))foreach(var line in SharedLines(file))
        {
            var normalized=decoder.Normalize(line);if(normalized==null)continue;var f=normalized.Split('\t');
            if(f.Length<14 || !double.TryParse(f[1],out double ms) || ms>cutoff*1000)continue;
            h.Hit("",f[2],f[3],f[9],int.Parse(f[10]),f[11],ms/1000,f[0],f[12],double.Parse(f[13],System.Globalization.CultureInfo.InvariantCulture));
        }
        output.Add(new{time=cutoff,actions=h.Actions(t=>t,cutoff)});
    }
    File.WriteAllText(args[3],System.Text.Json.JsonSerializer.Serialize(output,new System.Text.Json.JsonSerializerOptions{WriteIndented=true}));return;
}
var engine = new Engine();
// Each important move is counted once per animator activation, not once per hit or target.
var hudCheck = new CombatHud();
hudCheck.Event("elapsed_ms\towner\ttrigger\tname");
hudCheck.Event("1000\t0x1\t1\tRemielleOrigin_Finish_Ex_AirState");
for (int i=0;i<8;i++) hudCheck.Hit("Remielle","0x1",i%2==0?"boss":"add","",1581015,"",1+i*.03,"entry-a"+i);
List<OverlayFeed.Row> HudRows() => hudCheck.Effects(t=>t,10,_=>"");
Equal(HudRows().Single(r=>r.Key=="1581:entry").Stacks.Value,1,"multi-hit/multi-target entry is one activation");
hudCheck.Event("2000\t0x1\t1\tRemielleOrigin_Finish_Ex_AirState");
hudCheck.Hit("Remielle","0x1","boss","",1581015,"",2.1,"entry-b");
Equal(HudRows().Single(r=>r.Key=="1581:entry").Stacks.Value,2,"second entry activation");
hudCheck.Event("2500\t0x2\t1\tMiyabi_Burst");
foreach(int id in new[]{1091027,1091028,1091029})hudCheck.Hit("Miyabi","0x2","boss","",id,"",2.6,"eba"+id);
Equal(HudRows().Single(r=>r.Key=="1091:eba").Stacks.Value,1,"EBA charge and damage parts counted once");
hudCheck.Hit("Miyabi","0x2","boss","",1091029,"",2.6,"eba1091029");
Equal(HudRows().Single(r=>r.Key=="1091:eba").Stacks.Value,1,"duplicate result not counted twice");
string[] ProcAttach(int ms,string id) => new[]{ms.ToString(),"modA",id,"boss","","","","0","0","","","AbnormalBuff_9"};
hudCheck.State(ProcAttach(3000,"0xb"));
hudCheck.Hit("Phoenix","0x3","boss","",0,"Buff|Burn",3.01,"burn1");
hudCheck.Hit("Phoenix","0x3","boss","",0,"Buff|Burn",3.1,"burn2");
hudCheck.Hit("Phoenix","0x3","boss","",0,"Buff|Burn",5.0,"burn3");
Equal(HudRows().Single(r=>r.Label=="Burn").Stacks.Value,1,"DoT ticks do not become extra procs");
hudCheck.State(ProcAttach(6000,"0xc"));
hudCheck.Hit("Phoenix","0x3","boss","",0,"Buff|Burn",6.0,"base");
hudCheck.Hit("Velina","0x4","boss","",0,"Buff|Catalysis",6.0,"vortex","Fire");
hudCheck.Hit("Velina","0x4","boss","",0,"Buff|Wind|Abloom",6.01,"abloom");
Equal(HudRows().Single(r=>r.Label=="Burn").Stacks.Value,1,"Vortex replaces the same trigger's base proc");
Equal(HudRows().Single(r=>r.Label=="Vortex").Stacks.Value,1,"Vortex is counted");
Equal(HudRows().Single(r=>r.Label=="Abloom").Stacks.Value,1,"independent Abloom is not suppressed by Vortex");
if(HudRows().Single(r=>r.Label=="Vortex").Icon!="Vortex:Fire")throw new Exception("Vortex must use recorded triggering damage element, not Velina's agent element");
hudCheck.State(ProcAttach(7000,"0xd"));
hudCheck.Hit("Velina","0x4","boss","",0,"Buff|Catalysis",7.0,"vortex-electric","Electric");
Equal(HudRows().Count(r=>r.Label=="Vortex"),2,"different Vortex elements retain separate counters");
if(HudRows().Any(r=>r.Stacks<=0))throw new Exception("Zero counter displayed");
if(hudCheck.Actions(t=>t,2.7).Any(r=>r.Label!=CombatHud.InputLabel(r.Icon)))throw new Exception("Skill name shown instead of input name");
if(CombatHud.InputLabel("EX")!="EX Special Attack" || CombatHud.InputLabel("Hold")!="Basic Attack" || CombatHud.InputLabel("Switch")!="Switch")throw new Exception("Input labels incorrect");
var holdHud=new CombatHud();
holdHud.Event("elapsed_ms\towner\ttrigger\tname");
holdHud.Event("1000\tyu\t1\tcharge");
holdHud.Hit("Nangong Yu","yu","boss","",1511004,"",1.1,"yu-charge");
var yuHold=holdHud.Actions(t=>t,1.2).Single();
if(!yuHold.Held || yuHold.Icon!="Normal" || yuHold.Label!="Basic Attack")throw new Exception("Nangong Yu charged attack lacks Basic Attack Hold");
holdHud.Event("2000\tyu\t1\tnormal");holdHud.Hit("Nangong Yu","yu","boss","",1511001,"",2.1,"yu-tap");
if(holdHud.Actions(t=>t,2.2).First().Held)throw new Exception("Nangong Yu normal attack incorrectly marked Hold");
foreach(var id in new[]{1591015,1331013,1271013})
 if(OverlayCatalog.Skills[id].Hold || OverlayCatalog.Skills[id].Icon!="Chain")throw new Exception("A held follow-up was misread as the Chain Attack's own input");
if(OverlayCatalog.Skills[1641023].Hold || OverlayCatalog.Skills[1051011].Hold)throw new Exception("Optional hold falsely labelled mandatory");
if(OverlayCatalog.Skills[1631005].InputMode!="automatic")throw new Exception("Automatic counter read as held follow-up");
if(OverlayCatalog.Skills[1011009].Icon!="Normal")throw new Exception("Dodge Counter should show its actual Normal input");
if(OverlayCatalog.Skills[1331006].InputMode!="direct" || OverlayCatalog.Skills[1331006].Icon!="Normal")throw new Exception("Vivian official input diagram not applied");
if(OverlayCatalog.Skills[1591007].Hold || OverlayCatalog.Skills[1591007].HoldMode!="conditional")throw new Exception("Sigrid block alternative falsely always held");
if(OverlayCatalog.Skills[1611015].InputMode!="automatic")throw new Exception("Claret historical Maim damage mislabelled as input");
if(OverlayCatalog.Skills.Values.Any(s=>s.InputMode is not ("direct" or "automatic")))throw new Exception("Unaudited input classification remains");
var passiveHud=new CombatHud();passiveHud.Event("elapsed_ms\towner\ttrigger\tname");passiveHud.Event("1000\tvelina\t1\tcyclone");passiveHud.Hit("Velina","velina","boss","",1561007,"",1.1,"auto");
if(passiveHud.Actions(t=>t,1.2).Count!=0)throw new Exception("Cyclone tick displayed as button input");
if(!OverlayCatalog.Skills[1391010].Hold || OverlayCatalog.Skills[1391022].InputMode!="automatic")throw new Exception("Jufufu spinning hold/release distinction lost");
if(!OverlayCatalog.Skills[1091027].Hold)throw new Exception("Miyabi EBA hold missing");
var disorderHud=new CombatHud();
disorderHud.State(ProcAttach(1000,"incoming"));
disorderHud.Hit("Nicole","nicole","boss","",0,"Buff|Erosion",1.0,"new-ether","Ether");
disorderHud.Hit("Burnice","burnice","boss","",0,"Buff|Disorder|Burn",1.01,"disorder-fire","Fire");
var dis=disorderHud.Effects(t=>t,2,_=>"").Single(r=>r.Label=="Disorder");
if(dis.Icon!="Disorder:Fire/Ether")throw new Exception("Disorder pair not joined to native anomaly proc");
var unknownDisorder=new CombatHud();
unknownDisorder.Hit("Yu","yu","boss","",0,"Buff|Disorder",2,"forced","Ether");
unknownDisorder.Hit("Other","other","boss","",0,"AttackNormal",2,"unrelated-fire","Fire");
unknownDisorder.Hit("Yu","yu","boss","",0,"Buff|Disorder",3,"no-element","");
var unknownRows=unknownDisorder.Effects(t=>t,4,_=>"");
if(unknownRows.Any(r=>r.Label=="Disorder"))throw new Exception("Disorder with unknown element must be hidden");

// Polarity is a native attack mode shared across agents, not a damage-element pair.
foreach(var agent in OverlayCatalog.Agents.Values)
{
    var polarity=new CombatHud();
    polarity.State(ProcAttach(1000,"ether"));
    polarity.Hit("Nicole","n","boss","",0,"Buff|Erosion",1,"ether","Ether");
    polarity.Hit(agent.Name,"a","boss","",0,"Buff|Disorder",1.01,"polarity","Wind",1);
    var row=polarity.Effects(t=>t,2,_=>"").Single(r=>r.Label=="Polarity Disorder");
    if(row.Icon!="Polarity" || row.Stacks!=1 || polarity.Effects(t=>t,2,_=>"").Any(r=>r.Label=="Disorder"))throw new Exception("Polarity paired with an element: "+agent.Name);
}
foreach(var (outgoing,incoming) in new[]{("Wind","Ether"),("Ether","Wind")})
{
    var invalidPair=new CombatHud();invalidPair.State(ProcAttach(1000,"incoming"));
    invalidPair.Hit("A","a","boss","",0,incoming=="Wind"?"Buff|Wind":"Buff|Erosion",1,"incoming",incoming);
    invalidPair.Hit("B","b","boss","",0,"Buff|Disorder",1.01,"outgoing",outgoing);
    if(invalidPair.Effects(t=>t,2,_=>"").Any(r=>r.Label=="Disorder"))throw new Exception("Invalid Wind Disorder pair displayed");
}
var unknownForced=new CombatHud();unknownForced.State(ProcAttach(1000,"incoming"));
unknownForced.Hit("A","a","boss","",0,"Buff|Erosion",1,"incoming","Ether");
unknownForced.Hit("B","b","boss","",0,"Buff|Disorder",1.01,"special","Fire",3);
if(unknownForced.Effects(t=>t,2,_=>"").Any(r=>r.Label.Contains("Disorder")))throw new Exception("Unknown forced mode fabricated a pair or Polarity");
Console.WriteLine("PASS: all67 agent identities share native Polarity P classification; ordinary Wind pairs and unknown forced modes never produce guessed badges");

var actualTeam=OverlayCatalog.MovesForTeam(new[]{1581,1641,1411});
if(actualTeam.Any(k=>k.StartsWith("1411:")))throw new Exception("Yuzuha tiny team damage incorrectly selected");
if(!actualTeam.Contains("1581:entry"))throw new Exception("Explicit requested Remielle signature counter lost");
if(OverlayCatalog.DefaultMoves[1411].Count!=0)throw new Exception("Fallback still uses Yuzuha personal damage denominator");
var instantHud=new CombatHud();instantHud.Event("elapsed_ms\towner\ttrigger\tname");instantHud.Event("1000\tyu\t1\tNangongYu_Normal");
if(instantHud.Actions(t=>t,1.01).Single().Label!="Basic Attack")throw new Exception("Basic attack waits for damage instead of named start event");
if(instantHud.Effects(t=>t,1.01,_=>"").Count!=0)throw new Exception("Early action fabricated damage-backed counters");
instantHud.Config("elapsed_ms\targ2\tskillId");instantHud.Config("1050\tyu\t1511004");
if(!instantHud.Actions(t=>t,1.06).Single().Held)throw new Exception("Skill config should refine Hold before damage result");
if(instantHud.Effects(t=>t,1.06,_=>"").Count!=0)throw new Exception("Metadata hint fabricated move counts");
instantHud.Event("1100\tyu\t1\t");instantHud.Hit("Nangong Yu","yu","boss","",1511004,"",1.15,"early-hit");
var instantRows=instantHud.Actions(t=>t,1.2);
if(instantRows.Count!=1 || !instantRows[0].Held)throw new Exception("Confirmed hit duplicated early input or failed to refine Hold");
instantHud.Event("1300\tenemy\t1\tMonster_Test_Normal");
if(instantHud.Actions(t=>t,1.4).Count!=1)throw new Exception("Enemy event rendered as player input");
var autoStart=new CombatHud();autoStart.Event("elapsed_ms\towner\ttrigger\tname");autoStart.Event("1000\tvelina\t1\tVelina_ExSp");autoStart.Config("elapsed_ms\targ2\tskillId");autoStart.Config("1050\tvelina\t1561007");
if(autoStart.Actions(t=>t,1.1).Count!=0)throw new Exception("Automatic config must cancel speculative input row");
var pausedHud=hudCheck.Actions(t=>t,2.7);var pausedHudAgain=hudCheck.Actions(t=>t,2.7);
if(!pausedHud.SequenceEqual(pausedHudAgain))throw new Exception("HUD moves while recorded game time is paused");
Equal(OverlayCatalog.Agents.Count,67,"wiki profile coverage");
if(hudCheck.Actions(t=>t,2.7).Any(r=>r.Icon.Length==0))throw new Exception("Action input icon missing");
hudCheck.Clear();Equal(HudRows().Count,0,"counter reset between fights");
Console.WriteLine("PASS: 67 roster profiles; activation counts, multi-hit/AoE, Miyabi EBA, duplicate results, native DoT procs, Vortex substitution, independent Abloom, pause, input icons, reset");
void Clock(int ms, double world) => engine.Clock($"{ms}\t1\tupdate\t{world}\t0\t1\t1\t0\t0\t0.1");
void Hit(int ms) => engine.Feed($"1\t{ms}\t0x1\t0x2\t100\t0\t1\t0\tRemielle_Normal01\tRemielle_Normal01_AttackProperty");
Clock(0, 0); Clock(1000, 1); Hit(1000); Clock(2000, 2); Hit(2000);
var before = engine.Damage();
Equal(before.fight, 1, "active fight duration");
Equal(before.rows.Single(r => r.Name == "Team").Dps, 200, "DPS before pause");
Clock(22000, 2); // Twenty wall-clock seconds elapsed, zero simulation seconds.
Thread.Sleep(30); // Reader/UI wall time alone must never alter this snapshot.
var paused = engine.Damage();
Equal(paused.now, before.now, "paused clock");
Equal(paused.fight, before.fight, "paused denominator");
Equal(paused.rows.Single(r => r.Name == "Team").Dps, 200, "paused DPS");
Equal(paused.rows.Single(r => r.Name == "Team").RollDps, 200, "paused rolling DPS");
Clock(23000, 3); Hit(23000);
var resumed = engine.Damage();
Equal(resumed.fight, 2, "resume excludes pause gap");
Equal(resumed.rows.Single(r => r.Name == "Team").Dps, 150, "resumed DPS");
Equal(resumed.rows.Single(r => r.Name == "Team").RollDps, 150, "rolling window retains paused hits");
var map = new BattleClock();
map.Feed("0\t1\tawake\t999");
if (map.Available) throw new Exception("Stale Awake sample accepted");
map.Feed("0\t1\tupdate\t0"); map.Feed("1000\t0.5\tupdate\t0.5");
Equal(map.Map(0.5), 0.25, "slow motion interpolation");
map.Feed("1100\t1\tupdate\t0.1"); Equal(map.Latest, 0.5, "clock cannot reverse");
engine.Reset(); Equal(engine.Now(), 0, "reset clears battle clock");
Console.WriteLine("PASS: paused and resumed DPS, rolling window, slow motion, stale Awake, monotonic clock, reset");

// A growing hit file can flush before its clock file; samples must not permanently compress hits.
var delayed = new Engine();
void C(Engine e,int ms,double world) => e.Clock($"{ms}\t1\tupdate\t{world}\t0\t1\t1\t0\t0\t0.1");
void H(Engine e,int ms) => e.Feed($"1\t{ms}\t0x1\t0x2\t100\t0\t1\t0\tRemielle_Normal01\tRemielle_Normal01_AttackProperty");
C(delayed,0,0); C(delayed,1000,1); H(delayed,1000); H(delayed,3000); H(delayed,11000);
C(delayed,11000,11);
var replay = new Engine(); C(replay,0,0); C(replay,1000,1); C(replay,11000,11);
H(replay,1000); H(replay,3000); H(replay,11000);
Equal(delayed.Damage().fight,10,"late clock sample preserves full combat duration");
Equal(delayed.Damage().rows.Single(r=>r.Name=="Team").Dps,30,"late clock DPS");
Equal(delayed.Damage().rows.Single(r=>r.Name=="Team").Dps,replay.Damage().rows.Single(r=>r.Name=="Team").Dps,"live and replay average agree");
Equal(delayed.Damage().rows.Single(r=>r.Name=="Team").RollDps,replay.Damage().rows.Single(r=>r.Name=="Team").RollDps,"live and replay rolling agree");
C(delayed,31000,11); Equal(delayed.Damage().fight,10,"pause after delayed flush");
var historyFolder = Path.Combine(Path.GetTempPath(),"livemeter-history-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(historyFolder);
try {
 var current=Path.Combine(historyFolder,"damage-result.tsv");
 if(BattleFiles.ListInHistory(current,current)) throw new Exception("unfinished live battle listed as completed");
 File.WriteAllText(Path.Combine(historyFolder,"combat-log.json"),"{}");
 if(!BattleFiles.ListInHistory(current,current)) throw new Exception("latest completed battle hidden from history");
 if(!BattleFiles.ListInHistory(current,current+".next")) throw new Exception("previous battle hidden from history");
} finally { File.Delete(Path.Combine(historyFolder,"combat-log.json")); Directory.Delete(historyFolder); }
Console.WriteLine("PASS: delayed clock streaming equals replay, full combat duration, pause, latest completed history");

var legacy = new Engine(); H(legacy,1000); H(legacy,2000); H(legacy,12000);
Equal(legacy.Damage().fight,1,"legacy idle-gap fallback remains available");
var frozen = new Engine { Frozen = true }; C(frozen,0,0); C(frozen,11000,11); H(frozen,1000); H(frozen,3000);
Equal(frozen.Damage().fight,2,"finished battle stops at last captured damage");
Console.WriteLine("PASS: legacy clock fallback and finished-battle clock");

var sparse = new Engine(); C(sparse,0,0); C(sparse,1000,1); H(sparse,1000); H(sparse,11000);
Equal(sparse.Damage().now,11,"captured hits advance sparse clock");
Equal(sparse.Damage().fight,10,"sparse clock full duration");
Equal(sparse.Damage().rows.Single(r=>r.Name=="Team").Dps,20,"sparse clock DPS");
sparse.State("12000\tprop\t0x1\t0x1\t0\t0\t0\t0\t0\t0\t0\tvalue");
Equal(sparse.Damage().now,12,"captured state advances time between attacks");
sparse.Clock("12000\t1\tupdate\t12\t100\t1\t1\t0\t1\t0.1");
sparse.State("32000\tprop\t0x1\t0x1\t0\t0\t0\t0\t0\t0\t0\tvalue");
Equal(sparse.Damage().now,12,"pause state stops projected game events");
sparse.Clock("32000\t1\tupdate\t32\t101\t1\t1\t0\t0\t0.1");
sparse.State("33000\tprop\t0x1\t0x1\t0\t0\t0\t0\t0\t0\t0\tvalue");
Equal(sparse.Damage().now,13,"resume excludes world integration during pause");
Thread.Sleep(30); Equal(sparse.Damage().now,13,"PC time still cannot advance game clock");
Console.WriteLine("PASS: sparse samples, continuous event updates, explicit pause and resume, no PC clock");

// Shared export contract: only level/max/enabled; disabled Potential uses level 0.
static PotentialLoadout ReadPotential(string json)
{
    using var document = System.Text.Json.JsonDocument.Parse(json);
    return PotentialLoadout.Read(document.RootElement);
}
var potential = ReadPotential("{\"potential\":{\"level\":3,\"max\":6,\"enabled\":true}}");
Equal(potential.Level.Value, 3, "Potential unlocked level");
if (potential.Label != "Potential 3/6") throw new Exception("Potential label");
var disabledPotential = ReadPotential("{\"potential\":{\"level\":0,\"max\":6,\"enabled\":false}}");
Equal(disabledPotential.Level.Value, 0, "disabled Potential level is zero");
if (disabledPotential.Label != "Potential 0/6 (off)") throw new Exception("disabled Potential label");
foreach (var json in new[] { "{}", "{\"potential\":null}", "{\"potential\":{\"max\":\"invalid\"}}" })
    if (ReadPotential(json) != null) throw new Exception("missing Potential fabricated");
var unknownPotential = ReadPotential("{\"potential\":{\"level\":null,\"max\":6,\"enabled\":true}}");
if (unknownPotential.Level != null) throw new Exception("unknown Potential fabricated");
Console.WriteLine("PASS: Potential level, disabled state, old reports, no Potential, unknown level");

// Versioned schema-5 fixtures: poison the other version's final-damage field.
foreach (bool current in new[] { false, true })
{
    string client = current ? "CNBetaWin3.4.3" : "CNBetaWin3.4.2";
    var bytes = new byte[0x2b0];
    BitConverter.TryWriteBytes(bytes.AsSpan(current ? 0xa0 : 0xc8), 0x123UL);
    BitConverter.TryWriteBytes(bytes.AsSpan(current ? 0x58 : 0x60), 0x456UL);
    BitConverter.TryWriteBytes(bytes.AsSpan(current ? 0xe4 : 0x1bc), 201);
    BitConverter.TryWriteBytes(bytes.AsSpan(current ? 0x1f8 : 0x1c0), 987654321d);
    BitConverter.TryWriteBytes(bytes.AsSpan(current ? 0x1c0 : 0x1f8), 12345d);
    BitConverter.TryWriteBytes(bytes.AsSpan(current ? 0x178 : 0x1ac), 12.5f);
    BitConverter.TryWriteBytes(bytes.AsSpan(current ? 0x120 : 0x108), 4.25f);
    bytes[current ? 0x1a0 : 0x11c] = 1;
    string Hex(string value) => Convert.ToHexString(System.Text.Encoding.Unicode.GetBytes(value));
    var decoder = new ResultFeed();
    decoder.Normalize($"# schema=5 client={client}");
    decoder.Normalize("sequence\telapsed_ms\tresult_hex\ta8s10_hex\ta8s18_hex\ta8s20_hex");
    string row = $"1\t1000\t{Convert.ToHexString(bytes)}\t{Hex("Remielle_Normal01")}\t{Hex(current ? "unrelated-other" : "Remielle_Normal01_AttackProperty")}\t{Hex(current ? "Remielle_Normal01_AttackProperty" : "unrelated-other")}";
    var normalized = decoder.Normalize(row)?.Split('\t') ?? throw new Exception(client + " result rejected");
    if (normalized[2] != "0x123" || normalized[3] != "0x456" || normalized[5] != "1") throw new Exception(client + " identity/crit layout");
    if (normalized[12] != "Fire") throw new Exception(client + " recorded damage element");
    Equal(double.Parse(normalized[4], System.Globalization.CultureInfo.InvariantCulture),12345,client + " final double damage");
    Equal(double.Parse(normalized[6], System.Globalization.CultureInfo.InvariantCulture),12.5,client + " daze");
    Equal(double.Parse(normalized[7], System.Globalization.CultureInfo.InvariantCulture),4.25,client + " buildup");
    if (normalized[8] != "Remielle_Normal01" || normalized[9] != "Remielle_Normal01_AttackProperty") throw new Exception(client + " ability/property slots");
    if (decoder.Normalize(row.Replace(Convert.ToHexString(bytes),"00")) != null) throw new Exception("truncated result accepted");
    if (decoder.Normalize(row.Replace(Convert.ToHexString(bytes),"invalid")) != null) throw new Exception("malformed result accepted");
    decoder.Normalize("# schema=5 client=CNBetaWin9.0.0");
    if (decoder.Normalize(row) != null) throw new Exception("unknown client accepted");
    decoder.Normalize($"# schema=99 client={client}");
    if (decoder.Normalize(row) != null) throw new Exception("unknown schema accepted");
}
Console.WriteLine("PASS: 3.4.2/3.4.3 result layouts, final double damage, property slots, unknown and malformed rows");

// A new header-only attempt must hide the old HUD before its first hit.
string captureTest=Path.Combine(Path.GetTempPath(),"livemeter-capture-"+Guid.NewGuid());Directory.CreateDirectory(captureTest);
try {
 string oldCapture=Path.Combine(captureTest,"old.tsv"), newCapture=Path.Combine(captureTest,"new.tsv");
 File.WriteAllText(oldCapture,"sequence\telapsed_ms\n1\t1000\n");File.SetCreationTimeUtc(oldCapture,DateTime.UtcNow.AddMinutes(-1));
 File.WriteAllText(newCapture,"# schema=5 client=CNBetaWin3.4.3\nsequence\telapsed_ms\n");
 if(BattleFiles.LatestCapture(new[]{oldCapture,newCapture})!=newCapture)throw new Exception("Empty new capture ignored for HUD boundary");
 if(BattleFiles.HudMatchesCapture(oldCapture,newCapture))throw new Exception("Previous HUD leaks into new header-only attempt");
 if(!BattleFiles.HudMatchesCapture(newCapture,newCapture))throw new Exception("Current attempt HUD hidden");
} finally {Directory.Delete(captureTest,true);}
var lifecycle=new Engine();lifecycle.AnimationEvent("elapsed_ms\towner\ttrigger\tname");lifecycle.AnimationEvent("1000\t0x1\t1\tEntry");
lifecycle.Feed("1\t1100\t0x1\t0x2\t100\t0\t0\t0\tRemielle_Attack\tunknown\t1581015");
if(lifecycle.Hud().effects.Count==0)throw new Exception("HUD lifecycle fixture missing data");
long retainedRows=lifecycle.FeedRows;lifecycle.SetHudCaptureActive(false);
if(lifecycle.Hud().effects.Count!=0 || lifecycle.Hud().actions.Count!=0 || lifecycle.FeedRows!=retainedRows)throw new Exception("HUD boundary should hide rows without deleting main stats");
lifecycle.Reset(newCapture:true);lifecycle.SetHudCaptureActive(true);
if(lifecycle.Hud().effects.Count!=0)throw new Exception("Old counters survive next capture reset");
Console.WriteLine("PASS: header-only restart boundary hides HUD, retains main stats, new attempt resets counters");

// Actual native contracts: wrappers 7/2/6, nested field27 plain varint 60000.
byte[] score343 = [0x3a, 0x05, 0xd8, 0x01, 0xe0, 0xd4, 0x03];
byte[] score342 = [0x12, 0x05, 0xd8, 0x01, 0xe0, 0xd4, 0x03];
byte[] score341 = [0x32, 0x05, 0xd8, 0x01, 0xe0, 0xd4, 0x03];
if (SettlementScore.Read(score343,"CNBetaWin3.4.3") != 60000 || SettlementScore.Read(score342,"CNBetaWin3.4.2") != 60000 || SettlementScore.Read(score341,"CNBetaWin3.4.1") != 60000) throw new Exception("versioned settlement score");
if (SettlementScore.Read(score341) != 60000 || SettlementScore.Read(score342) != 60000) throw new Exception("legacy score fallback");
if (SettlementScore.Read(score342,"CNBetaWin3.4.3") != null || SettlementScore.Read(score343,"CNBetaWin9.0.0") != null || SettlementScore.Read(score343[..^1],"CNBetaWin3.4.3") != null) throw new Exception("wrong-version/malformed score fabricated");
Console.WriteLine("PASS: 3.4.3/3.4.2/3.4.1 settlement scores and malformed/wrong-version rejection");

// Repeated input activations group by exact owner and skill, never by damage-hit count.
var repeatHud=new CombatHud();repeatHud.Event("elapsed_ms\towner\ttrigger\tname");
void RepeatCast(int ms,string owner,int id) {
 repeatHud.Event($"{ms}\t{owner}\t1\tnormal");
 repeatHud.Hit("Nangong Yu",owner,"boss","",id,"",ms/1000d+.01,"r"+ms);
 repeatHud.Hit("Nangong Yu",owner,"boss","",id,"",ms/1000d+.02,"r-extra"+ms);
}
for(int i=0;i<10;i++)RepeatCast(1000+i*200,"yu",1511001);
var repeated=repeatHud.Actions(t=>t,2.9);
if(repeated.Count!=1 || repeated[0].Stacks!=10)throw new Exception("Repeated activations not grouped or multi-hit inflated");
string repeatKey=repeated[0].Key;
if(repeatHud.Actions(t=>t,5.79).Count!=1 || repeatHud.Actions(t=>t,5.8).Count!=0)throw new Exception("Repeat expiry does not use latest activation");
RepeatCast(3000,"yu",1511004);RepeatCast(3200,"yu",1511001);
if(repeatHud.Actions(t=>t,3.3).Count!=3)throw new Exception("Different skill IDs or intervening actions merged");
RepeatCast(3400,"other",1511001);
if(repeatHud.Actions(t=>t,3.5).Count!=4)throw new Exception("Different owners merged");
RepeatCast(7000,"other",1511001);
if(repeatHud.Actions(t=>t,7.1).Single().Stacks!=1)throw new Exception("Expired repetition continued");
Console.WriteLine("PASS: same-ID input repeats, multi-hit dedup, owner/skill boundaries and latest-use fade");

var comboHud=new CombatHud();comboHud.Event("elapsed_ms\towner\ttrigger\tname");
for(int i=0;i<10;i++) {
 int ms=1000+i*150;
 comboHud.Event($"{ms}\tyu\t1\tNangongYu_Normal");
 comboHud.Hit("Nangong Yu","yu","boss","",i%2==0?1511001:1511003,"",ms/1000d+.01,"combo"+i);
}
var combo=comboHud.Actions(t=>t,2.5);
if(combo.Count!=1 || combo[0].Stacks!=10)throw new Exception("Basic combo stage IDs split displayed input");
comboHud.Event("2600\tyu\t1\tNangongYu_Normal");
if(comboHud.Actions(t=>t,2.65).Count!=1 || comboHud.Actions(t=>t,2.65)[0].Stacks!=11)throw new Exception("Provisional normal input splits combo");
comboHud.Hit("Nangong Yu","yu","boss","",1511006,"",2.61,"held-refinement");
var refined=comboHud.Actions(t=>t,2.7);
if(refined.Count!=2 || !refined[0].Held || refined[0].Stacks!=1 || refined[1].Stacks!=10)throw new Exception("Held refinement not separated from tap combo");
Console.WriteLine("PASS: alternate Basic combo IDs and provisional starts group; Hold refinement remains separate");

var parryHud=new CombatHud();parryHud.Event("elapsed_ms\towner\ttrigger\tname");
parryHud.Event("1000\tyuzuha\t1\tYuzuha_Normal");
parryHud.Event("2000\tyuzuha\t2\t-AidAttack_Parry_Avatar_Multi");
parryHud.Event("2000\tyuzuha\t2\t-AidAttack_Parry_Avatar_Multi");
var parry=parryHud.Actions(t=>t,2.1);
if(parry[0].Label!="Defensive Assist" || parry[0].Agent!="Yuzuha" || parry[0].Stacks!=1)throw new Exception("No-damage defensive assist missing/duplicated");
if(parryHud.Effects(t=>t,2.1,s=>s).Count!=0)throw new Exception("Parry invented damage counters");
parryHud.Event("2100\tyuzuha\t2\t-SwitchAid");
if(parryHud.Actions(t=>t,2.2).Count!=2)throw new Exception("SwitchAid cleanup treated as action");
Console.WriteLine("PASS: native no-damage defensive assist marker, identity, duplicate and cleanup filtering");

var firstParry=new CombatHud();firstParry.Event("elapsed_ms\towner\ttrigger\tname");
firstParry.Event("1000\tnew-owner\t2\t-AidAttack_Parry_Avatar_Multi");
var unidentified=firstParry.Actions(t=>t,1.1).Single();
if(unidentified.Label!="Defensive Assist" || unidentified.Agent!="")throw new Exception("First nondamaging parry hidden while identity unavailable");
firstParry.Event("2500\tnew-owner\t1\tNangongYu_Evade");
var identified=firstParry.Actions(t=>t,2.6).Single(r=>r.Label=="Defensive Assist");
if(identified.Agent!="Nangong Yu" || identified.Key!=unidentified.Key)throw new Exception("Late parry identity fails to refine stable row");
if(firstParry.Actions(t=>t,4).Any(r=>r.Label=="Defensive Assist"))throw new Exception("Late identity restarts parry fade");
Console.WriteLine("PASS: first no-hit parry displays immediately, late identity refines portrait without resetting fade");

var startParry=new CombatHud();startParry.Event("elapsed_ms\towner\ttrigger\tname");
string[] ParryState(int ms,string kind,string name)=>new[]{ms.ToString(),kind,"modifier","new-owner","","","","","","","",name};
startParry.State(ParryState(1000,"modA","WitchModifier_ParryAid"));
if(startParry.Actions(t=>t,1.001).Single().Label!="Defensive Assist")throw new Exception("Parry start must show before cleanup event");
startParry.Event("1400\tnew-owner\t2\t-AidAttack_Parry_Avatar_Multi");
var started=startParry.Actions(t=>t,1.5);
if(started.Count!=1 || started[0].Stacks!=1 || !started[0].Key.EndsWith(":1"))throw new Exception("Cleanup duplicates/refreshed start parry");
startParry.State(ParryState(1600,"modD","WitchModifier_ParryAid"));
startParry.State(ParryState(1700,"modA","TimeSlow02_ParryAidDelay_Modifier"));
if(startParry.Actions(t=>t,1.8).Single().Stacks!=1)throw new Exception("Delay/removal counted as new parry");
Console.WriteLine("PASS: defensive assist uses native modifier attach immediately; cleanup and delay do not duplicate it");

var phoenixParry=new CombatHud();phoenixParry.Event("elapsed_ms\towner\ttrigger\tname");
phoenixParry.Hit("","phoenix-owner","boss","",0,"Buff",.5,"unidentified-effect");
phoenixParry.Event("1000\tphoenix-owner\t1\tPheony_Normal");
phoenixParry.State(new[]{"2000","modA","modifier","phoenix-owner","","","","","","","","WitchModifier_ParryAid"});
if(phoenixParry.Actions(t=>t,2.1).First().Agent!="Phoenix")throw new Exception("Phoenix animator alias missing parry portrait");
var skillParry=new CombatHud();skillParry.Event("elapsed_ms\towner\ttrigger\tname");
skillParry.State(new[]{"1000","modA","modifier","phoenix-owner","","","","","","","","WitchModifier_ParryAid"});
skillParry.Hit("","phoenix-owner","boss","",0,"Buff",.5,"empty-agent");
int phoenixSkill=OverlayCatalog.Skills.First(p=>p.Value.Agent=="Phoenix").Key;
skillParry.Hit("Pheony","phoenix-owner","boss","",phoenixSkill,"",1.1,"known-skill");
if(skillParry.Actions(t=>t,1.2).First().Agent!="Phoenix")throw new Exception("Empty/raw hit identity masks canonical skill portrait");
Console.WriteLine("PASS: Phoenix Pheony animator alias and canonical skill identity resolve nondamaging assist portrait");

var bloomElements=new CombatHud();
bloomElements.Hit("Remielle","r","boss","",0,"Buff|Luminize",1,"l-fire","Fire");
bloomElements.Hit("Remielle","r","boss","",0,"Buff|Luminize",2,"l-wind","Wind");
bloomElements.Hit("Phoenix","p","boss","",0,"Buff|Abloom",2,"a-fire","Fire");
var elemental=bloomElements.Effects(t=>t,2,s=>s);
if(!elemental.Any(r=>r.Icon=="Luminize:Fire") || !elemental.Any(r=>r.Icon=="Luminize:Wind") || !elemental.Any(r=>r.Icon=="Abloom:Fire"))throw new Exception("Abloom/Luminize must retain actual recorded elements");
Console.WriteLine("PASS: Abloom and Luminize counters use captured element, with separate rows for different elements");

var instantInputs=new CombatHud();instantInputs.Event("elapsed_ms\towner\ttrigger\tname");
instantInputs.State(new[]{"500","ztag","p","tags","","add","","","","","","Pheony"});
instantInputs.State(new[]{"1000","swin","p","rem","","","","","","","","qte=0 side=0 mode=0 special=0 flags=0"});
var switched=instantInputs.Actions(t=>t,1.01).Single();
if(switched.Label!="Switch" || switched.Agent!="Phoenix")throw new Exception("No-hit switch missing incoming identity");
instantInputs.Event("1500\tp\t1\tPheony_ExQTE");
if(instantInputs.Actions(t=>t,1.501).First().Label!="Ultimate")throw new Exception("Ultimate waits for damage");
instantInputs.Event("2000\tp\t1\tPheony_QTE");
if(instantInputs.Actions(t=>t,2.001).First().Label!="Chain Attack")throw new Exception("Chain waits for damage");
instantInputs.Hit("Phoenix","p","boss","",1641012,"",2.2,"chain-hit");
if(instantInputs.Actions(t=>t,2.3).Count!=3)throw new Exception("Damage duplicates early input");
Console.WriteLine("PASS: direct switch records with spawn-tag identity; Ultimate and Chain start before damage");

var duplicateSwitch=new CombatHud();
string[] switchRow={"1000","swin","p","rem","","","","","","","","qte=0 side=0 mode=0 special=0 flags=0"};
duplicateSwitch.State(switchRow);duplicateSwitch.State(switchRow);
if(duplicateSwitch.Actions(t=>t,1.1).Single().Stacks!=1)throw new Exception("Immediate and delayed switch streams double count same event");
Console.WriteLine("PASS: immediate companion stream and original delayed state switch deduplicate");

var delayedBridge=new CombatHud();
delayedBridge.State(new[]{"1000","swin_live","p","rem","","","","","","","","qte=0 side=0 mode=0 special=0 flags=0"});
delayedBridge.State(new[]{"1007","swin","p","rem","","","","","","","","qte=0 side=0 mode=0 special=0 flags=0"});
if(delayedBridge.Actions(t=>t,1.1).Single().Stacks!=1 || !delayedBridge.Actions(t=>t,1.1).Single().Key.EndsWith(":1"))throw new Exception("Buffered switch duplicates immediate stream with slightly later timestamp");
Console.WriteLine("PASS: companion switch remains authoritative when buffered logger timestamps differ slightly");

var assistSwitch=new CombatHud();assistSwitch.Event("elapsed_ms\towner\ttrigger\tname");
assistSwitch.State(new[]{"1000","swin_live","p","rem","","-1","","","","","","qte=0 mode=0 special=0"});
assistSwitch.State(new[]{"1001","parry_live","p","rem","","50","","","","","","qte=0 mode=0 special=0"});
assistSwitch.State(new[]{"1004","swin","p","rem","","50","","","","","","qte=0 mode=0 special=0"});
assistSwitch.State(new[]{"1005","modA","modifier","p","","","","","","","","WitchModifier_ParryAid"});
var assistOnly=assistSwitch.Actions(t=>t,1.1);
if(assistOnly.Count!=1 || assistOnly[0].Label!="Defensive Assist" || assistOnly[0].Stacks!=1)throw new Exception("Defensive switch still emits Switch or duplicate assist");
assistSwitch.State(new[]{"2000","action_live","p","0x0","","-1","","","","","","Pheony_ExQTE"});
if(assistSwitch.Actions(t=>t,2.001).First().Label!="Ultimate")throw new Exception("Immediate DLL Ultimate action not displayed without damage");
assistSwitch.Event("2005\tp\t1\tPheony_ExQTE");
if(assistSwitch.Actions(t=>t,2.1).Count(r=>r.Label=="Ultimate")!=1)throw new Exception("Delayed animator row duplicates immediate Ultimate");
assistSwitch.State(new[]{"2500","action_live","p","0x0","","-1","","","","","","Pheony_QTE"});
if(assistSwitch.Actions(t=>t,2.501).First().Label!="Chain Attack")throw new Exception("Immediate DLL Chain action not displayed");
Console.WriteLine("PASS: defensive assist replaces switch, paired records deduplicate; immediate Ultimate/Chain precede damage and delayed events");

var ultStart=new CombatHud();
ultStart.State(new[]{"1000","ztag","p","0","","add","","","","","","Pheony"});
ultStart.State(new[]{"2000","ultimate_live","p","0","","-1","","","","","","ExQTE"});
if(ultStart.Actions(t=>t,2.01).Single().Label!="Ultimate")throw new Exception("Ultimate tag must show before animation or damage");
ultStart.State(new[]{"5719","action_live","p","0","","-1","","","","","","Pheony_ExQTE"});
if(ultStart.Actions(t=>t,5.8).Any())throw new Exception("Late Ultimate animation must not resurrect expired start row");
Console.WriteLine("PASS: Ultimate tag precedes cinematic; delayed named event does not duplicate or refresh expired row");

foreach(var name in new[]{"Pheony_ExSp","Pheony_ExSp02","Pheony_ExSp_Enhance"}) {
 var phoenixEx=new CombatHud();phoenixEx.Event("elapsed_ms\towner\ttrigger\tname");
 phoenixEx.Event("1000\tp\t0\t"+name);
 if(phoenixEx.Actions(t=>t,1.01).Single().Label!=(name=="Pheony_ExSp_Enhance"?"Special Attack":"EX Special Attack"))throw new Exception("Phoenix EX trigger0 variant missing: "+name);
 phoenixEx.State(new[]{"1002","action_live","p","0","","-1","","","","","",name});
 phoenixEx.Hit("Phoenix","p","enemy","",name=="Pheony_ExSp_Enhance"?1641023:1641008,"",1.1,"phoenix-ex-hit");
 if(phoenixEx.Actions(t=>t,1.2).Count!=1 || phoenixEx.Actions(t=>t,1.2).Single().Label!=(name=="Pheony_ExSp_Enhance"?"Special Attack":"EX Special Attack"))throw new Exception("Phoenix enhanced EX duplicated or mislabeled after hit");
}
Console.WriteLine("PASS: Phoenix EX trigger0 variants appear before damage, deduplicate immediate stream and retain EX label");

var remEx=new CombatHud();remEx.Event("elapsed_ms\towner\ttrigger\tname");remEx.Event("1000\tr\t0\tRemielleOrigin_ExSp");
if(remEx.Actions(t=>t,1.01).Single().Label!="EX Special Attack")throw new Exception("Remielle trigger0 EX missing");
foreach(var (name,label) in new[]{("Pheony_AssaultAid","Basic Attack"),("NangongYu_Rush","Basic Attack"),("Yuzuha_Counter","Basic Attack"),("RemielleOrigin_Burst_Ex","Basic Attack"),("Pheony_BeHitAid","Switch")}){
 var input=new CombatHud();input.State(new[]{"1000","action_live","p","0","","-1","","","","","",name});
 if(input.Actions(t=>t,1.01).Single().Label!=label)throw new Exception("Captured start input mismatch "+name);
}
Console.WriteLine("PASS: captured Remielle EX and follow-up/counter/rush/quick-assist input starts");

foreach(var profile in OverlayCatalog.Agents.Values) {
 var aliases=OverlayCatalog.AnimatorAliases.Where(p=>p.Value==profile.Id).Select(p=>p.Key).ToArray();
 if(aliases.Length==0)throw new Exception("Agent lacks animator alias "+profile.Name);
 foreach(var code in aliases){var agentHud=new CombatHud();agentHud.State(new[]{"1000","action_live","a","0","","-1","","","","","",code+"_Normal"});
 if(agentHud.Actions(t=>t,1.01).Single().Agent!=profile.Name)throw new Exception("Animator identity mismatch "+code);}
}
Console.WriteLine("PASS: all67agent profiles and every native naming alias resolve early input portrait identity");

foreach(var pair in OverlayCatalog.Skills){
 var skill=pair.Value;var hud=new CombatHud();var profile=OverlayCatalog.Agents.Values.Single(a=>a.Name==skill.Agent);var alias=OverlayCatalog.AnimatorAliases.First(p=>p.Value==profile.Id).Key;
 hud.State(new[]{"1000","action_live","a","0","","-1","","","","","",alias+"_Normal"});
 hud.Config("elapsed_ms\targ2\tskillId");hud.Config("1010\ta\t"+pair.Key);
 hud.Hit(skill.Agent,"a","enemy","",pair.Key,"",1.02,"skill-"+pair.Key);
 var rows=hud.Actions(t=>t,1.03);
 if(skill.InputMode=="direct"){
  string expected=skill.Name.StartsWith("Defensive Assist:")?"Defensive Assist":skill.Name.StartsWith("Evasive Assist:")?"Evasive Assist":CombatHud.InputLabel(skill.Icon);
  if(rows.Count!=1 || rows[0].Label!=expected || rows[0].Held!=skill.Hold)throw new Exception("Full-kit mapping mismatch "+pair.Key+" "+skill.Name);
 }else if(rows.Count!=0)throw new Exception("Automatic effect created input row "+pair.Key);
}
Console.WriteLine("PASS: all catalog kit skill IDs preserve direct input/hold metadata or suppress automatic effects across67agents");

var phaseUlt=new CombatHud();phaseUlt.State(new[]{"1000","ztag","y","0","","add","","","","","","Zhenzhen"});
phaseUlt.State(new[]{"2000","ultimate_live","y","0","","-1","","","","","","ExQTE"});
phaseUlt.State(new[]{"5500","action_live","y","0","","-1","","","","","","Zhenzhen_ExQTE_P2"});
if(phaseUlt.Actions(t=>t,5.6).Count!=0)throw new Exception("Phased Ultimate resurrected expired original start");
foreach(var alias in OverlayCatalog.AnimatorAliases.Keys){var frame=new CombatHud();frame.Event("elapsed_ms\towner\ttrigger\tname");frame.Event("1000\ta\t0\t"+alias+"_Normal");if(frame.Actions(t=>t,1.01).Count!=1)throw new Exception("Frame start missing "+alias);}
Console.WriteLine("PASS: phased Ultimate deduplication and every roster alias frame-start input");

foreach(var pair in OverlayCatalog.Skills){
 var skill=pair.Value;var configFirst=new CombatHud();configFirst.Config("elapsed_ms\targ2\tskillId");configFirst.Config("1000\tu\t"+pair.Key);var rows=configFirst.Actions(t=>t,1.01);
 if(skill.InputMode=="direct"){
  string expected=skill.Name.StartsWith("Defensive Assist:")?"Defensive Assist":skill.Name.StartsWith("Evasive Assist:")?"Evasive Assist":CombatHud.InputLabel(skill.Icon);
  if(rows.Count!=1 || rows[0].Label!=expected || rows[0].Agent!=skill.Agent || rows[0].Held!=skill.Hold)throw new Exception("No-animator first input missing "+pair.Key);
 }else if(rows.Count!=0)throw new Exception("Automatic config fabricated first input "+pair.Key);
}
var lateNamed=new CombatHud();lateNamed.Config("elapsed_ms\targ2\tskillId");lateNamed.Config("1000\tu\t1511001");lateNamed.State(new[]{"990","action_live","u","0","","-1","","","","","","NangongYu_Normal"});
if(lateNamed.Actions(t=>t,1.1).Count!=1)throw new Exception("Delayed named entry duplicates config fallback");
Console.WriteLine("PASS: every kit skill config handles first-ever owner without animator/damage, automatic effects stay hidden, delayed names merge");

foreach(var pair in OverlayCatalog.Skills){var liveConfig=new CombatHud();liveConfig.State(new[]{"1000","config_live","a","0","",pair.Key.ToString(),"","","","","",""});
 if(liveConfig.Actions(t=>t,1.01).Count!=(pair.Value.InputMode=="direct"?1:0))throw new Exception("Immediate config coverage mismatch "+pair.Key);}
Console.WriteLine("PASS: immediate companion configs cover every skill without buffered files or named events");

var configBeforeName=new CombatHud();configBeforeName.State(new[]{"1000","config_live","u","0","","1581007","","","","","",""});configBeforeName.State(new[]{"1010","action_live","u","0","","-1","","","","","","RemielleOrigin_Burst_Ex"});
var beforeRows=configBeforeName.Actions(t=>t,1.1);if(beforeRows.Count!=1 || !beforeRows[0].Held)throw new Exception("Configuration just before named callback must merge and retain hold metadata");
Console.WriteLine("PASS: same-frame callback reordering merges fallback without losing required hold");

foreach(var profile in OverlayCatalog.Agents.Values){var identity=new CombatHud();identity.State(new[]{"1000","identity_live","p","0","",profile.Id.ToString(),"","","","","",""});identity.State(new[]{"1010","parry_live","p","0","","50","","","","","",""});if(identity.Actions(t=>t,1.02).Single().Agent!=profile.Name)throw new Exception("Immediate assist identity missing "+profile.Id);}
Console.WriteLine("PASS: immediate identity tags resolve first-use assist portraits across67agents without buffered state");

foreach(int id in new[]{1331021,1331022,1071025,1271020})if(!OverlayCatalog.Skills.ContainsKey(id))throw new Exception("Current kit variant missing "+id);
Console.WriteLine("PASS: independently discovered Vivian EX and Caesar/Seth follow-up variants remain catalogued");

if(OverlayCatalog.Properties.Count!=0)throw new Exception("Unverified legacy property fallback returned to current HUD");
Console.WriteLine("PASS: current HUD cannot infer a skill from retired 3.3.4 property aliases");

// Decode the native keyed attack modifier regardless of client, key slot or character.
foreach(var client in new[]{"CNBetaWin3.4.2","CNBetaWin3.4.3","CNBetaWin3.4.4"})
foreach(float flag in new[]{0f,1f,3f})
{
    var decoder=new ResultFeed();decoder.Normalize($"# schema=5 client={client}");
    decoder.Normalize("sequence\telapsed_ms\tresult_hex\ta8s10_hex\ta8s18_hex\ta8s20_hex\tkeys60\tentries60_hex\ttags");
    byte[] result=new byte[0x300],mods=new byte[72];BitConverter.TryWriteBytes(mods.AsSpan(64),flag);
    string Hex(string x)=>Convert.ToHexString(System.Text.Encoding.Unicode.GetBytes(x));
    string line=string.Join('\t',"1","1000",Convert.ToHexString(result),"","","","2:0:0:"+Hex("Actor_DisorderByAttackProperty"),Convert.ToHexString(mods),"0:0:0:"+Hex("Buff")+"|1:0:0:"+Hex("Disorder"));
    var fields=decoder.Normalize(line).Split('\t');
    if(fields[13]!=flag.ToString(System.Globalization.CultureInfo.InvariantCulture))throw new Exception("Native forced mode dropped: "+client);
    var normalizedEngine=new Engine();normalizedEngine.Feed(string.Join('\t',fields));
    bool hasP=normalizedEngine.Hud().effects.Any(r=>r.Icon=="Polarity");
    if(hasP!=(flag==1))throw new Exception("Native decoded mode not propagated through Engine");
    var truncated=line.Split('\t');truncated[7]="00";
    if(decoder.Normalize(string.Join('\t',truncated)).Split('\t')[13]!="-1")throw new Exception("Truncated modifier slot read");
    truncated[7]="invalid";
    if(decoder.Normalize(string.Join('\t',truncated))?.Split('\t')[13]!="-1")throw new Exception("Malformed optional modifier discarded damage or invented a mode");
}
Console.WriteLine("PASS: schema5 native modifier decoding and Engine routing distinguish normal, Polarity and other forced Disorder modes on342/343/344");

// Every valid pair aggregates both directions into one stable counter and icon order.
string[] disorderElements={"Physical","Fire","Ice","Electric","Ether"};
string AnomalyTag(string e)=>e switch {"Physical"=>"Strike","Fire"=>"Burn","Ice"=>"Frozen","Electric"=>"Electric",_=>"Erosion"};
for(int a=0;a<disorderElements.Length;a++)for(int b=a+1;b<disorderElements.Length;b++)
{
    var combined=new CombatHud();
    for(int n=0;n<5;n++)
    {
        string outgoing=n<2?disorderElements[a]:disorderElements[b];
        string incoming=n<2?disorderElements[b]:disorderElements[a];
        combined.State(ProcAttach((n+1)*1000,"anchor"+n));
        combined.Hit("A","a","boss","",0,"Buff|"+AnomalyTag(incoming),n+1,"proc"+n,incoming);
        combined.Hit("B","b","boss","",0,"Buff|Disorder",n+1.01,"disorder"+n,outgoing);
    }
    var rows=combined.Effects(t=>t,7,_=>"").Where(r=>r.Label=="Disorder").ToList();
    if(rows.Count!=1 || rows[0].Stacks!=5 || rows[0].Icon!="Disorder:"+disorderElements[a]+"/"+disorderElements[b])throw new Exception("Reverse-order Disorder counters did not merge");
}
Console.WriteLine("PASS: all10 valid element pairs combine2+3 reverse-order procs into one stable x5 counter");

string[] SwitchInput(int ms,string who,string from,string aid="-1")=>new[]{ms.ToString(),"swin_live",who,from,"",aid,"","","","","","qte=0 side=0 mode=0 special=0 flags=0"};
foreach(bool reverse in new[]{false,true})
{
    var chainOnly=new CombatHud();
    var chain= new[]{"1015","action_live","yu","0","","-1","","","","","","NangongYu_QTE"};
    if(reverse)chainOnly.State(chain);
    chainOnly.State(SwitchInput(1000,"yu","rem","10"));
    if(!reverse)chainOnly.State(chain);
    var rows=chainOnly.Actions(t=>t,1.05);
    if(rows.Count!=1 || rows[0].Label!="Chain Attack")throw new Exception("Chain entry creates duplicate Switch");
}
var offField=new CombatHud();offField.State(SwitchInput(1000,"rem","yu"));
offField.State(new[]{"1200","action_live","yu","0","","-1","","","","","","NangongYu_Normal"});
offField.State(new[]{"1210","config_live","yu","0","","1511004","","","","","",""});
offField.Hit("Nangong Yu","yu","boss","",1511004,"AttackNormal",1.3,"late-charge");
if(offField.Actions(t=>t,1.4).Any(r=>r.Agent=="Nangong Yu"))throw new Exception("Off-field charge event/config/hit fabricates a held input");
offField.State(SwitchInput(1500,"yuzuha","rem","70"));
offField.State(new[]{"1530","action_live","yuzuha","0","","-1","","","","","","Yuzuha_ChainAttack"});
offField.State(new[]{"1540","config_live","yuzuha","0","","1411020","","","","","",""});
offField.State(new[]{"1550","action_live","rem","0","","-1","","","","","","RemielleOrigin_Normal"});
var aftershockRows=offField.Actions(t=>t,1.6);
if(aftershockRows.Any(r=>r.Agent=="Yuzuha") || !aftershockRows.Any(r=>r.Agent=="Remielle" && r.Label=="Basic Attack"))throw new Exception("CoAttack creates inputs or steals control from active agent");
offField.State(SwitchInput(1700,"yuzuha","0x0"));
if(offField.Actions(t=>t,1.8).Any(r=>r.Agent=="Yuzuha"))throw new Exception("CoAttack cleanup fabricates Switch");
offField.State(SwitchInput(2000,"yuzuha","rem"));
offField.State(new[]{"2100","action_live","yuzuha","0","","-1","","","","","","Yuzuha_Normal"});
if(!offField.Actions(t=>t,2.2).Any(r=>r.Agent=="Yuzuha" && r.Label=="Basic Attack"))throw new Exception("Real controlled Yuzuha input was hidden");
Console.WriteLine("PASS: Chain switch dedup in both callback orders, off-field NGY hold suppressed, Yuzuha CoAttack/cleanup produces no inputs or control change, real Yuzuha inputs retained");

foreach(int index in new[]{10,40,41,50,51,54,60,70,1001,1491,1500,1501,1511,16611,16612,16613,130101,130102})
{
    var co=new CombatHud();var state=SwitchInput(1000,"off","rem",index.ToString());state[11]+=" switchtype=4";co.State(state);
    co.State(new[]{"1010","action_live","off","0","","-1","","","","","","NangongYu_Normal"});
    co.State(new[]{"1020","action_live","rem","0","","-1","","","","","","RemielleOrigin_Normal"});
    var rows=co.Actions(t=>t,1.1);
    if(rows.Count!=1 || rows[0].Agent!="Remielle")throw new Exception("Native CoAttack type mistaken for control transfer at index "+index);
}
Console.WriteLine("PASS: native CoAttack type excludes every discovered switch index, including indices shared with real Chain attacks");
