namespace LiveMeter;

sealed class LoadoutPanel : GlassControl
{
    readonly CtlTab ctl;
    readonly Field uid = new("Player UID") { GuiRadius = 7 };
    readonly ServerChip server = new();
    readonly Pill folder = new("Server folder"), choose = new("Choose JSON file"),
        apply = new("Apply loadout");
    readonly LoadoutCard[] cards = [new(), new(), new()];
    readonly Pill previous = new("Previous") { ShowCommandState = true, Visible = false },
        next = new("Next") { ShowCommandState = true, Visible = false };
    RMember[] members = [];
    int First => selected / cards.Length * cards.Length;
    readonly Table equipment = new(new Col("EQUIPMENT", 0, true), new Col("LEVEL", 70, true),
        new Col("MAIN STAT", 126, true), new Col("SUBSTATS · ROLLS", 230, true), new Col("ACTION", 105, true))
    {
        GuiColumns = [205, 68, 130, 231, 108], GuiExpandColumns = true, GuiWrapColumn = 3, GuiLinePairs = true,
        GuiRowHeight = 38, Empty = "Select a loadout to see its W-Engines and discs.",
        AccessibleName = "Equipment for the selected agent"
    };
    readonly ToolTip tip = new();
    readonly CancellationTokenSource closed = new();
    LoadoutFile file;
    LoadoutFile.Result result;
    CancellationTokenSource checking;
    LoadoutFile.Target checkedTarget;
    (LoadoutFile.Target target, bool installed, bool running) observed;
    int selected, targetVersion;
    readonly System.Windows.Forms.Timer poll = new() { Interval = 2000 };
    bool busy, dragging, syncing;
    string message = "Choose a file to get started.";
    Color messageColor = GuiTheme.Dim;
    float W => Width / S;
    float H => Height / S;
    string Address => Environment.GetEnvironmentVariable("REMIELLE_GAMESV_ADDRESS") ?? "127.0.0.1:15810";
    LoadoutFile.Target Target => uint.TryParse(uid.Box.Text.Trim(), out uint id) && id > 0
        ? new(ctl.ControlPath, id, Address) : null;

    public LoadoutPanel(CtlTab controls)
    {
        ctl = controls;
        SuspendLayout();
        Controls.AddRange([server, uid, folder, choose, .. cards, previous, next, equipment, apply]);
        GuiTheme.Apply(this);
        foreach (var child in new GlassControl[] { server, uid, folder, apply }) child.GuiBackColor = GuiTheme.Surface;
        foreach (var button in new[] { folder, choose, apply }) button.ShowCommandState = true;
        choose.GuiBackColor = GuiTheme.Control;
        uid.Box.AccessibleName = "Player UID";
        folder.AccessibleName = "Choose server folder";
        choose.AccessibleName = "Choose loadout JSON file";
        apply.AccessibleName = "Apply loadout to all listed agents";
        int order = 0;
        foreach (Control c in Controls) c.TabIndex = order++;
        HookDrop(this);
        previous.Click += (_, _) => SelectAgent(First - cards.Length);
        next.Click += (_, _) => SelectAgent(First + cards.Length);
        foreach (var card in cards)
        {
            card.Click += (_, _) => SelectAgent(First + Array.IndexOf(cards, card));
            card.MouseWheel += (_, e) => SelectAgent(selected - Math.Sign(e.Delta));
            card.PreviewKeyDown += (_, e) =>
            {
                if (e.KeyCode is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End) e.IsInputKey = true;
            };
            card.KeyDown += (_, e) =>
            {
                int index = e.KeyCode switch
                {
                    Keys.Up or Keys.Left => selected - 1, Keys.Down or Keys.Right => selected + 1,
                    Keys.Home => 0, Keys.End => members.Length - 1, _ => -1
                };
                if (index >= 0) SelectAgent(index);
                e.Handled = true;
            };
        }
        choose.Click += async (_, _) =>
        {
            using var picker = new OpenFileDialog { Filter = "Loadout JSON (*.json)|*.json", Title = "Choose loadout", RestoreDirectory = true };
            if (picker.ShowDialog(this) == DialogResult.OK) await LoadFileAsync(picker.FileName);
        };
        folder.Click += (_, _) =>
        {
            if (ctl.ChooseControlFolder() is string error) SetMessage(error, Color.FromArgb(255, 120, 110));
        };
        uid.Box.TextChanged += (_, _) => { if (!syncing) ctl.PlayerUid = uid.Box.Text; };
        ctl.TargetChanged += ChangeTarget;
        poll.Tick += (_, _) => RefreshServer(recheck: true);
        VisibleChanged += (_, _) =>
        {
            if (IsDisposed || Disposing) return;
            poll.Enabled = Visible;
            if (Visible) RefreshServer(recheck: true);
        };
        apply.Click += async (_, _) => await ApplyAsync();
        ChangeTarget();
        ResumeLayout();
    }

    void HookDrop(Control c)
    {
        c.AllowDrop = true;
        c.DragEnter += (_, e) =>
        {
            dragging = !busy && SingleJson(e.Data) != null;
            e.Effect = dragging ? DragDropEffects.Copy : DragDropEffects.None;
            if (!busy && !dragging) SetMessage("Drop one .json file at a time.", GuiTheme.Dim);
            Invalidate();
        };
        c.DragLeave += (_, _) => { dragging = false; Invalidate(); };
        c.DragDrop += async (_, e) =>
        {
            dragging = false;
            Invalidate();
            if (!busy && SingleJson(e.Data) is string path) await LoadFileAsync(path);
        };
        foreach (Control child in c.Controls) HookDrop(child);
    }

    internal static string SingleJson(IDataObject data) =>
        data?.GetData(DataFormats.FileDrop) is string[] { Length: 1 } files &&
        string.Equals(Path.GetExtension(files[0]), ".json", StringComparison.OrdinalIgnoreCase) ? files[0] : null;

    void RefreshServer(bool recheck = false)
    {
        bool running = ctl.IsServerRunning;
        bool configured = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("REMIELLE_GAMESV_ADDRESS"));
        server.Set(running && !configured, configured ? "Custom server" : running ? "Server running" : "Server not running");
        tip.SetToolTip(folder, string.IsNullOrEmpty(ctl.ControlPath) ? "Select the folder with rmctl.exe" : ctl.ControlPath);
        var state = (Target, File.Exists(ctl.ControlPath), !configured && running);
        if (recheck && !busy && file != null && state != observed)
        {
            Interlocked.Increment(ref targetVersion);
            _ = CheckInventoryAsync();
        }
        observed = state;
        Invalidate();
    }

    void ChangeTarget()
    {
        Interlocked.Increment(ref targetVersion);
        syncing = true;
        if (uid.Box.Text.Trim() != ctl.PlayerUid) uid.Box.Text = ctl.PlayerUid;
        syncing = false;
        RefreshServer();
        if (!busy) _ = CheckInventoryAsync(debounce: true);
    }

    void ClearActions()
    {
        checking?.Cancel();
        checking = null;
        checkedTarget = null;
        result = null;
        RefreshRows();
        Buttons();
    }

    async Task CheckInventoryAsync(bool debounce = false, string previousStatus = null)
    {
        ClearActions();
        var input = file;
        if (input == null) return;
        var target = Target;
        // A pending Apply may have finished for another UID while CTL changed targets.
        // Keep its outcome distinct from the new player's read-only check.
        string Status(string text) => previousStatus == null ? text : $"{previousStatus}   ·   {text}";
        if (target == null || !File.Exists(target.Exe))
        {
            SetMessage(Status(target == null ? "Enter a valid player UID." :
                "Choose the server folder containing rmctl.exe."), GuiTheme.Dim);
            return;
        }

        using var pending = CancellationTokenSource.CreateLinkedTokenSource(closed.Token);
        checking = pending;
        var token = pending.Token;
        bool Current() => !token.IsCancellationRequested && checking == pending && input == file && target == Target;
        SetMessage(Status($"Checking inventory for UID {target.Uid}…"), GuiTheme.Dim);
        try
        {
            if (debounce) await Task.Delay(400, token);
            var reply = await Task.Run(() => input.RunAsync(target, false, token), token);
            if (!Current()) return;
            result = reply;
            checkedTarget = target;
            RefreshRows();
            SetMessage(Status($"Ready for UID {target.Uid}   ·   {Totals(reply)}"), GuiTheme.Dim);
        }
        catch (Exception e)
        {
            if (Current()) SetMessage(Status(e.Message), Color.FromArgb(255, 120, 110));
        }
        finally
        {
            if (checking == pending && !token.IsCancellationRequested)
            {
                checking = null;
                Buttons();
            }
        }
    }

    static string Totals(LoadoutFile.Result reply) =>
        $"{reply.Count("created")} new  ·  {reply.Count("inventory")} from inventory  ·  {reply.Count("unchanged")} unchanged";

    void SetMessage(string text, Color color)
    {
        message = text;
        messageColor = color;
        AccessibleDescription = text;
        tip.SetToolTip(this, text);
        Invalidate();
    }

    bool CanApply => file != null && result != null && checking == null && checkedTarget == Target && File.Exists(ctl.ControlPath);

    void Buttons()
    {
        uid.Enabled = folder.Enabled = choose.Enabled = !busy;
        choose.Primary = file == null && !busy;
        apply.Enabled = !busy && CanApply;
        apply.Primary = apply.Enabled;
        foreach (var c in new[] { choose, apply }) c.Invalidate();
    }

    internal async Task LoadFileAsync(string path)
    {
        if (busy || IsDisposed) return;
        busy = true;
        file = null;
        members = [];
        tip.SetToolTip(choose, null);
        selected = 0;
        ClearActions();
        SetMessage("Reading loadout…", GuiTheme.Dim);
        var token = closed.Token;
        try
        {
            var opened = await Task.Run(() => LoadoutFile.ReadAsync(path, token), token);
            if (token.IsCancellationRequested) return;
            members = opened.Team.Select(LoadoutCard.Describe).ToArray();
            file = opened;
            tip.SetToolTip(choose, opened.Path);
            RefreshRows();
            RefreshServer();
        }
        catch (Exception e) { if (!token.IsCancellationRequested) SetMessage(e.Message, Color.FromArgb(255, 120, 110)); }
        finally { busy = false; if (!token.IsCancellationRequested) Buttons(); }
        if (file != null && !token.IsCancellationRequested) await CheckInventoryAsync();
    }

    async Task ApplyAsync()
    {
        if (busy || IsDisposed || !CanApply) return;
        int version = targetVersion;
        var target = Target;
        var token = closed.Token;
        var input = file;
        busy = true;
        ClearActions();
        apply.Text = "Checking…";
        SetMessage($"Checking the loadout and inventory for UID {target.Uid}…", GuiTheme.Dim);
        try
        {
            // The first call is read-only. Decode checks every requested slot and UID.
            // Both calls compare the current file to the originally displayed bytes.
            await Task.Run(() => input.RunAsync(target, false, token), token);
            if (token.IsCancellationRequested) return;
            if (version != targetVersion || file != input || target != Target)
            {
                SetMessage("The file, player or server changed during validation. Nothing was applied.", GuiTheme.Dim);
                return;
            }

            apply.Text = "Applying…";
            SetMessage($"Applying team equipment to UID {target.Uid}…", GuiTheme.Dim);
            // Check again immediately before starting the mutating subprocess,
            // after its file read. The callback only reads thread-safe state.
            bool StillCurrent() => Volatile.Read(ref targetVersion) == version && Address == target.Address;
            var reply = await Task.Run(() => input.RunAsync(target, true, token, StillCurrent), token);
            if (token.IsCancellationRequested) return;
            // A different target may have been selected in CTL while the reply
            // was in flight. Report the original UID without relabeling its gear.
            if (version == targetVersion && file == input && target == Target)
            {
                result = reply;
                checkedTarget = target;
                RefreshRows();
            }
            SetMessage(reply.NeedsReconnect ? $"Applied to UID {target.Uid}. Reconnect to refresh equipment." :
                $"Applied for UID {target.Uid}   ·   {Totals(reply)}", reply.NeedsReconnect ? GuiTheme.Accent : GuiTheme.Good);
        }
        catch (Exception e)
        {
            if (!token.IsCancellationRequested) SetMessage(e.Message, Color.FromArgb(255, 120, 110));
        }
        finally
        {
            busy = false;
            if (!token.IsCancellationRequested)
            {
                apply.Text = "Apply loadout";
                RefreshServer();
                Buttons();
                if (targetVersion != version || target != Target)
                    _ = CheckInventoryAsync(debounce: true, previousStatus: message);
            }
        }
    }

    void SelectAgent(int index)
    {
        if (file == null || index < 0 || index >= file.Team.Length) return;
        selected = index;
        RefreshRows();
        cards[selected - First].Focus();
    }

    static string Stat(int id) => CtlData.Stats.FirstOrDefault(x => x.Id == id)?.Name ?? $"ID {id}";
    string ActionAt(int slot) => result?.Actions[selected][slot] switch
    {
        "inventory" => "Inventory", "created" => "New", "unchanged" => "Unchanged", _ => "—"
    };

    void RefreshRows()
    {
        var team = file?.Team ?? [];
        for (int i = 0; i < cards.Length; i++)
        {
            cards[i].ShowMember(members.ElementAtOrDefault(First + i), First + i == selected && file != null);
            tip.SetToolTip(cards[i], cards[i].AccessibleDescription);
        }
        previous.Visible = next.Visible = team.Length > cards.Length;
        previous.Enabled = First > 0;
        next.Enabled = First + cards.Length < team.Length;
        var rows = new List<Row>();
        if (file != null)
        {
            var a = team[selected];
            if (a.weapon is LoadoutFile.Engine w)
            {
                var name = LoadoutCard.Lookup(CtlData.Weapons, w.id);
                rows.Add(new Row { Cells = [name, w.level.ToString(), "W-Engine", $"Refinement {w.refine}", ActionAt(0)],
                    GuiTooltip = $"{name} · ID {w.id} · Level {w.level} · R{w.refine}", Bar = -1 });
            }
            foreach (var d in a.drive_discs)
            {
                var name = LoadoutCard.Lookup(CtlData.Disks, d.id / 100);
                var rolls = d.properties.Skip(1).Select(p => $"{Stat(p.key)} ×{p.add_value}");
                var subs = string.Join("\n", rolls.Chunk(2).Select(pair => string.Join("  ·  ",pair)));
                rows.Add(new Row { Cells = [$"{d.slot}   {name}", d.level.ToString(), Stat(d.properties[0].key), subs, ActionAt(d.slot)],
                    GuiTooltip = $"{name} · ID {d.id} · {d.star}★\n{Stat(d.properties[0].key)}\n{subs}", Bar = -1 });
            }
        }
        PerformLayout();
        equipment.SetRows(rows);
        equipment.AccessibleDescription = string.Join(". ", rows.Select(r => string.Join(", ", r.Cells)));
        Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (ctl == null) return;
        int P(float v) => (int)Math.Round(v * S);
        void Place(Control c, float x, float y, float w, float h) =>
            c.SetBounds(P(x), P(y), Math.Max(1,P(w)), Math.Max(1,P(h)));
        Place(server, 20, 14, 174, 38);
        Place(uid, 302, 14, 156, 38);
        Place(folder, W-176, 14, 156, 38);
        Place(choose, W-210, 94, 190, 40);
        int columns = Math.Clamp(members.Length, 1, cards.Length);
        float width = (W - 14 * (columns - 1)) / columns;
        for (int i = 0; i < cards.Length; i++)
            Place(cards[i], i * (width + 14), 164, width, 184);
        Place(previous, W-192, 354, 102, 30);
        Place(next, W-80, 354, 80, 30);
        Place(equipment, 0, 390, W, H-482);
        Place(apply, W-206, H-59, 186, 38);
        Invalidate();
    }

    static string FileTitle(string path, float available)
    {
        string name = Path.GetFileName(path);
        if (GuiRaster.InkSize(name,18,true).Width <= available) return name;
        var positions = System.Globalization.StringInfo.ParseCombiningCharacters(name);
        int start = 0, end = positions.Length;
        while (start + 1 < end)
        {
            int mid = (start + end) / 2;
            if (GuiRaster.InkSize(name[..positions[mid]] + "….json",18,true).Width <= available) start = mid;
            else end = mid;
        }
        return name[..positions[start]] + "….json";
    }

    protected override void Paint2(Graphics g)
    {
        static string Count(int n,string name) => $"{n} {name}{(n == 1 ? "" : "s")}";
        int dpi = GuiScale.Dpi(DeviceDpi);
        RectangleF R(float x,float y,float w,float h) => new(x*S,y*S,w*S,h*S);
        void Label(string t, float x,float y,float w,float h,float px,Color color,bool bold = false) =>
            GuiTheme.Label(g,t,px,color,R(x,y,w,h),dpi,bold);
        GuiTheme.Card(g,R(0,0,W,66),GuiTheme.Surface,12*S);
        Label("Player UID",205,14,90,38,13,GuiTheme.Dim);
        Label(Address,482,14,W-680,38,13,GuiTheme.Dim);
        GuiTheme.Card(g,R(0,78,W,72),GuiTheme.Control,12*S);
        if (dragging) GuiGlass.Focus(g,R(0,78,W,72),12*S);
        Label(dragging ? "Drop to review" : file == null ? "Drop a loadout JSON here" : FileTitle(file.Path,W-270),
            22,85,W-266,32,18,dragging ? GuiTheme.Accent : GuiTheme.Text,true);
        Label(file == null ? "Review the team before making any changes." :
            $"{Count(file.Team.Length,"agent")}   ·   {Count(file.EngineCount,"W-Engine")}   ·   {Count(file.DiscCount,"drive disc")}",
            22,115,W-266,28,13,GuiTheme.Dim);
        if (file == null)
        {
            GuiTheme.Card(g,R(0,164,W,184),GuiTheme.Surface,12*S);
            GuiTheme.Label(g,"Drop a file to see the team and inspect each agent’s build.",14,GuiTheme.Dim,
                R(0,164,W,184),dpi,false,true);
        }
        Label(file == null ? "EQUIPMENT" : members[selected].Name.ToUpperInvariant()+"  /  EQUIPMENT",
            0,354,W-340,30,12,GuiTheme.Dim);
        if (members.Length > cards.Length)
            Label($"Page {First/cards.Length+1} of {(members.Length+cards.Length-1)/cards.Length}",W-300,354,100,30,13,GuiTheme.Dim);
        GuiTheme.Card(g,R(0,H-80,W,80),GuiTheme.Surface,10*S);
        Label("COMMAND ACTIVITY",20,H-68,W-257,22,11,GuiTheme.Dim,true);
        Label(message,20,H-46,W-257,32,13,messageColor);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !closed.IsCancellationRequested)
        {
            ctl.TargetChanged -= ChangeTarget;
            poll.Dispose();
            checking?.Cancel();
            closed.Cancel();
            closed.Dispose();
            tip.Dispose();
        }
        base.Dispose(disposing);
    }
}
