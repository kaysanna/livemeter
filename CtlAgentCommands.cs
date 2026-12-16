using System.Text.Json;

namespace LiveMeter;

static class CtlAgentCommands
{
    // Target limits from the supported server's AvatarSpecialAwakenTemplateTb.
    public static readonly IReadOnlyDictionary<int, int> PotentialMax = LoadPotentialMax();

    static IReadOnlyDictionary<int, int> LoadPotentialMax()
    {
        using var stream = typeof(CtlAgentCommands).Assembly.GetManifestResourceStream("ctl.potentials.json");
        return stream == null ? new Dictionary<int, int>() : JsonSerializer.Deserialize<Dictionary<int, int>>(stream) ?? new();
    }

    public static string AgentId(string selection) => (selection ?? "").Split('·').Last().Trim();

    static bool Identity(string uid, string selection, out string id, out string error)
    {
        id = AgentId(selection);
        error = "";
        if (!uint.TryParse(uid, out var player) || player == 0) error = "Player UID must be a positive number.";
        else if (!uint.TryParse(id, out var agent) || agent == 0) error = "Choose an agent or enter a positive agent ID.";
        return error.Length == 0;
    }

    public static bool TryPotential(string uid, string selection, string level, out string[] args, out string error)
    {
        args = Array.Empty<string>();
        if (!Identity(uid, selection, out var id, out error)) return false;
        if (!int.TryParse(id, out var avatar) || !PotentialMax.TryGetValue(avatar, out var max))
        { error = "This agent has no Potential levels in the supported server."; return false; }
        if (!uint.TryParse(level.Split('·')[0].Trim(), out var target) || target > max)
        { error = $"Choose a Potential level from 0 to {max}."; return false; }
        args = new[] { "set-avatar-potential", uid.Trim(), id, target.ToString(System.Globalization.CultureInfo.InvariantCulture) };
        return true;
    }

    /// <summary>
    /// rmctl's loadout import, like AzureCTL's: "preview" checks the whole file on the server and says what it would keep,
    /// reuse and create; "apply" dresses the listed agents in one step. The file is a server endbattle_&lt;n&gt;_loadout.json
    /// or an optimizer export in the same shape.
    /// </summary>
    public static bool TryLoadout(string uid, bool apply, string file, out string[] args, out string error)
    {
        args = Array.Empty<string>();
        error = "";
        if (!uint.TryParse(uid, out var player) || player == 0) error = "Player UID must be a positive number.";
        else if (string.IsNullOrWhiteSpace(file) || !File.Exists(file)) error = "Choose a loadout file.";
        if (error.Length > 0) return false;
        args = new[] { "loadout", apply ? "apply" : "preview", uid.Trim(), Path.GetFullPath(file) };
        return true;
    }

    public static bool TryUnlock(string uid, string selection, out string[] args, out string error)
    {
        args = Array.Empty<string>();
        if (!Identity(uid, selection, out var id, out error)) return false;
        args = new[] { "unlock-avatar", uid.Trim(), id };
        return true;
    }
}
