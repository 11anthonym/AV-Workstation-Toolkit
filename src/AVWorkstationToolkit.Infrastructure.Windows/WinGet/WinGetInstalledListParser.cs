using AVWorkstationToolkit.Application.Inventory;

namespace AVWorkstationToolkit.Infrastructure.Windows.WinGet;

public static partial class WinGetInventoryParsers
{
    internal const int NoApplicationsFound = unchecked((int)0x8A150014);
    internal const string NoInstalledPackageFound = "No installed package found matching input criteria.";

    internal sealed record InstalledList(
        IReadOnlyList<InstalledPackageRecord> Packages,
        IReadOnlySet<string> TruncatedIdPrefixes);

    // The list command is a separate check of source-correlated identities. Its
    // Available column ignores pins, so it is intentionally discarded.
    internal static InstalledList ParseInstalledList(string output, int exitCode)
    {
        var lines = ReadLines(output).Where(line => !IsProgress(line)).ToArray();
        if ((exitCode == 0 || exitCode == NoApplicationsFound) && lines is [NoInstalledPackageFound])
            return new([], new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        if (exitCode != 0 || lines.Length < 3 || !TryReadColumns(lines[0], out var columns) ||
            columns.UsesTabs || columns.HasSource ||
            lines[1].Length < columns.Available + "Available".Length || lines[1].Any(character => character != '-'))
            throw new InvalidDataException("WinGet did not return a recognized installed list or explicit no-match result.");

        var packages = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var truncated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int[] starts = [0, columns.Id, columns.Version, columns.Available];
        foreach (var line in lines.AsSpan(2))
        {
            var indexes = new int[starts.Length];
            if (!TryMapDisplayColumns(line, starts, indexes, out var width) || width > lines[1].Length ||
                line.Any(char.IsControl) || !StartsCell(1) || !StartsCell(2) ||
                (indexes[3] < line.Length && !StartsCell(3)))
                throw new InvalidDataException("WinGet returned an incomplete or unrecognized installed list row.");

            var id = ReadCell(line, indexes[1], indexes[2]);
            var version = ReadCell(line, indexes[2], indexes[3]);
            if (id.EndsWith('…'))
            {
                var prefix = id[..^1];
                if (prefix.Length > 0 && !PackageIdPattern().IsMatch(prefix + "x"))
                    throw new InvalidDataException("WinGet returned an invalid truncated installed ID.");
                truncated.Add(prefix);
                continue;
            }
            if (!PackageIdPattern().IsMatch(id) || version.Length == 0)
                throw new InvalidDataException("WinGet returned an invalid installed ID or version.");
            ValidateVersionText(id, version);
            if (!packages.TryGetValue(id, out var versions)) packages.Add(id, versions = []);
            if (version.EndsWith('…')) version = string.Empty;
            if (!versions.Contains(version, StringComparer.Ordinal)) versions.Add(version);

            bool StartsCell(int index) => indexes[index] > 0 && indexes[index] < line.Length &&
                line[indexes[index] - 1] == ' ' && line[indexes[index]] != ' ';
        }
        return new(BuildInstalledRecords(packages), truncated);
    }

    internal static IEnumerable<string> ReadLines(string text) =>
        text.TrimStart('\uFEFF').Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    internal static bool IsProgress(string line) => line is "-" or "\\" or "|" or "/";
}
