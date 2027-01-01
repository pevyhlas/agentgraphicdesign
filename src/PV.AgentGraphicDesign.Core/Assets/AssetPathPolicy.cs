using System.Text;
using PV.AgentGraphicDesign.Core.Paths;
using PV.AgentGraphicDesign.Core.Platform;

namespace PV.AgentGraphicDesign.Core.Assets;

/// <summary>
/// Managed asset collision keys are not I/O paths or a complete APFS collation implementation.
/// Existing names must also match the stored spelling. One instance belongs to one operation.
/// </summary>
internal sealed class AssetPathPolicy
{
    internal const int MaxScannedEntries = 65_536;
    internal static readonly StringComparer MacComparer = new DecomposedComparer();
    internal static StringComparer Comparer => OperatingSystem.IsMacOS() ? MacComparer : StringComparer.OrdinalIgnoreCase;
    private readonly bool _mac;
    private readonly Func<string, IEnumerable<string>> _enumerate;
    private readonly Func<string, bool> _exists;
    private readonly Action<string, CancellationToken> _inspectDirectory;
    private readonly Dictionary<string, List<string>> _parents = new(StringComparer.Ordinal);
    private int _scanned;

    internal AssetPathPolicy() : this(OperatingSystem.IsMacOS(), Directory.EnumerateFileSystemEntries,
        Exists, (path, ct) => AssetPaths.Inspect(path, true, true, PlatformCapability.AssetPipeline, ct))
    { }

    internal AssetPathPolicy(bool mac, Func<string, IEnumerable<string>> enumerate,
        Func<string, bool> exists, Action<string, CancellationToken> inspectDirectory)
    {
        _mac = mac;
        _enumerate = enumerate;
        _exists = exists;
        _inspectDirectory = inspectDirectory;
    }

    // Return the inventory that would change if the first missing component were created.
    internal string? Check(string path, CancellationToken ct, bool outputAliases = false)
    {
        ct.ThrowIfCancellationRequested();
        if (!_mac) return null;
        var parent = Path.GetPathRoot(path)!;
        foreach (var part in path[parent.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            ct.ThrowIfCancellationRequested();
            if (!_parents.TryGetValue(parent, out var names))
            {
                _inspectDirectory(parent, ct);
                names = [];
                foreach (var entry in _enumerate(parent))
                {
                    ct.ThrowIfCancellationRequested();
                    if (names.Count == AssetPaths.MaxInventoryEntries)
                        throw AssetManifest.Limit("entries per directory", AssetPaths.MaxInventoryEntries);
                    if (++_scanned > MaxScannedEntries)
                        throw AssetManifest.Limit("directory entries scanned per operation", MaxScannedEntries);
                    names.Add(Path.GetFileName(entry));
                }
                _parents.Add(parent, names);
            }
            var current = Path.Combine(parent, part);
            if (outputAliases && names.FirstOrDefault(name => !name.Equals(part, StringComparison.Ordinal)
                    && name.Equals(part, StringComparison.OrdinalIgnoreCase)) is { } alias)
                throw AssetManifest.Invalid($"On-disk case alias for asset output '{path}': {Path.Combine(parent, alias)}");
            if (names.Any(name => !name.Equals(part, StringComparison.Ordinal) && MacComparer.Equals(name, part)))
                throw AssetPaths.Unsafe(current);
            var exact = names.Contains(part, StringComparer.Ordinal);
            // OS resolution catches existing aliases outside the conservative comparison key too.
            if (!exact)
            {
                if (_exists(current)) throw AssetPaths.Unsafe(current);
                return parent;
            }
            parent = current;
        }
        return null;
    }

    // Discard planning snapshots before comparison; retain the cumulative scan charge.
    internal void Invalidate() => _parents.Clear();

    // An existing library is replaced via a temporary sibling. Its persistent
    // lock may also need a directory entry on the first write.
    internal void CheckReplacement(string path, bool needsLock, CancellationToken ct)
    {
        if (!_mac) return;
        if (Check(path, ct) != null) throw AssetPaths.Unsafe(path);
        var names = _parents[Path.GetDirectoryName(path)!];
        if (names.Count + (needsLock ? 2 : 1) > AssetPaths.MaxInventoryEntries)
            throw AssetManifest.Limit("entries per directory including lock and temporary output", AssetPaths.MaxInventoryEntries);
    }

    internal void PreparePublication(string output, CancellationToken ct)
    {
        var directory = Path.GetDirectoryName(output)!;
        var missingParent = Check(output, ct);
        if (!_mac)
        {
            Directory.CreateDirectory(directory);
            return;
        }

        // Only the first mkdir can affect a cached parent. Read the stored spelling of
        // every newly created component before opening the temporary file.
        if (missingParent is not null && missingParent != directory)
        {
            if (_parents[missingParent].Count >= AssetPaths.MaxInventoryEntries)
                throw AssetManifest.Limit("entries per directory including new directory", AssetPaths.MaxInventoryEntries);
            Directory.CreateDirectory(directory);
            _parents.Remove(missingParent);
            if (Check(output, ct) is { } missing && missing != directory)
                throw AssetPaths.Unsafe(directory);
        }
        // The temporary file occupies one entry even when overwriting an existing leaf.
        if (_parents[directory].Count >= AssetPaths.MaxInventoryEntries)
            throw AssetManifest.Limit("entries per directory including temporary output", AssetPaths.MaxInventoryEntries);
    }

    internal void Published(string output)
    {
        if (!_mac) return;
        // Under the quiescent workspace contract the only net change after the atomic
        // rename is this leaf. Later lookups still probe OS aliases for missing names.
        var names = _parents[Path.GetDirectoryName(output)!];
        var leaf = Path.GetFileName(output);
        if (!names.Contains(leaf, StringComparer.Ordinal))
            names.Add(leaf);
    }

    internal void CheckOutputAliases(string directory, string path, CancellationToken ct)
    {
        if (_mac)
        {
            Check(path, ct, outputAliases: true);
            return;
        }
        // Other platforms retain the existing case-only policy. macOS must never perform this
        // second, uncharged component walk alongside its operation-local inventory above.
        var current = directory;
        foreach (var part in PlatformPaths.RelativePath(directory, path).Split(Path.DirectorySeparatorChar))
        {
            if (!AssetPaths.Inspect(current, true, false, PlatformCapability.AssetPipeline, ct)) return;
            var count = 0;
            var found = false;
            foreach (var entry in _enumerate(current))
            {
                ct.ThrowIfCancellationRequested();
                if (++count > AssetPaths.MaxInventoryEntries)
                    throw AssetManifest.Limit("entries per directory", AssetPaths.MaxInventoryEntries);
                var name = Path.GetFileName(entry);
                if (!name.Equals(part, StringComparison.OrdinalIgnoreCase)) continue;
                if (!name.Equals(part, StringComparison.Ordinal))
                    throw AssetManifest.Invalid($"On-disk case alias for asset output '{path}': {entry}");
                found = true;
            }
            if (!found) return;
            current = Path.Combine(current, part);
        }
    }

    private static bool Exists(string path)
    {
        try { _ = File.GetAttributes(path); return true; }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return false; }
    }

    internal static string Key(string path) => OperatingSystem.IsMacOS() ? path.Normalize(NormalizationForm.FormD) : path;

    private sealed class DecomposedComparer : StringComparer
    {
        private static string? Normalize(string? value) => value?.Normalize(NormalizationForm.FormD);
        public override int Compare(string? x, string? y) => StringComparer.OrdinalIgnoreCase.Compare(Normalize(x), Normalize(y));
        public override bool Equals(string? x, string? y) => StringComparer.OrdinalIgnoreCase.Equals(Normalize(x), Normalize(y));
        public override int GetHashCode(string obj) => StringComparer.OrdinalIgnoreCase.GetHashCode(Normalize(obj)!);
    }
}
