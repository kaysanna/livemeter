using System.Globalization;
using System.Text;

namespace LiveMeter;

static class Logger351Checks
{
    static void Equal(double actual, double expected, string label)
    {
        if (Math.Abs(actual-expected)>.00001) throw new Exception($"{label}: {actual:R} != {expected:R}");
    }
    static string Hex(string value) => Convert.ToHexString(Encoding.Unicode.GetBytes(value));
    public static void Run()
    {
        // Independent exact-client offsets, not read from ResultFeed.Layout.
        byte[] bytes=new byte[0x28c];
        BitConverter.TryWriteBytes(bytes.AsSpan(0x88),0x123UL);
        BitConverter.TryWriteBytes(bytes.AsSpan(0x20),0x456UL);
        BitConverter.TryWriteBytes(bytes.AsSpan(0x180),1200.25d);
        BitConverter.TryWriteBytes(bytes.AsSpan(0x168),999999d); // intermediate poison
        BitConverter.TryWriteBytes(bytes.AsSpan(0x1d8),987654d); // settlement pre-floor is a different track
        BitConverter.TryWriteBytes(bytes.AsSpan(0x1bc),12.5f);
        BitConverter.TryWriteBytes(bytes.AsSpan(0x178),900f); // requested daze poison
        BitConverter.TryWriteBytes(bytes.AsSpan(0x288),4.25f);
        BitConverter.TryWriteBytes(bytes.AsSpan(0x224),800f); // requested buildup poison
        BitConverter.TryWriteBytes(bytes.AsSpan(0x1b8),202);
        BitConverter.TryWriteBytes(bytes.AsSpan(0x30),0x1234UL);
        BitConverter.TryWriteBytes(bytes.AsSpan(0xd0),0x6789UL); bytes[0x1b0]=1;
        string Row(byte[] b) => string.Join('\t',"1","1000",Convert.ToHexString(b),Hex("Hugie_Normal"),Hex("Hugie_Attack_Normal_02_AttackProperty_05"),Hex("poison"));
        var decoder=new ResultFeed();decoder.Normalize("# schema=5 client=CNBetaWin3.5.1");
        decoder.Normalize("sequence\telapsed_ms\tresult_hex\ta8s10_hex\ta8s20_hex\ta8s28_hex");
        decoder.Config("elapsed_ms\tskillId\tattackEffect\tgroundHitEffect\tdownHitEffect\tskyHitEffect");
        decoder.Config("0\t1691002\t0x1234\t0x6789\t0\t0");
        var cells=decoder.Normalize(Row(bytes))?.Split('\t') ?? throw new Exception("3.5.1 result rejected");
        if(cells[2]!="0x123"||cells[3]!="0x456"||cells[5]!="1"||cells[8]!="Hugie_Normal"||cells[9]!="Hugie_Attack_Normal_02_AttackProperty_05"||cells[10]!="1691002"||cells[12]!="Ice")throw new Exception("3.5.1 identities, strings, effects or element");
        Equal(double.Parse(cells[4],CultureInfo.InvariantCulture),1200.25,"3.5.1 applied damage");
        Equal(double.Parse(cells[6],CultureInfo.InvariantCulture),12.5,"3.5.1 applied daze");
        Equal(double.Parse(cells[7],CultureInfo.InvariantCulture),4.25,"3.5.1 applied buildup");
        if(decoder.Normalize(Row(bytes[..^1]))!=null)throw new Exception("Truncated 3.5.1 row accepted");
        BitConverter.TryWriteBytes(bytes.AsSpan(0x180),double.NaN);
        if(decoder.Normalize(Row(bytes))!=null)throw new Exception("Nonfinite 3.5.1 damage accepted");
        BitConverter.TryWriteBytes(bytes.AsSpan(0x180),1200.25d);
        decoder.Normalize("# schema=5 client=CNBetaWin9.9.9");
        if(decoder.Normalize(Row(bytes))!=null)throw new Exception("Unknown client decoded with 3.5.1 layout");
        byte[] packet=[0x52,0x05,0xd8,0x01,0xee,0xf9,0x03];
        if(SettlementScore.Read(packet,"CNBetaWin3.5.1")!=64750||SettlementScore.Read(packet,"CNBetaWin3.5.0")!=null||SettlementScore.Read(packet[..^1],"CNBetaWin3.5.1")!=null)throw new Exception("3.5.1 score wrapper");
        foreach(int id in new[]{1671,1691})
        {
            if(!OverlayCatalog.Agents.ContainsKey(id)||ReportData.AgentInfo(id).label.Length==0)throw new Exception("New agent metadata missing");
            if(OverlayCatalog.Skills.Where(p=>p.Key/1000==id).Any(p=>p.Value.InputMode=="unknown"))throw new Exception("Unreviewed new input");
        }
        if(Names.Display("Hugie")!="Hughie"||ReportData.AgentIdByName("Hugie")!=1691||ReportData.AgentIdByName("Cecilia")!=1671)throw new Exception("New agent aliases");
        if(OverlayCatalog.PropertyId("Hugie_Attack_Normal_02_AttackProperty_05")!=0 || OverlayCatalog.PropertyId("Hugie_Attack_Normal_02_AttackProperty_05","CNBetaWin3.5.0")!=0 || OverlayCatalog.PropertyId("Hugie_Attack_Normal_02_AttackProperty_05","CNBetaWin3.5.1")!=1691002)throw new Exception("Reviewed fallback escaped its client version");
        var action=new CombatHud();action.Event("elapsed_ms\towner\ttrigger\tname");
        action.Event("1000\th\t1\tHugie_Normal");action.Hit("Hughie","h","boss","",1691007,"AttackExSp",1.1,"finisher");
        if(!action.Actions(t=>t,1.2).Any(r=>r.Agent=="Hughie"&&r.Held&&r.Label=="Basic Attack"))throw new Exception("Hughie finisher must show actual held Normal input");
        var automatic=new CombatHud();automatic.Event("elapsed_ms\towner\ttrigger\tname");automatic.Event("1000\ts\t1\tSecilia_Synergy");automatic.Hit("Secilia","s","boss","",1671006,"",1.1,"synergy");
        if(automatic.Actions(t=>t,1.2).Count!=0)throw new Exception("Secilia automatic follow-up invented a button input");
        string liveFolder=Path.Combine(Path.GetTempPath(),"livemeter-input-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(liveFolder);
        try
        {
            string inputPath=Path.Combine(liveFolder,"input-live.tsv");
            File.WriteAllText(inputPath,"elapsed_ms\tkind\tself\ta\tb\tc\td\ti0\ti1\tf0\tf1\tname\n");
            var tail=new Tail(inputPath);var inputEngine=new Engine();
            foreach(var line in tail.Read())inputEngine.State(line);
            File.AppendAllText(inputPath,"1000\tidentity_live\th\t0\t\t1691\t\t\t\t\t\t\n1010\taction_live\th\t0\t\t-1\t\t\t\t\t\tHugie_Normal\n1020\tconfig_live\th\t0\t\t1691007\t\t\t\t\t\t\n");
            foreach(var line in tail.Read())inputEngine.State(line);
            var immediate=inputEngine.Hud().actions;
            if(immediate.Count!=1||immediate[0].Agent!="Hughie"||!immediate[0].Held||inputEngine.Team.Damage!=0)throw new Exception("Growing input-live.tsv failed before any damage row");
            inputEngine.SetHudCaptureActive(false);
            if(inputEngine.Hud().actions.Count!=0)throw new Exception("Live input survived capture boundary");
        }
        finally { Directory.Delete(liveFolder,true); }
        Console.WriteLine("PASS growing input-live.tsv identity/action/config tail routes before damage and clears at capture boundary");
        Console.WriteLine("PASS 3.5.1 exact applied layout, independent poison fields, bounds, score, new roster and reviewed input semantics");
    }

    public static void ReplayInput(string folder)
    {
        var input=new Engine();var labels=new HashSet<string>();int rows=0,held=0;
        foreach(var line in File.ReadLines(Path.Combine(folder,"input-live.tsv")))
        {
            input.State(line);rows++;
            foreach(var action in input.Hud().actions.Where(r=>r.Agent=="Hughie"))
            {labels.Add(action.Label);if(action.Held)held++;}
        }
        if(rows<10||!labels.Contains("Basic Attack")||!labels.Contains("Dodge")||!labels.Contains("Switch")||held==0)throw new Exception("Actual Hughie input stream missing expected basic/dodge/switch/hold routing: "+string.Join(",",labels));
        if(input.Team.Damage!=0)throw new Exception("Immediate inputs invented damage");
        Console.WriteLine($"PASS actual native input capture: {rows} immediate rows; Hughie labels {string.Join(", ",labels)}; held-input snapshots {held}; zero damage required");
    }

    public static void Replay(string folder)
    {
        var engine=new Engine();var stream=new List<(double ms,int kind,string text)>();
        void Add(string name,int kind,int timeColumn,Action<string> header)
        {
            if(!File.Exists(Path.Combine(folder,name)))return;
            foreach(var line in File.ReadLines(Path.Combine(folder,name)))
            {
                var cells=line.Split('\t');
                if(cells.Length<=timeColumn||!double.TryParse(cells[timeColumn],NumberStyles.Float,CultureInfo.InvariantCulture,out double ms)){header(line);continue;}
                stream.Add((ms,kind,line));
            }
        }
        Add("timescale.tsv",0,0,engine.Clock);Add("hits.tsv",1,0,engine.HitConfig);
        Add("events.tsv",2,0,engine.AnimationEvent);Add("state.tsv",3,0,engine.State);
        foreach(var file in Directory.GetFiles(folder,"damage-result-*.tsv"))Add(Path.GetFileName(file),4,1,engine.Feed);
        double expectedApplied=0;
        foreach(var file in Directory.GetFiles(folder,"damage-result-*.tsv"))
        {
            string[] columns=null;
            foreach(var line in File.ReadLines(file))
            {
                if(line.StartsWith("#"))continue;
                var cells=line.Split('\t');if(cells[0]=="sequence"){columns=cells;continue;}
                string Cell(string key)=>cells[Array.IndexOf(columns,key)];
                byte[] raw=Convert.FromHexString(Cell("result_hex"));
                string property=Encoding.Unicode.GetString(Convert.FromHexString(Cell("a8s20_hex")));
                string ability=Encoding.Unicode.GetString(Convert.FromHexString(Cell("a8s10_hex")));
                string code=(property.Length>0?property:ability).TrimStart('#');
                if(code.Length>0 && (!code.StartsWith("Monster_",StringComparison.Ordinal)||BitConverter.ToUInt64(raw,0x88)==BitConverter.ToUInt64(raw,0x20)))expectedApplied+=BitConverter.ToDouble(raw,0x180);
            }
        }
        int maxActions=0,maxEffects=0;
        foreach(var row in stream.OrderBy(r=>r.ms).ThenBy(r=>r.kind))
        {
            switch(row.kind){case 0:engine.Clock(row.text);break;case 1:engine.HitConfig(row.text);break;case 2:engine.AnimationEvent(row.text);break;case 3:engine.State(row.text);break;case 4:engine.Feed(row.text);break;}
            if(row.kind==4){var hud=engine.Hud();maxActions=Math.Max(maxActions,hud.actions.Count);maxEffects=Math.Max(maxEffects,hud.effects.Count);}
        }
        if(engine.Team.Damage<=0||!engine.Agents.ContainsKey("Hughie")||maxActions==0||maxEffects==0||engine.Damage(true).rows.Count<3)throw new Exception("3.5.1 replay lost damage or overlay data");
        Equal(engine.Team.Recent.Sum(hit => hit.Recorded),expectedApplied,"Replay versus independently read applied native amounts");
        var report=ReportData.Load(folder,"3.5.1 recorded capture")??throw new Exception("3.5.1 report missing");
        if(report.Score==null||!report.Members.Any(m=>m.Name=="Hughie")||report.TotalDamage<=0)throw new Exception("3.5.1 settled report identity/score");
        Console.WriteLine($"PASS 3.5.1 replay: native damage {expectedApplied:R}, credited {engine.Team.Damage:R}; Hughie {engine.Agents["Hughie"].Damage:R}; action rows {maxActions}; effect rows {maxEffects}; score {report.Score}; buffs {engine.SetUptimes().Count}");
    }
}
