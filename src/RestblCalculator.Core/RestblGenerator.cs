using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using RSTBSharp;
using SarcSharp;

namespace RestblCalculator.Core;

public sealed record RestblEntry(string Name, uint? Vanilla, uint Calculated, uint Size)
{
    public bool Removed => Size == 0;
    public bool Added => Vanilla is null && !Removed;
    public bool Grown => Size > Vanilla;
}

public sealed record RestblResult(int Version, string Romfs, string? Written, IReadOnlyList<RestblEntry> Entries, IReadOnlyList<string> Warnings, int Files, int Modified)
{
    public bool Changed => Entries.Any(e => e.Added || e.Grown || e.Removed);
}

public sealed record ModResult(string Mod, RestblResult? Result, string? Skipped, string? Error);

public sealed partial class RestblGenerator
{
    private readonly Game _game;
    private readonly Dictionary<ulong, ulong> _checksums;
    private readonly int[] _versions;
    private readonly ConcurrentDictionary<int, byte[]> _vanilla = new();

    public Game Game => _game;
    public IReadOnlyList<int> Versions => _versions;
    public int Latest => _versions[0];

    public RestblGenerator(Game game)
    {
        _game = game;
        _versions = TableData.Versions(game.DataDir);
        if (_versions.Length == 0) throw new FileNotFoundException($"No vanilla data for {game.Name} in {game.DataDir}.");
        _checksums = Checksums.Load(game.DataDir);
    }

    public static string VersionName(int version) => $"{version / 100}.{version / 10 % 10}.{version % 10}";

    public string TableName(int version) => _game.TableName(version);

    public static int? FileVersion(string path)
        => ProductVersion().Match(Path.GetFileName(path)) is { Success: true } m ? int.Parse(m.Groups[1].Value) : null;

    public static int[] ModVersions(string romfs)
    {
        string resource = Path.Combine(romfs, "System", "Resource");
        return Directory.Exists(resource)
            ? Directory.GetFiles(resource, "ResourceSizeTable.Product.*.rsizetable.zs").Select(FileVersion).OfType<int>().Order().ToArray()
            : [];
    }

    public int DefaultVersion(string romfs)
        => ModVersions(romfs).Where(_versions.Contains).ToArray() is [var only] ? only : Latest;

    public IReadOnlyList<ModResult> GenerateAll(IReadOnlyList<string> mods, int? version, bool write = true, Action<int>? modStarted = null, IProgress<(int Done, int Total)>? progress = null)
    {
        List<ModResult> results = [];
        for (int i = 0; i < mods.Count; i++)
        {
            modStarted?.Invoke(i);
            try
            {
                if (mods.Count > 1 && Game.Detect(mods[i]) is { } detected && detected != _game.Id)
                {
                    results.Add(new ModResult(mods[i], null, $"This looks like a {Game.All().First(g => g.Id == detected).Name} mod, so it was left alone.", null));
                    continue;
                }

                int target = version ?? DefaultVersion(_game.FindRoots(mods[i]).Main);
                results.Add(new ModResult(mods[i], Generate(mods[i], target, write, progress), null, null));
            }
            catch (Exception e)
            {
                results.Add(new ModResult(mods[i], null, null, e.Message));
            }
        }

        return results;
    }

    public IReadOnlyList<ModResult> GenerateVersions(string mod, bool write = true, Action<int>? versionStarted = null, IProgress<(int Done, int Total)>? progress = null)
    {
        int[] versions = [.. _versions.Order()];
        List<ModResult> results = [];
        for (int i = 0; i < versions.Length; i++)
        {
            versionStarted?.Invoke(i);
            try
            {
                results.Add(new ModResult(mod, Generate(mod, versions[i], write, progress), null, null));
            }
            catch (Exception e)
            {
                results.Add(new ModResult(mod, null, null, $"{VersionName(versions[i])}: {e.Message}"));
            }
        }

        return results;
    }

    public static string MergedFolder(string folder) => Path.Combine(folder, "00_MERGED_RESTBL");

    public RestblResult Generate(string mod, int version, bool write = true, IProgress<(int Done, int Total)>? progress = null)
    {
        ModRoots roots = _game.FindRoots(mod);
        return Run([("", roots)], version, roots.Main, write, progress, []);
    }

    public RestblResult GenerateMerged(IReadOnlyList<string> mods, int version, string output, bool write = true, IProgress<(int Done, int Total)>? progress = null)
    {
        List<string> warnings = [];
        List<(string Label, ModRoots Roots)> sources = [];
        foreach (string mod in mods)
        {
            if (Game.Detect(mod) is { } detected && detected != _game.Id)
                warnings.Add($"Left out {Path.GetFileName(mod)}, which looks like a {Game.All().First(g => g.Id == detected).Name} mod.");
            else
                sources.Add((Path.GetFileName(mod), _game.FindRoots(mod)));
        }

        if (sources.Count == 0) throw new InvalidOperationException($"No {_game.Name} mods to merge.");

        string[] ownTables = sources.Where(s => File.Exists(Path.Combine(s.Roots.Main, "System", "Resource", TableName(version)))).Select(s => s.Label).ToArray();
        if (ownTables.Length > 0)
            warnings.Add($"{ownTables.Length} mod{(ownTables.Length == 1 ? "" : "s")} ({string.Join(", ", ownTables.Take(3))}{(ownTables.Length > 3 ? ", ..." : "")}) "
                         + "still carry their own table for this version, which can be loaded instead of the merged one. Remove those tables.");

        if (write) _game.PrepareMergedOutput(output);
        return Run(sources, version, _game.MergedRoot(output), write, progress, warnings);
    }

    private RestblResult Run(IReadOnlyList<(string Label, ModRoots Roots)> sources, int version, string output, bool write, IProgress<(int Done, int Total)>? progress, List<string> warnings)
    {
        if (!_versions.Contains(version))
            throw new InvalidOperationException($"No vanilla RESTBL for {_game.Name} {VersionName(version)}.");

        (string Label, string Path, string Full)[] files = sources
            .SelectMany(s => Enumerate(s.Roots.Main, "").Concat(s.Roots.Dlc is null ? [] : Enumerate(s.Roots.Dlc, "Aoc/0010/")).Select(f => (s.Label, f.Path, f.Full)))
            .OrderBy(f => f.Path, StringComparer.Ordinal)
            .ToArray();

        byte[] vanillaTable = _vanilla.GetOrAdd(version, _ => TableData.Load(_game, version).ToBinary());
        ResourceSizeTable vanilla = ResourceSizeTable.FromBinary(vanillaTable);

        var visit = files.Where(f => FileVersion(f.Path) is not { } v || v == version || vanilla.Contains(_game.CanonicalName(f.Path))).ToArray();
        foreach (IGrouping<int, string> other in files.Except(visit)
                     .Where(f => !Path.GetFileName(f.Path).StartsWith("ResourceSizeTable.", StringComparison.OrdinalIgnoreCase))
                     .GroupBy(f => FileVersion(f.Path)!.Value, f => f.Path))
        {
            warnings.Add($"Skipped {other.Count()} file{(other.Count() == 1 ? "" : "s")} named for {VersionName(other.Key)} "
                         + $"({string.Join(", ", other.Take(3))}{(other.Count() > 3 ? ", ..." : "")}), which the {VersionName(version)} table has never listed. "
                         + "If the mod is for a newer version, pick that version.");
        }

        if (sources.Count > 1)
        {
            string[] shared = visit.Where(f => !Path.GetFileName(f.Path).StartsWith("ResourceSizeTable.", StringComparison.OrdinalIgnoreCase))
                .GroupBy(f => f.Path).Where(g => g.Select(f => f.Label).Distinct().Count() > 1)
                .Select(g => $"{g.Key} ({string.Join(", ", g.Select(f => f.Label).Distinct())})").ToArray();
            if (shared.Length > 0)
                warnings.Add($"{shared.Length} file{(shared.Length == 1 ? " is" : "s are")} in more than one mod, such as {string.Join("; ", shared.Take(3))}. "
                             + "Their entries fit the largest copy, but the game loads only one of them.");
        }

        Scan scan = new(version, vanilla);
        int done = 0, modified = 0;
        Parallel.ForEach(visit, file =>
        {
            try
            {
                if (Visit(scan, file.Path, file.Path, File.ReadAllBytes(file.Full), false, 0)) Interlocked.Increment(ref modified);
            }
            catch (Exception e)
            {
                scan.Failures.Add($"{(file.Label.Length > 0 ? file.Label + ": " : "")}{file.Path} was skipped: {e.Message}");
            }

            progress?.Report((Interlocked.Increment(ref done), visit.Length));
        });
        warnings.AddRange(scan.Failures.Order(StringComparer.Ordinal));

        ResourceSizeTable table = ResourceSizeTable.FromBinary(vanillaTable);
        List<RestblEntry> entries = [];
        foreach ((string name, uint calculated) in scan.Sizes.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            uint? old = vanilla.TryGetSize(name, out uint v) ? v : null;
            if (calculated == 0)
            {
                if (old is not null)
                {
                    table.Remove(name);
                    entries.Add(new RestblEntry(name, old, 0, 0));
                }

                continue;
            }

            uint size = Math.Max(calculated, old ?? 0);
            entries.Add(new RestblEntry(name, old, calculated, size));

            if (!table.TryGetSize(name, out uint current) || current < size) table.SetSize(name, size);
        }

        RestblResult result = new(version, output, null, entries, warnings, files.Length, modified);
        if (!write || !result.Changed) return result;

        string written = Path.Combine(output, "System", "Resource", TableName(version));
        Directory.CreateDirectory(Path.GetDirectoryName(written)!);
        File.WriteAllBytes(written, _game.CompressTable(table.ToBinary()));
        return result with { Written = written };
    }

    private static IEnumerable<(string Path, string Full)> Enumerate(string root, string prefix)
        => Directory.Exists(root)
            ? Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .Where(f => Path.GetFileName(f) is not ("desktop.ini" or "Thumbs.db" or "rules.txt") && !Path.GetFileName(f).StartsWith('.')
                            && !Path.GetFileName(f).StartsWith("ResourceSizeTable.", StringComparison.OrdinalIgnoreCase))
                .Select(f => (prefix + Path.GetRelativePath(root, f).Replace('\\', '/'), f))
            : [];

    private bool Visit(Scan scan, string key, string path, byte[] raw, bool inDlcPack, int depth)
    {
        string canonical = _game.CanonicalName(path);
        if (canonical.EndsWith(".rsizetable", StringComparison.Ordinal) || Path.GetFileName(path).StartsWith("ResourceSizeTable.", StringComparison.OrdinalIgnoreCase)) return false;

        byte[] plain = _game.Decompress(raw, path);
        if (Checksums.Find(_checksums, key, scan.Version, _versions) == Checksums.Hash(plain)) return false;

        if (_game.Size(path, raw, plain) is { } size)
            foreach (string name in _game.EntryNames(canonical, inDlcPack, scan.Vanilla))
                scan.Sizes.AddOrUpdate(name, size, (_, other) => Math.Max(other, size));

        if (!_game.Opens(path, plain, depth)) return true;

        bool dlcPack = depth == 0 && key.StartsWith("Aoc/0010/", StringComparison.Ordinal) && canonical.EndsWith(".pack", StringComparison.Ordinal);
        foreach (SarcEntry entry in SarcFile.FromBinary(plain).Entries)
        {
            try
            {
                Visit(scan, $"{key}/{entry.Name}", entry.Name, entry.Data, dlcPack, depth + 1);
            }
            catch (Exception e)
            {
                scan.Failures.Add($"{key}/{entry.Name} was skipped: {e.Message}");
            }
        }

        return true;
    }

    private sealed record Scan(int Version, ResourceSizeTable Vanilla)
    {
        public ConcurrentDictionary<string, uint> Sizes { get; } = new(StringComparer.Ordinal);
        public ConcurrentBag<string> Failures { get; } = [];
    }

    [GeneratedRegex(@"\.Product\.(\d{3})\.")]
    private static partial Regex ProductVersion();
}
