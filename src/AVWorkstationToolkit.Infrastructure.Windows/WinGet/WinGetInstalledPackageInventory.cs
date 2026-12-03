using System.Text.Json;
using System.Text.RegularExpressions;
using AVWorkstationToolkit.Application.Inventory;
using AVWorkstationToolkit.Domain.Catalog;
using AVWorkstationToolkit.Domain.Workstation;

namespace AVWorkstationToolkit.Infrastructure.Windows.WinGet;

public sealed partial class WinGetInstalledPackageInventory : IInstalledPackageInventory
{
    private const string UnmatchedPackage = "Installed package is not available from any source:";
    private const string UnavailableVersion = "Installed version of package is not available from any source:";
    private const string LicenseAgreement = "Exported package requires license agreement to install:";
    private const int MaximumExactChecks = 2;
    private static readonly StringComparer IdComparer = StringComparer.OrdinalIgnoreCase;
    private readonly IWinGetReadOnlyProcessRunner runner;
    private readonly IReadOnlyList<(string Id, string Name)> managedCatalog;

    public WinGetInstalledPackageInventory(IWinGetReadOnlyProcessRunner runner, IEnumerable<(string Id, string Name)> managedCatalog)
    {
        this.runner = runner ?? throw new ArgumentNullException(nameof(runner));
        this.managedCatalog = managedCatalog?.ToArray() ?? throw new ArgumentNullException(nameof(managedCatalog));
    }

    public async Task<InstalledPackageInventoryResult> ReadAsync(CancellationToken cancellationToken = default)
    {
        var export = await runner.RunAsync(WinGetReadOnlyOperation.InstalledInventory, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        var exportLines = Lines(export);
        var noMatch = IsExplicitNoMatch(export, exportLines);
        if (!noMatch && (export.Failure != ProviderFailureKind.None || export.ExitCode != 0 || exportLines.Any(IsSourceFailure)))
        {
            var failure = export.Failure == ProviderFailureKind.None ? ProviderFailureKind.ExecutionFailed : export.Failure;
            var sourceFailureDetail = exportLines.Any(IsSourceFailure) ? "WinGet reported that its package source could not be searched. " : "";
            return new(ProviderQuality.Unavailable, failure, [], $"WinGet export failed ({failure}; 0x{export.ExitCode:X8}).",
                $"{sourceFailureDetail}Installed list verification was skipped.");
        }

        Dictionary<string, InstalledPackageRecord> packages;
        try
        {
            // A truly empty installed search terminates before WinGet writes the export file.
            packages = noMatch && export.ExitCode == WinGetInventoryParsers.NoApplicationsFound && export.ExportJson.Length == 0
                ? new(IdComparer)
                : WinGetInventoryParsers.ParseInstalledExport(export.ExportJson).ToDictionary(item => item.Id, IdComparer);
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or ArgumentException)
        {
            return new(ProviderQuality.Malformed, ProviderFailureKind.MalformedOutput, [],
                "WinGet returned an invalid installed-package export.", "Installed list verification was skipped.");
        }

        var diagnostics = Classify(exportLines, packages);
        var verification = await VerifyMissingAsync(packages, cancellationToken).ConfigureAwait(false);
        var absent = new HashSet<string>(IdComparer);
        var issues = new Dictionary<string, InstalledPackageIssue>(IdComparer);
        foreach (var (id, _) in managedCatalog)
        {
            if (packages.TryGetValue(id, out var exported))
            {
                if (verification.Records is not null &&
                    ((verification.Records.TryGetValue(id, out var listed) && VersionsConflict(exported, listed)) ||
                     (!verification.Records.ContainsKey(id) && !CouldBeTruncated(id, verification.TruncatedPrefixes))))
                {
                    packages.Remove(id);
                    issues[id] = new(InstalledPackageIssueKind.ConflictingEvidence,
                        "WinGet export and its installed list returned conflicting evidence for this ID. Check again.");
                }
                continue;
            }
            if (verification.Records?.TryGetValue(id, out var verified) == true)
            {
                packages.Add(id, verified);
                continue;
            }
            if (diagnostics.Candidates.TryGetValue(id, out var issue))
                issues[id] = issue;
            else if (diagnostics.Unrecognized > 0)
                issues[id] = new(InstalledPackageIssueKind.UnrecognizedDiagnostic,
                    "WinGet reported an unrecognized export message. An omitted ID cannot be confirmed absent.");
            else if (verification.Records is null ||
                     (CouldBeTruncated(id, verification.TruncatedPrefixes) && !verification.ExactNegatives.Contains(id)))
                issues[id] = new(InstalledPackageIssueKind.VerificationUnavailable,
                    verification.Records is null ? verification.Detail :
                    "The installed list shortened an ID that could be this package. Exact verification did not confirm absence.");
            else
                absent.Add(id);
        }

        var partial = issues.Count > 0 || diagnostics.Unrecognized > 0;
        var detail = $"WinGet identified {managedCatalog.Count(package => packages.ContainsKey(package.Id))} managed app(s) as installed, " +
            $"confirmed {absent.Count} absent, and could not confirm {issues.Count}.";
        var diagnosticOutput = string.Join(Environment.NewLine, new[] { verification.Detail }.Concat(diagnostics.Summaries));
        return new(partial ? ProviderQuality.Partial : ProviderQuality.Complete,
            partial ? ProviderFailureKind.PartialInventory : ProviderFailureKind.None,
            packages.Values.OrderBy(item => item.Id, IdComparer).ToArray(), detail, diagnosticOutput, absent, issues);
    }

    private async Task<Verification> VerifyMissingAsync(
        IReadOnlyDictionary<string, InstalledPackageRecord> exported,
        CancellationToken cancellationToken)
    {
        if (managedCatalog.All(package => exported.ContainsKey(package.Id)))
            return new(null, null, new HashSet<string>(IdComparer), "Installed list verification was unnecessary.");

        var (bulk, detail) = await ReadListAsync(WinGetReadOnlyOperation.VerifyInstalledInventory, cancellationToken).ConfigureAwait(false);
        var exactNegatives = new HashSet<string>(IdComparer);
        if (bulk is null) return new(null, null, exactNegatives, detail);
        var records = bulk.Packages.ToDictionary(item => item.Id, IdComparer);
        var outcomes = new List<string>();
        foreach (var (id, _) in managedCatalog.Where(package => !exported.ContainsKey(package.Id) &&
                     !records.ContainsKey(package.Id) && CouldBeTruncated(package.Id, bulk.TruncatedIdPrefixes))
                     .OrderBy(package => package.Id, IdComparer).Take(MaximumExactChecks))
        {
            var (exact, exactDetail) = await ReadListAsync(WinGetReadOnlyOperation.VerifyInstalledPackage, cancellationToken, id)
                .ConfigureAwait(false);
            if (exact is null)
                outcomes.Add($"{id} ({exactDetail})");
            else if (exact.TruncatedIdPrefixes.Count > 0 || exact.Packages.Any(record => !IdComparer.Equals(record.Id, id)))
                outcomes.Add($"{id} (unexpected or truncated ID)");
            else if (exact.Packages.Count == 0)
            {
                exactNegatives.Add(id);
                outcomes.Add($"{id} (no source-correlated match)");
            }
            else
            {
                records.Add(id, exact.Packages.Single());
                outcomes.Add($"{id} (installed)");
            }
        }
        var summary = outcomes.Count == 0 ? "No exact fallback was needed." : $"Exact fallback: {string.Join(", ", outcomes)}.";
        return new(records, bulk.TruncatedIdPrefixes, exactNegatives, $"{detail} {summary}");
    }

    private async Task<(WinGetInventoryParsers.InstalledList? List, string Detail)> ReadListAsync(
        WinGetReadOnlyOperation operation, CancellationToken cancellationToken, string? exactPackageId = null)
    {
        var process = await runner.RunAsync(operation, cancellationToken, exactPackageId).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        var lines = Lines(process);
        if (!IsExplicitNoMatch(process, lines) && (process.Failure != ProviderFailureKind.None || process.ExitCode != 0 || lines.Any(IsSourceFailure)))
            return (null, $"Installed list verification failed ({process.Failure}; 0x{process.ExitCode:X8}).");
        try
        {
            return (WinGetInventoryParsers.ParseInstalledList(string.Join('\n', lines), process.ExitCode),
                "Installed list verification completed using exact catalog IDs.");
        }
        catch (InvalidDataException)
        {
            return (null, "Installed list verification returned incomplete or unrecognized output.");
        }
    }

    private ExportDiagnostics Classify(IEnumerable<string> lines, IReadOnlyDictionary<string, InstalledPackageRecord> installed)
    {
        var candidates = new Dictionary<string, InstalledPackageIssue>(IdComparer);
        var affectedWarnings = new SortedSet<string>(StringComparer.Ordinal);
        int unrelated = 0, licenses = 0, unrecognized = 0;
        foreach (var line in lines.Distinct(IdComparer))
        {
            var separator = line.IndexOf(':');
            var prefix = separator < 0 ? "" : line[..(separator + 1)];
            var subject = separator < 0 ? "" : line[(separator + 1)..].Trim();
            if (subject.Length > 512)
            {
                unrecognized++;
                continue;
            }
            switch (prefix)
            {
                case UnavailableVersion when subject.Length > 0:
                    var fields = subject.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
                    if (fields.Length < 2 || !WinGetInventoryParsers.IsPackageId(fields[0]))
                    {
                        unrecognized++;
                        break;
                    }
                    var id = fields[0];
                    var package = managedCatalog.FirstOrDefault(item => IdComparer.Equals(item.Id, id));
                    if (package.Id is null)
                        unrelated++;
                    else
                    {
                        affectedWarnings.Add($"{UnavailableVersion} {package.Id} [installed version omitted from diagnostics]");
                        if (!installed.ContainsKey(package.Id))
                            candidates[package.Id] = new(InstalledPackageIssueKind.MissingExportedVersion,
                                "WinGet named this exact ID in a version warning, but its structured export omitted the ID.");
                    }
                    break;
                case UnmatchedPackage when subject.Length > 0:
                    var matches = MatchUncorrelatedName(subject).ToArray();
                    if (matches.Length == 0) unrelated++;
                    foreach (var (matched, matchReason) in matches)
                    {
                        affectedWarnings.Add($"{UnmatchedPackage} [{matchReason} for {matched}]");
                        if (!installed.ContainsKey(matched))
                            candidates[matched] = new(InstalledPackageIssueKind.AmbiguousIdentity,
                                $"WinGet could not correlate an installed app with a {matchReason}. This alone cannot identify the installation.");
                    }
                    break;
                case LicenseAgreement when subject.Length > 0:
                    licenses++;
                    break;
                default:
                    if (!line.Equals(WinGetInventoryParsers.NoInstalledPackageFound, StringComparison.Ordinal))
                        unrecognized++;
                    break;
            }
        }
        return new(candidates, unrecognized,
            [.. affectedWarnings.Take(40), $"Export messages: {unrelated} unrelated, {licenses} license, {unrecognized} unrecognized."]);
    }

    private IEnumerable<(string Id, string Reason)> MatchUncorrelatedName(string subject)
    {
        var exactId = managedCatalog.FirstOrDefault(package => IdComparer.Equals(package.Id, subject));
        if (exactId.Id is not null)
        {
            yield return (exactId.Id, "literal catalog ID in the reported name");
            yield break;
        }
        var nameWithoutVersion = NumericDisplaySuffix().Replace(subject, "");
        foreach (var (id, name) in managedCatalog)
        {
            if (IdComparer.Equals(subject, name))
                yield return (id, "matching catalog display name");
            else if (IdComparer.Equals(nameWithoutVersion, name))
                yield return (id, "matching catalog display name followed by a numeric version");
            else if (ManagedApplicationDetectors.Patterns.TryGetValue(id, out var pattern) &&
                     CatalogRegistryDetection.MatchesDisplayName(pattern, subject))
                yield return (id, "matching reviewed Windows registration name");
        }
    }

    private static string[] Lines(WinGetProcessResult process) =>
        WinGetInventoryParsers.ReadLines(process.StdOut).Concat(WinGetInventoryParsers.ReadLines(process.StdErr))
            .Where(line => !WinGetInventoryParsers.IsProgress(line)).ToArray();

    private static bool IsExplicitNoMatch(WinGetProcessResult process, string[] lines) =>
        (process.Failure is ProviderFailureKind.None or ProviderFailureKind.ExecutionFailed) &&
        (process.ExitCode is 0 or WinGetInventoryParsers.NoApplicationsFound) &&
        lines is [WinGetInventoryParsers.NoInstalledPackageFound];

    private static bool IsSourceFailure(string line) =>
        line.StartsWith("Failed when searching source", StringComparison.Ordinal) ||
        line.StartsWith("Failed when opening source", StringComparison.Ordinal) ||
        line.StartsWith("Failed to open the predefined source", StringComparison.Ordinal) ||
        line.StartsWith("Failed in attempting to update the source:", StringComparison.Ordinal);

    private static bool VersionsConflict(InstalledPackageRecord exported, InstalledPackageRecord listed)
    {
        var expected = exported.Versions ?? [exported.InstalledVersion];
        var actual = listed.Versions ?? [listed.InstalledVersion];
        return expected.All(WinGetInstalledVersion.IsKnown) && actual.All(WinGetInstalledVersion.IsKnown) &&
            !expected.Intersect(actual, IdComparer).Any();
    }

    private static bool CouldBeTruncated(string id, IReadOnlySet<string>? prefixes) =>
        prefixes?.Any(prefix => id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) == true;

    private sealed record ExportDiagnostics(
        IReadOnlyDictionary<string, InstalledPackageIssue> Candidates,
        int Unrecognized,
        IReadOnlyList<string> Summaries);

    private sealed record Verification(
        IReadOnlyDictionary<string, InstalledPackageRecord>? Records,
        IReadOnlySet<string>? TruncatedPrefixes,
        IReadOnlySet<string> ExactNegatives,
        string Detail);

    [GeneratedRegex(@"\s+(?:version\s+)?v?\d+(?:\.\d+)+(?:[-+][a-z0-9.]+)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex NumericDisplaySuffix();
}
