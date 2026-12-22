using System.Reflection;
using System.Text;
using LiveMeter;

static class Checks
{
    const string Sample = """{"avatars":[{"avatar_id":1091,"weapon":{"id":14109,"level":60,"refine":5},"drive_discs":[{"slot":1,"id":31041,"level":15,"star":5,"properties":[{"key":11103,"add_value":1},{"key":20103,"add_value":3}]}]}]}""";
    const string BattleInfo = """
        {"seq":25,"avatar_id_source":"fight_result","gameVersion":"CNBetaWin3.5.3","dataRevision":"21468887",
        """;
    const string Snapshot = """
        {"avatars":[{"avatar_id":1091,"weapon":{"id":14109,"level":60,"refine":5},
        "drive_discs":[{"slot":1,"id":31041,"level":15,"star":5,"properties":[
        {"key":11103,"base_value":550,"add_value":0},{"key":11103,"base_value":112,"add_value":2},
        {"key":20103,"base_value":240,"add_value":0}]}]}]}
        """;
    static readonly string DaSample = BattleInfo + """
        "encounter":{"mode":"da","phaseId":690551,"difficulty":"trial","bossSlot":3,"stageId":6900103,
        "zoneId":6905511,"layerId":69055103,"bossNameKey":"OfficialName_Monster_NotoriousPompey","selectedBuffIds":[69015501]},
        """ + Snapshot[1..];
    const string Preview = "Preview (no changes) for player 7\nAgent 1091\n  W-Engine 14109 L60 R5 inventory\n  Disc 1 (31041) created";
    static int count;
    static void Check(bool ok,string why)
    {
        if (!ok) throw new Exception(why);
        count++;
    }
    static T Field<T>(object target,string name) => (T)target.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(target);
    static void Reject(Action action)
    {
        try { action(); } catch (InvalidDataException) { count++; return; }
        throw new Exception("Expected rejection");
    }
    static async Task Pump(Func<bool> done)
    {
        var end = DateTime.UtcNow.AddSeconds(12);
        while (!done())
        {
            if (DateTime.UtcNow > end) throw new TimeoutException("UI did not complete");

            await Task.Delay(10);
        }
    }

    [STAThread]
    static int Main(string[] args)
    {
        // A test subprocess exercises the real argument list, output pipes, and cancellation.
        if (args.Length == 4 && args[0] == "loadout")
        {
            File.AppendAllText(Path.Combine(Path.GetDirectoryName(args[3])!, "calls.txt"), args[1]+"\n");
            string expected = Path.GetFileName(args[3]) == "endbattle_25_loadout.json" ? DaSample : Sample;
            if (Environment.GetEnvironmentVariable("REMIELLE_GAMESV_ADDRESS") != "127.0.0.1:15810" ||
                args[2] != "7" || !File.ReadAllBytes(args[3]).SequenceEqual(Encoding.UTF8.GetBytes(expected))) return 2;
            if (Environment.GetEnvironmentVariable("SLOW_TEST_CHILD") == "1") Thread.Sleep(30000);
            string mode = Environment.GetEnvironmentVariable("LOADOUT_TEST_MODE");
            if (args[1] == "preview" && mode == "reject")
            {
                Console.Error.WriteLine("error: no_space_left (0)");
                return 1;
            }
            if (args[1] == "preview" && mode == "malformed")
            {
                Console.Error.WriteLine(Preview.Replace("31041", "31042"));
                return 0;
            }
            string status = mode == "sync" ? "Applied but client sync failed. Reconnect to refresh equipment" : "Applied";
            string response = args[1] == "preview" ? Preview : Preview.Replace("Preview (no changes)",status);
            if (mode == "repeat") response = response.Replace("inventory","unchanged").Replace("created","unchanged");
            Console.Error.WriteLine(response);
            return 0;
        }
        LoadoutFile Parse(string json) => LoadoutFile.Parse("demo.json",Encoding.UTF8.GetBytes(json));
        var input = Parse(Sample);
        var card = LoadoutCard.Describe(input.Team.Single());
        Check(card.Mindscape == -1 && card.WeaponId == 14109 && card.WeaponRefine == 5, "imported engine, no assumed Mindscape");
        Check(card.DiscSets.SequenceEqual([310]) && card.Subs.SequenceEqual(["3 CRIT Rate"]), "partial disc summary");
        foreach (var (value, expected) in new[] { ("6",6), ("0",0), ("7",-1), ("\"6\"",-1) })
        {
            var a = Parse(Sample.Replace("\"avatar_id\"", $"\"mindscape\":{{\"level\":{value}}},\"avatar_id\""));
            Check(LoadoutCard.Describe(a.Team[0]).Mindscape == expected, "only valid file Mindscape");
        }
        Check(input.DiscCount == 1 && input.EngineCount == 1, "sample counts");
        var snapshot = Parse(Snapshot).Team.Single();
        var properties = snapshot.drive_discs.Single().properties;
        Check(properties[0].key == properties[1].key && properties[1].base_value == 112 &&
            properties[2].add_value == 0, "complete disc preserves both roles and zero rolls");
        foreach (var json in new[] { BattleInfo + Snapshot[1..], DaSample })
        {
            var battle = Parse(json);
            Check(battle.Team.Single().weapon == snapshot.weapon &&
                battle.Team[0].drive_discs.Single().properties.SequenceEqual(properties),
                "battle metadata leaves equipment unchanged");
        }
        Reject(() => Parse(Sample.Replace("\"add_value\":3", "\"add_value\":0")));
        Reject(() => Parse(Snapshot.Replace("\"base_value\":240,", "")));
        Reject(() => Parse(Snapshot.Replace("\"base_value\":112", "\"base_value\":550")));
        Reject(() => Parse(Snapshot.Replace("20103,\"base_value\":240", "11103,\"base_value\":112")));
        Reject(() => Parse(Snapshot.Replace("11103,\"base_value\":550", "12103,\"base_value\":79")));
        Reject(() => Parse(DaSample.Insert(1, "\"unrecognized\":true,")));
        Reject(() => Parse(DaSample.Insert(1, "\"dataRevision\":\"99999999\",")));
        Reject(() => Parse(DaSample.Replace("\"21468887\"", "21468887")));
        Reject(() => Parse(BattleInfo + "\"encounter\":true," + Sample[1..]));
        Reject(() => Parse(DaSample.Replace("\"refine\":5", "\"refine\":0")));
        foreach (var invalid in new[] { "null", "{}", """{"avatars":[]}""", Sample.Replace("1091","0"),
            Sample.Replace("14109","99999"), Sample.Replace("\"level\":60","\"level\":61"),
            Sample.Replace("\"refine\":5","\"refine\":0"), Sample.Replace("31041","31042"),
            Sample.Replace("20103","11103"), Sample.Replace("\"add_value\":3","\"add_value\":16"),
            Sample.Replace("\"add_value\":3","\"mystery\":3"), Sample.Replace("\"slot\":1","\"slot\":2,\"slot\":1") })
            Reject(() => Parse(invalid));
        var decoded = input.Decode(Preview,7,false);
        Check(decoded.Count("inventory")==1 && decoded.Count("created")==1 && !decoded.NeedsReconnect, "slot actions");
        Check(input.Decode(Preview.Replace("Preview (no changes)", "Applied but client sync failed. Reconnect to refresh equipment"),7,true).NeedsReconnect,"post-commit warning");
        Reject(() => input.Decode(Preview, 8, false));
        Reject(() => input.Decode(Preview, 7, true));
        Reject(() => input.Decode(Preview.Replace("created","sent"), 7,false));
        Reject(() => input.Decode(Preview.Replace("31041","31042"),7,false));
        Reject(() => input.Decode(Preview+"\nextra",7,false));
        Check(LoadoutFile.Failure("error: unknown_operation_tag (0)").Contains("Update both"), "legacy server");
        Check(LoadoutFile.Failure("invalid action provided").Contains("Update both"), "legacy CLI");
        Check(LoadoutFile.Failure("\u001b[31m\u001b[1merror\u001b[0m\u001b[2m\u001b[1m: \u001b[0mInvalid loadout (InvalidMainStat)\u0007\r\n") == "error: Invalid loadout (InvalidMainStat)", "native error formatting");
        if (args.Length == 1)
        {
            var actual = LoadoutFile.ReadAsync(args[0],default).GetAwaiter().GetResult();
            Check(actual.Team.Length == 3 && actual.DiscCount == 18 && actual.EngineCount == 3, "private full-team fixture");
            var builds = actual.Team.Select(LoadoutCard.Describe).ToArray();
            Check(builds.All(b => b.Mindscape == -1 && b.DiscSets.GroupBy(x => x).Select(g => g.Count()).Order().SequenceEqual([2,4])),
                "private fixture card sets, no inferred account state");
            Check(builds.All(b => b.Mains.Count == 3 && b.Subs.Count == 3 && b.Mains.All(x => !x.StartsWith("Stat "))),
                "all main stats and top three rolled substats resolved");
            Check(actual.Team.All(a=>a.drive_discs.Length==6 && a.drive_discs.All(d=>d.properties.Length==5)), "six complete discs per agent");
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Control.CheckForIllegalCrossThreadCalls = true;
        Exception failure = null;
        async void OnIdle(object sender, EventArgs e)
        {
            Application.Idle -= OnIdle;
            try { await CheckPanel(); }
            catch (Exception error) { failure = error; }
            finally { Application.ExitThread(); }
        }
        Application.Idle += OnIdle;
        Application.Run();
        if (failure != null) throw new Exception("Panel validation failed", failure);
        Console.WriteLine($"Passed {count} Loadout checks.");
        return 0;
    }

    static async Task CheckPanel()
    {
        using (var report = new ReportView { Size = new Size(1146,300) })
        using (var image = new Bitmap(1146,300))
        using (var graphics = Graphics.FromImage(image))
        {
            var agent = new RMember { Name = "Nicole", AvatarId = 1031, Mindscape = 6, WeaponId = 13103, WeaponRefine = 5,
                DiscSets = [334,334,334,334,316,316], Mains = ["CRIT DMG","ATK%","ER"], Damage = 100, Dps = 50, Share = 100 };
            report.SetData(new ReportData { Members = [agent], Duration = 2, TotalDamage = 100 });
            var paint = typeof(ReportView).GetMethod("Paint2",BindingFlags.Instance|BindingFlags.NonPublic)!;
            int[] Paint()
            {
                graphics.Clear(Color.Black);
                paint.Invoke(report,[graphics]);
                return Enumerable.Range(0,image.Height).SelectMany(y => Enumerable.Range(0,500).Select(x => image.GetPixel(x,y).ToArgb())).ToArray();
            }
            var before = Paint();
            agent.Damage = 123456;
            Check(!before.SequenceEqual(Paint()), "Report card still paints its battle-only damage line");
        }

        var drop = new DataObject();
        drop.SetData(DataFormats.FileDrop,new[]{"a.JSON"});
        Check(LoadoutPanel.SingleJson(drop)=="a.JSON","file drop");
        drop.SetData(DataFormats.FileDrop,new[]{"a.json","b.json"});
        Check(LoadoutPanel.SingleJson(drop)==null,"multiple files");
        drop.SetData(DataFormats.FileDrop,new[]{"a.jpg"});
        Check(LoadoutPanel.SingleJson(drop)==null,"wrong extension");

        var temp = Directory.CreateTempSubdirectory();
        string battlePath = Path.Combine(temp.FullName,"endbattle_25_loadout.json");
        var settings = Path.Combine(AppContext.BaseDirectory,"livemeter-ctl.txt");
        if (File.Exists(settings)) throw new Exception("Use an isolated test output directory without settings.");
        try
        {
            string path = Path.Combine(temp.FullName,"file with spaces.json");
            File.WriteAllText(path,Sample);
            var target = new LoadoutFile.Target(Environment.ProcessPath,7,"127.0.0.1:15810");
            Environment.SetEnvironmentVariable("REMIELLE_GAMESV_ADDRESS",target.Address);
            File.WriteAllLines(settings,[target.Exe,"7",AppContext.BaseDirectory]);
            using var ctl = new CtlTab();
            using var panel = new LoadoutPanel(ctl) { Size = new Size(1146,784) };
            string calls = Path.Combine(temp.FullName,"calls.txt");
            File.WriteAllText(calls,"");
            string Calls()
            {
                // The cancellation checks poll this file while the child appends its call.
                using var reader = new StreamReader(File.Open(calls, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
                return reader.ReadToEnd().TrimEnd('\n').Replace('\n', ',');
            }
            void Clear(string mode = null)
            {
                File.WriteAllText(calls,"");
                Environment.SetEnvironmentVariable("LOADOUT_TEST_MODE",mode);
            }
            Clear();
            var apply = Field<Pill>(panel,"apply");
            Check(panel.Controls.Cast<Control>().All(c=>c.AllowDrop),"all child surfaces accept drops");
            Check(!apply.Enabled,"no input");
            ctl.PlayerUid = "invalid";
            var members = Enumerable.Range(0,8).Select(i => new LoadoutFile.Agent(1000+i, new(14109,60,i%5+1)));
            File.WriteAllText(path,System.Text.Json.JsonSerializer.Serialize(new { avatars = members }));
            await panel.LoadFileAsync(path);
            var cards = Field<LoadoutCard[]>(panel,"cards");
            var next = Field<Pill>(panel,"next");
            var previous = Field<Pill>(panel,"previous");
            var details = Field<Table>(panel,"equipment");
            Check(cards[0].TabStop && next.Enabled && !previous.Enabled && cards[0].AccessibleDescription.Contains("R1"), "first team page");
            next.InvokeClick(); next.InvokeClick();
            Check(!next.Enabled && previous.Enabled && cards[0].AccessibleName.Contains("1006"), "last team page");
            typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(cards[1],[EventArgs.Empty]);
            Check(cards[1].TabStop && details.AccessibleDescription.Contains("Refinement 3"), "selecting eighth agent changes details");
            previous.InvokeClick();
            Check(cards[0].AccessibleName.Contains("1003") && details.AccessibleDescription.Contains("Refinement 4"), "return to middle page");
            typeof(Control).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(cards[0],[new KeyEventArgs(Keys.Left)]);
            Check(cards[2].TabStop && cards[2].AccessibleName.Contains("1002") && Calls()=="", "keyboard crosses pages without server calls");
            ctl.PlayerUid = "7";
            File.WriteAllText(path,Sample);
            Check(!panel.Controls.OfType<Pill>().Any(p=>p.Text=="Preview"),"no extra preview step");
            drop.SetData(DataFormats.FileDrop,new[]{path});
            var evt = new DragEventArgs(drop,0,0,0,DragDropEffects.Copy,DragDropEffects.None);
            typeof(Control).GetMethod("OnDragDrop",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(Field<Pill>(panel,"choose"),[evt]);
            bool Checking() => Field<CancellationTokenSource>(panel,"checking") != null;
            Task Idle() => Pump(()=>!Field<bool>(panel,"busy") && !Checking());
            await Idle();
            Check(apply.Enabled && Calls()=="preview" && details.AccessibleDescription.Contains("Inventory") &&
                details.AccessibleDescription.Contains("New"), "drop checks inventory only and populates actions");
            Clear();
            File.WriteAllText(battlePath, DaSample);
            await panel.LoadFileAsync(battlePath);
            Check(apply.Enabled && Calls()=="preview", "preview accepts the original DA loadout bytes");
            Clear();
            apply.InvokeClick(); await Idle();
            Check(Calls()=="preview,apply" && panel.AccessibleDescription.StartsWith("Applied for UID 7"),
                "apply passes the original DA loadout bytes to rmctl");
            await panel.LoadFileAsync(path);
            Clear("repeat");
            ctl.PlayerUid = "invalid";
            Check(!apply.Enabled && !details.AccessibleDescription.Contains("Inventory") && Calls()=="", "invalid target clears actions");
            ctl.PlayerUid = "8";
            ctl.PlayerUid = "7";
            Check(!apply.Enabled && Checking(), "UID check pending");
            await Idle();
            Check(apply.Enabled && Calls()=="preview" && details.AccessibleDescription.Contains("Unchanged"), "UID changes debounce and reload actions");
            Clear();
            apply.InvokeClick();
            Check(!apply.Enabled && apply.Text=="Checking…","validation feedback");
            apply.InvokeClick();
            await Idle();
            Check(Calls()=="preview,apply" && panel.AccessibleDescription.StartsWith("Applied for UID 7"), "one click and no double dispatch");
            Check(apply.Enabled && apply.Text=="Apply loadout","idle after apply");
            Clear("repeat");
            apply.InvokeClick(); await Idle();
            Check(Calls()=="preview,apply" && panel.AccessibleDescription.Contains("2 unchanged"),"repeat revalidates and reports unchanged");
            Clear("sync");
            apply.InvokeClick(); await Idle();
            Check(Calls()=="preview,apply" && panel.AccessibleDescription.Contains("Reconnect"),"committed but sync failed");
            Clear("reject");
            apply.InvokeClick(); await Idle();
            Check(Calls()=="preview" && panel.AccessibleDescription.Contains("inventory space"),"failed validation never applies");
            Check(!apply.Enabled && !details.AccessibleDescription.Contains("Unchanged"), "failed recheck clears actions");
            Clear("malformed");
            await panel.LoadFileAsync(path);
            apply.InvokeClick(); await Idle();
            Check(Calls()=="preview" && panel.AccessibleDescription.Contains("Unexpected validation"),"invalid validation response never applies");
            Check(!apply.Enabled, "bad preview cannot be applied");
            Clear("reject");
            await panel.LoadFileAsync(path);
            Check(!apply.Enabled && Calls()=="preview" && panel.AccessibleDescription.Contains("inventory space"),"server rejected automatic check");
            Clear();
            await panel.LoadFileAsync(path);
            Clear();
            apply.InvokeClick();
            ctl.PlayerUid = "8";
            ctl.PlayerUid = "7";
            await Idle();
            Check(Calls()=="preview,preview" && apply.Enabled && panel.AccessibleDescription.Contains("Nothing was applied"),"changing player back still cancels and refreshes");
            Clear();
            void ChangeServer(object sender, EventArgs e)
            {
                if (apply.Text=="Applying…") Environment.SetEnvironmentVariable("REMIELLE_GAMESV_ADDRESS","127.0.0.1:15811");
            }
            apply.TextChanged += ChangeServer;
            apply.InvokeClick(); await Idle();
            apply.TextChanged -= ChangeServer;
            Environment.SetEnvironmentVariable("REMIELLE_GAMESV_ADDRESS",target.Address);
            Check(Calls()=="preview,preview" && !apply.Enabled && !details.AccessibleDescription.Contains("Inventory"),"server changed between stages, old actions invalid");
            Clear();
            await panel.LoadFileAsync(path);
            Check(Calls()=="preview" && apply.Enabled,"server restored");
            Clear();
            void ChangeFile(object sender, EventArgs e)
            {
                if (apply.Text=="Applying…") File.AppendAllText(path," ");
            }
            apply.TextChanged += ChangeFile;
            apply.InvokeClick(); await Idle();
            apply.TextChanged -= ChangeFile;
            Check(Calls()=="preview" && panel.AccessibleDescription.Contains("file changed"),"file changed between stages");
            Clear();
            apply.InvokeClick(); await Idle();
            Check(Calls()=="" && panel.AccessibleDescription.Contains("file changed") && !apply.Enabled,"stale input disabled");
            File.WriteAllText(path,Sample);
            await panel.LoadFileAsync(path);
            Clear();
            File.AppendAllText(path," ");
            apply.InvokeClick(); await Idle();
            Check(Calls()=="" && panel.AccessibleDescription.Contains("file changed") && !apply.Enabled,"changed file rejected before validation");
            File.WriteAllText(path,"{}");
            await panel.LoadFileAsync(path);
            Check(!apply.Enabled && Calls()=="","invalid replacement loses previous team");
            File.WriteAllText(path,Sample);
            await panel.LoadFileAsync(path);
            Check(apply.Enabled && Calls()=="preview","reloading checks inventory and enables one-click apply");
            Clear();
            Environment.SetEnvironmentVariable("SLOW_TEST_CHILD","1");
            var stale = panel.LoadFileAsync(path);
            await Pump(()=>Calls()=="preview");
            Check(Checking() && !apply.Enabled && Field<Pill>(panel,"choose").Enabled,"auto check can be superseded");
            ctl.PlayerUid = "invalid";
            await stale;
            Check(!apply.Enabled && Field<LoadoutFile.Result>(panel,"result")==null && Calls()=="preview","cancelled player check ignored");
            Clear();
            ctl.PlayerUid = "7";
            await Pump(()=>Calls()=="preview");
            Environment.SetEnvironmentVariable("SLOW_TEST_CHILD",null);
            Clear("repeat");
            await panel.LoadFileAsync(path);
            Check(Calls()=="preview" && apply.Enabled && details.AccessibleDescription.Contains("Unchanged"),"replacement supersedes slow preview");
            Environment.SetEnvironmentVariable("SLOW_TEST_CHILD","1");
            using var cancel = new CancellationTokenSource(250);
            var task = Task.Run(()=>LoadoutFile.Parse(path,Encoding.UTF8.GetBytes(Sample)).RunAsync(target,false,cancel.Token));
            await Pump(()=>task.IsCompleted);
            Check(task.IsCanceled,"cancelled child process");
            Clear();
            apply.InvokeClick();
            Check(!apply.Enabled, "commands disabled during validation");
            panel.Dispose();
            await Idle();
            Check(panel.IsDisposed && !Calls().Contains("apply"),"disposing cancels pending validation");
        }
        finally
        {
            File.Delete(settings);
            File.Delete(battlePath);
            File.Delete(Path.Combine(temp.FullName,"file with spaces.json"));
            File.Delete(Path.Combine(temp.FullName,"calls.txt"));
            temp.Delete();
        }
    }
}
