using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LiveMeter;

// Keep the exact bytes that were reviewed. rmctl validates the same file against
// the server templates, including stat bases and the weapon modification stage.
sealed class LoadoutFile
{
    public sealed record Property(int key, int add_value, int? base_value = null);
    public sealed record Disc(int slot, int id, int level, int star, Property[] properties, uint? uid = null);
    public sealed record Engine(int id, int level, int refine, int? star = null, uint? uid = null);
    public sealed record Agent(int avatar_id, Engine weapon = null, Disc[] drive_discs = null,
        JsonElement? mindscape = null, JsonElement? potential = null);
    // Battle metadata travels with the reviewed file. Only avatars supply equipment.
    sealed record Document(Agent[] avatars, string source = null, ulong? seq = null,
        string avatar_id_source = null, string client_version = null,
        string gameVersion = null, string dataRevision = null, Dictionary<string, JsonElement> encounter = null);

    public const int MaxBytes = 256 * 1024;
    public readonly string Path;
    public readonly Agent[] Team;
    public readonly int DiscCount;
    public readonly int EngineCount;
    readonly byte[] content;

    static readonly JsonSerializerOptions options = new()
    {
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    LoadoutFile(string path, byte[] bytes, Agent[] team)
    {
        Path = path;
        Team = team;
        content = bytes;
        DiscCount = team.Sum(x => x.drive_discs.Length);
        EngineCount = team.Count(x => x.weapon != null);
    }

    public static LoadoutFile Parse(string path, byte[] bytes)
    {
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Choose a JSON file up to 256 KB.");
        Document doc;
        try { doc = JsonSerializer.Deserialize<Document>(bytes, options); }
        catch (JsonException e) { throw new InvalidDataException($"Check the loadout JSON at {e.Path ?? "the start of the file"}."); }
        if (doc?.avatars is not { Length: >= 1 and <= 8 } team)
            throw new InvalidDataException("List one to eight agents in avatars.");
        var ids = new HashSet<int>();
        for (int i = 0; i < team.Length; i++)
        {
            var a = team[i];
            if (a == null || a.avatar_id <= 0 || !ids.Add(a.avatar_id))
                throw new InvalidDataException($"Check the agent ID in row {i + 1}. Each agent can appear once.");
            if (a.weapon is Engine w && (w.id is < 1 or > 65535 || w.level is < 1 or > 60 ||
                w.refine is < 1 or > 5 || w.star is < 1 or > 5))
                throw new InvalidDataException($"Check the W-Engine for agent {a.avatar_id}.");
            var discs = a.drive_discs ?? [];
            if (a.weapon == null && discs.Length == 0) throw new InvalidDataException($"Agent {a.avatar_id} has no equipment.");
            var slots = new HashSet<int>();
            foreach (var d in discs)
            {
                if (d == null || d.id is < 1 or > 65535 || d.slot is < 1 or > 6 || !slots.Add(d.slot) ||
                    d.id % 10 != d.slot || d.level is < 0 or > 15 || d.star is < 0 or > 5 ||
                    d.properties is not { Length: >= 1 and <= 5 })
                    throw new InvalidDataException($"Check disc IDs, levels, slots and properties for agent {a.avatar_id}.");
                // rmctl permits a zero roll or a main stat repeated as a substat
                // only when every base is present and matches its role.
                bool completeBases = d.properties.All(p => p?.base_value != null);
                var substats = new HashSet<int>();
                for (int j = 0; j < d.properties.Length; j++)
                {
                    var p = d.properties[j];
                    if (p == null || p.key is < 1 or > 65535 || p.add_value is < 0 or > 15 ||
                        (j == 0 ? p.add_value > 1 : !substats.Add(p.key) ||
                            (!completeBases && (p.add_value == 0 || p.key == d.properties[0].key))))
                        throw new InvalidDataException($"Check agent {a.avatar_id}, disc {d.slot}, property {j + 1}.");
                    if (p.base_value is int value)
                    {
                        var stat = CtlData.Stats.FirstOrDefault(s => s.Id == p.key);
                        if (stat == null || (j == 0 ? !stat.Slots.Contains(d.slot) || stat.Main != value : stat.Sub != value))
                            throw new InvalidDataException($"Check agent {a.avatar_id}, disc {d.slot}, property {j + 1} base value.");
                    }
                }
            }
            team[i] = a with { drive_discs = discs.OrderBy(d => d.slot).ToArray() };
        }
        return new(path, bytes.ToArray(), team);
    }

    static FileStream Open(string path)
    {
        if (!string.Equals(System.IO.Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a single .json file.");
        return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 8192, FileOptions.Asynchronous);
    }

    public static async Task<LoadoutFile> ReadAsync(string path, CancellationToken token)
    {
        using var file = Open(path);
        if (file.Length > MaxBytes) throw new InvalidDataException("Choose a JSON file up to 256 KB.");
        var bytes = new byte[file.Length];
        await file.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        return Parse(System.IO.Path.GetFullPath(path), bytes);
    }

    public sealed record Target(string Exe, uint Uid, string Address);
    public sealed record Result(string[][] Actions, bool NeedsReconnect)
    {
        public int Count(string action) => Actions.Sum(row => row.Count(x => x == action));
    }

    public Result Decode(string text, uint uid, bool apply)
    {
        var lines = text.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        int pos = 0;
        string Next() => pos < lines.Length ? lines[pos++] : "";
        string first = Next();
        bool stale = apply && first == $"Applied but client sync failed. Reconnect to refresh equipment for player {uid}";
        InvalidDataException Unexpected() => new(apply ? "Unexpected reply. Check equipment before applying again." :
            "Unexpected validation reply. Update rmctl and the game server together.");
        if (!stale && first != $"{(apply ? "Applied" : "Preview (no changes)")} for player {uid}") throw Unexpected();
        string Action(string prefix)
        {
            string line = Next();
            if (!line.StartsWith(prefix, StringComparison.Ordinal)) throw Unexpected();
            string value = line[prefix.Length..];
            return value is "unchanged" or "inventory" or "created" ? value : throw Unexpected();
        }
        var rows = new List<string[]>();
        foreach (var a in Team)
        {
            if (Next() != $"Agent {a.avatar_id}") throw Unexpected();
            var row = new string[7];
            if (a.weapon is Engine w) row[0] = Action($"W-Engine {w.id} L{w.level} R{w.refine} ");
            foreach (var d in a.drive_discs) row[d.slot] = Action($"Disc {d.slot} ({d.id}) ");
            rows.Add(row);
        }
        if (pos != lines.Length) throw Unexpected();
        return new(rows.ToArray(), stale);
    }

    public static string Failure(string output)
    {
        output = System.Text.RegularExpressions.Regex.Replace(output, @"\x1B\[[0-?]*[ -/]*[@-~]|[\x00-\x09\x0B\x0C\x0E-\x1F\x7F-\x9F]", "");
        bool Has(string key) => output.Contains(key, StringComparison.OrdinalIgnoreCase);
        if (Has("unknown_operation_tag") || Has("invalid action") || Has("version_mismatch"))
            return "Loadouts need a matching rmctl and game server. Update both and restart the server.";
        if (Has("no_space_left")) return "Not enough inventory space. No changes were made.";
        if (Has("no_entry")) return "Check the online player UID and make sure the player owns every agent.";
        if (Has("invalid_parameter")) return "The server rejected this loadout. Check equipment IDs and stats.";
        if (Has("Invalid loadout")) return output.Split(['\n','\r']).First(x => x.Contains("Invalid loadout",StringComparison.OrdinalIgnoreCase));
        return "rmctl failed. Check the server folder, player UID and connection.";
    }

    public async Task<Result> RunAsync(Target target, bool apply, CancellationToken token, Func<bool> stillCurrent = null)
    {
        if (!File.Exists(target.Exe)) throw new InvalidDataException("Choose the server folder containing rmctl.exe.");
        // Keep a read lock until rmctl exits so a different build cannot replace the reviewed JSON.
        using var source = Open(Path);
        if (source.Length != content.Length) throw Changed();
        var current = new byte[content.Length];
        await source.ReadExactlyAsync(current,token).ConfigureAwait(false);
        if (!content.AsSpan().SequenceEqual(current)) throw Changed();
        var info = new ProcessStartInfo(target.Exe)
        {
            WorkingDirectory = System.IO.Path.GetDirectoryName(target.Exe)!,
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        info.Environment["REMIELLE_GAMESV_ADDRESS"] = target.Address;
        foreach (string arg in new[] { "loadout", apply ? "apply" : "preview", target.Uid.ToString(), Path })
            info.ArgumentList.Add(arg);
        token.ThrowIfCancellationRequested();
        if (stillCurrent != null && !stillCurrent())
            throw new InvalidOperationException("The server or player changed during validation. Nothing was applied.");
        using var process = Process.Start(info) ?? throw new IOException("Could not start rmctl.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            var stdout = process.StandardOutput.ReadToEndAsync(deadline.Token);
            var stderr = process.StandardError.ReadToEndAsync(deadline.Token);
            await process.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
            var output = (await stdout.ConfigureAwait(false) + "\n" + await stderr.ConfigureAwait(false)).Trim();
            if (process.ExitCode != 0) throw new InvalidDataException(Failure(output));
            return Decode(output, target.Uid, apply);
        }
        catch (OperationCanceledException)
        {
            try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) { }
            if (token.IsCancellationRequested) throw;
            throw new TimeoutException(apply ? "No reply. Check equipment before applying again." :
                "Validation timed out. Check the server and player connection.");
        }
        static Exception Changed() => new InvalidDataException("This file changed. Open it again before applying.");
    }
}
