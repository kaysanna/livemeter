using LiveMeter;

static void Check(bool ok, string name) { if (!ok) throw new Exception(name); }
Check(CtlAgentCommands.PotentialMax.Count == 13, "supported Potential catalogue");
var max = CtlAgentCommands.PotentialMax[1021];
Check(CtlAgentCommands.TryPotential("666", "Nekomata · 1021", "2", out var args1, out _) && args1.SequenceEqual(new[] { "set-avatar-potential", "666", "1021", "2" }), "Potential command");
Check(CtlAgentCommands.TryPotential("666", "1021", "0 · Locked", out args1, out _) && args1[3] == "0", "reset Potential");
Check(CtlAgentCommands.TryPotential("666", "1021", max.ToString(), out _, out _), "maximum Potential");
Check(!CtlAgentCommands.TryPotential("666", "1021", (max + 1).ToString(), out _, out _), "reject excessive Potential");
Check(!CtlAgentCommands.TryPotential("666", "1571", "1", out _, out _), "reject unsupported agent");
Check(!CtlAgentCommands.TryPotential("666", "1021", "-1", out _, out _), "reject negative Potential");
Check(!CtlAgentCommands.TryUnlock("0", "1571", out _, out _), "reject invalid UID");
Check(!CtlAgentCommands.TryUnlock("666", "", out _, out _), "require selection");
Check(CtlAgentCommands.TryUnlock("666", "Norma · 1571", out args1, out _) && args1.SequenceEqual(new[] { "unlock-avatar", "666", "1571" }), "unlock command");
Check(CtlAgentCommands.TryUnlock("666", "1571", out args1, out _) && args1[2] == "1571", "typed ID");
var loadoutFile = Path.GetTempFileName();
Check(CtlAgentCommands.TryLoadout("666", false, loadoutFile, out args1, out _) && args1.SequenceEqual(new[] { "loadout", "preview", "666", Path.GetFullPath(loadoutFile) }), "loadout preview command");
Check(CtlAgentCommands.TryLoadout("666", true, loadoutFile, out args1, out _) && args1[1] == "apply", "loadout apply command");
Check(!CtlAgentCommands.TryLoadout("0", false, loadoutFile, out _, out _), "loadout rejects invalid UID");
Check(!CtlAgentCommands.TryLoadout("666", false, loadoutFile + ".missing", out _, out _), "loadout requires an existing file");
File.Delete(loadoutFile);
Console.WriteLine("15/15 CTL command validation checks passed");
