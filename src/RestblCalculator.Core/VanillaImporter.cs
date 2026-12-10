using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using RSTBSharp;
using SarcSharp;

namespace RestblCalculator.Core;

public static class VanillaImporter
{
    public static int Import(Game game, int version, IReadOnlyList<(string Root, string Prefix)> roots, IProgress<(int Done, int Total)>? progress = null)
    {
        Directory.CreateDirectory(game.DataDir);
        game.PrepareImport(roots[^1].Root);
        CheckVersion(game, version);

        Dictionary<string, string> files = new(StringComparer.Ordinal);
        foreach ((string root, string prefix) in roots)
            foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                files[prefix + Path.GetRelativePath(root, file).Replace('\\', '/')] = file;

        string[] tables = files.Where(f => f.Key.StartsWith("System/Resource/ResourceSizeTable", StringComparison.Ordinal)).Select(f => f.Value).ToArray();
        string table = tables.FirstOrDefault(t => RestblGenerator.FileVersion(t) == version) ?? (tables.Length == 1 ? tables[0] : null)
            ?? throw new FileNotFoundException(tables.Length == 0 ? "No RESTBL under System/Resource in the dump." : $"No RESTBL for {RestblGenerator.VersionName(version)} among the dump's {tables.Length}.");

        ConcurrentDictionary<string, ulong> sums = new(StringComparer.Ordinal);
        ConcurrentBag<string> failures = [];
        int done = 0;
        Parallel.ForEach(files, file =>
        {
            try
            {
                Add(file.Key, file.Key, File.ReadAllBytes(file.Value), 0);
            }
            catch (Exception e)
            {
                failures.Add($"{file.Key}: {e.Message}");
            }

            progress?.Report((Interlocked.Increment(ref done), files.Count));
        });

        if (!failures.IsEmpty)
            throw new InvalidDataException($"{failures.Count} files couldn't be read, such as {failures.Order(StringComparer.Ordinal).First()}");

        return Store(game, version, sums, ResourceSizeTable.FromBinary(game.Decompress(File.ReadAllBytes(table), Path.GetFileName(table))));

        void Add(string key, string path, byte[] raw, int depth)
        {
            byte[] plain = game.Decompress(raw, path);
            sums[key] = Checksums.Hash(plain);

            if (!game.Opens(path, plain, depth)) return;
            foreach (SarcEntry entry in SarcFile.FromBinary(plain).Entries)
                Add($"{key}/{entry.Name}", entry.Name, entry.Data, depth + 1);
        }
    }

    public static (Game Game, int Version, int Added) ImportCollected(string path, string? dataRoot)
    {
        using GZipStream stream = new(File.OpenRead(path), CompressionMode.Decompress);
        using JsonDocument json = JsonDocument.Parse(stream);
        JsonElement root = json.RootElement;

        string id = root.GetProperty("Game").GetString()!;
        Game game = Game.All(dataRoot).FirstOrDefault(g => g.Id == id) ?? throw new InvalidDataException($"Unknown game {id} in {path}.");
        int version = root.GetProperty("Version").GetInt32();
        if (!File.Exists(Path.Combine(game.DataDir, "ZsDic.pack.zs")))
            throw new InvalidOperationException($"Import a {game.Name} dump first; a collected file only adds a version to one.");
        CheckVersion(game, version);

        ResourceSizeTable table = game.NewTable();
        foreach (JsonProperty entry in root.GetProperty("Hash Table").EnumerateObject())
            table.Hashes[uint.Parse(entry.Name, CultureInfo.InvariantCulture)] = entry.Value.GetUInt32();
        foreach (JsonProperty entry in root.GetProperty("Collision Table").EnumerateObject())
            table.Names[entry.Name] = entry.Value.GetUInt32();

        Dictionary<string, ulong> sums = new(StringComparer.Ordinal);
        foreach (JsonProperty file in root.GetProperty("Files").EnumerateObject())
            sums[file.Name] = ulong.Parse(file.Value.GetString()!, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

        return (game, version, Store(game, version, sums, table));
    }

    private static void CheckVersion(Game game, int version)
    {
        int[] known = TableData.Versions(game.DataDir);
        if (known.Contains(version))
            throw new InvalidOperationException($"{game.Name} already has {RestblGenerator.VersionName(version)}.");
        if (known.Length > 0 && known[^1] > version)
            throw new InvalidOperationException($"{game.Name} starts at {RestblGenerator.VersionName(known[^1])}; older versions can't be added after it.");
    }

    private static int Store(Game game, int version, IEnumerable<KeyValuePair<string, ulong>> sums, ResourceSizeTable table)
    {
        Dictionary<ulong, ulong> existing = Checksums.Load(game.DataDir);
        int[] known = TableData.Versions(game.DataDir);
        int[] newer = known.Where(v => v > version).ToArray();

        Dictionary<ulong, ulong> added = [];
        foreach ((string path, ulong sum) in sums)
        {
            if (known.Length == 0)
            {
                added[Checksums.Key(path)] = sum;
                continue;
            }

            ulong? before = Checksums.Find(existing, path, version - 1, known);
            if (before == sum) continue;
            added[Checksums.Key($"{path}#{version}")] = sum;

            if (newer.Length > 0 && before is { } kept && !existing.ContainsKey(Checksums.Key($"{path}#{newer[^1]}")))
                added[Checksums.Key($"{path}#{newer[^1]}")] = kept;
        }

        foreach ((ulong key, ulong sum) in added) existing[key] = sum;
        Checksums.Save(game.DataDir, existing);
        TableData.Save(game.DataDir, version, table);
        return added.Count;
    }
}
