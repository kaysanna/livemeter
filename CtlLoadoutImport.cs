namespace LiveMeter;

/// <summary>
/// Import loadout, as AzureCTL does it: pick a loadout file (the server's endbattle_&lt;n&gt;_loadout.json, or an optimizer
/// export in the same shape), let the server check all of it and say what it would keep, reuse and create, then confirm to
/// apply it in one step. Only the agents in the file change; discs and W-Engines they stop wearing stay in the inventory,
/// and nothing another agent wears is taken.
/// </summary>
sealed partial class CtlTab
{
    readonly Pill importLoadout = new("Import loadout…");

    void InitializeLoadoutImport()
    {
        Controls.Add(importLoadout);
        importLoadout.Click += (_, _) => ImportLoadout();
    }

    void ImportLoadout()
    {
        if (!File.Exists(rmctl)) { Err("rmctl.exe not found - press Server folder… and pick your server folder"); return; }
        using var d = new OpenFileDialog { Filter = "Loadout (*.json)|*.json|All files|*.*", Title = "Pick a loadout: endbattle_<n>_loadout.json or an optimizer export" };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        if (!CtlAgentCommands.TryLoadout(uid, false, d.FileName, out var preview, out var error)) { Err(error); return; }
        CtlAgentCommands.TryLoadout(uid, true, d.FileName, out var apply, out _);
        var exe = rmctl; var file = Path.GetFileName(d.FileName);
        new Thread(() =>
        {
            if (!Exec(exe, preview, out var plan)) { Post("If rmctl doesn't know \"loadout\", this server has no loadout import yet.", true, true); return; }
            BeginInvoke((Action)(() =>
            {
                var question = plan + Environment.NewLine + Environment.NewLine + "Apply " + file + " to player " + uid + " now?";
                var answer = MessageBox.Show(this, question, "Import loadout", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer == DialogResult.Yes) RunAll(new List<string[]> { apply });
            }));
        }) { IsBackground = true }.Start();
    }
}
