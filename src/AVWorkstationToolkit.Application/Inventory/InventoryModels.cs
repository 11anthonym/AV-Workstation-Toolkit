using AVWorkstationToolkit.Domain.Catalog;

namespace AVWorkstationToolkit.Application.Inventory;

public enum ProviderQuality { Complete, Partial, Unavailable, Malformed }
public enum ProviderFailureKind { None, ProviderUnavailable, ExecutionFailed, TimedOut, MalformedOutput, PartialInventory, TrustFailure, Cancelled, OutputLimitExceeded }
public enum RegistryInventorySource { Hklm64, Hklm32, Hkcu }
public enum WinGetReadOnlyOperation { Version, InstalledInventory, AvailableUpdates, VerifyInstalledInventory, VerifyInstalledPackage }

public sealed record InstalledPackageRecord(string Id, string InstalledVersion, IReadOnlyList<string>? Versions = null);
public sealed record AvailableUpdateRecord(string Id, string InstalledVersion, string AvailableVersion);

public static class WinGetInstalledVersion
{
    public static bool IsKnown(string version) =>
        !string.IsNullOrWhiteSpace(version) && !version.Equals("Unknown", StringComparison.OrdinalIgnoreCase) && version != "?";
}

public enum InstalledPackageIssueKind { AmbiguousIdentity, MissingExportedVersion, UnrecognizedDiagnostic, VerificationUnavailable, ConflictingEvidence }

public sealed record InstalledPackageIssue(InstalledPackageIssueKind Kind, string Detail);

public sealed record InstalledPackageInventoryResult(
    ProviderQuality Quality,
    ProviderFailureKind Failure,
    IReadOnlyList<InstalledPackageRecord> Packages,
    string Detail,
    string DiagnosticOutput,
    IReadOnlySet<string>? VerifiedAbsentIds = null,
    IReadOnlyDictionary<string, InstalledPackageIssue>? PackageIssues = null)
{
    public bool HasUsableRecords => Quality is ProviderQuality.Complete or ProviderQuality.Partial;
}

public sealed record AvailableUpdateInventoryResult(
    ProviderQuality Quality,
    ProviderFailureKind Failure,
    IReadOnlyList<AvailableUpdateRecord> Updates,
    string Detail,
    string DiagnosticOutput);

/// <summary>
/// One uninstall registration. Catalog detection reads only the name and version; the remaining evidence lets the
/// workstation inventory keep publisher, registration identity, and visibility without a second registry scan.
/// </summary>
public sealed record RegistryUninstallRecord(
    RegistryInventorySource Source,
    string DisplayName,
    string DisplayVersion,
    string Publisher = "",
    string KeyName = "",
    bool SystemComponent = false,
    bool WindowsInstaller = false,
    string ParentKeyName = "",
    string ReleaseType = "",
    string MsiUpgradeCode = "");

public sealed record RegistrySourceStatus(
    RegistryInventorySource Source,
    bool Available,
    int EntryCount,
    string Detail);

public sealed record RegistryInventoryResult(
    ProviderQuality Quality,
    ProviderFailureKind Failure,
    IReadOnlyList<RegistryUninstallRecord> Records,
    IReadOnlyList<RegistrySourceStatus> Sources,
    string Detail);

public sealed record ExternalPackageInventoryEvidence(
    string Id,
    bool Reliable,
    bool Installed,
    string InstalledVersion,
    IReadOnlyList<string> InstalledVersions,
    InventoryQuality InventoryQuality,
    string Detail);

public sealed record RebootDetectionResult(
    bool Pending,
    IReadOnlyList<RebootReason> Reasons,
    ProviderQuality Quality,
    ProviderFailureKind Failure,
    string Detail);

public sealed record TrustedWinGetResolution(
    bool Trusted,
    string ExecutablePath,
    ProviderFailureKind Failure,
    string Detail);

public sealed record WinGetProcessResult(
    int ExitCode,
    string StdOut,
    string StdErr,
    string ExportJson,
    bool TimedOut,
    bool Cancelled,
    bool OutputLimitExceeded,
    ProviderFailureKind Failure);

public interface IInstalledPackageInventory
{
    Task<InstalledPackageInventoryResult> ReadAsync(CancellationToken cancellationToken = default);
}

public interface IAvailableUpdateInventory
{
    Task<AvailableUpdateInventoryResult> ReadAsync(CancellationToken cancellationToken = default);
}

public interface IExternalApplicationInventory
{
    Task<RegistryInventoryResult> ReadAsync(CancellationToken cancellationToken = default);
}

public interface IRebootStateProvider
{
    Task<RebootDetectionResult> ReadAsync(CancellationToken cancellationToken = default);
}

public interface IWinGetResolver
{
    Task<TrustedWinGetResolution> ResolveAsync(CancellationToken cancellationToken = default);
}

public interface IWinGetReadOnlyProcessRunner
{
    Task<WinGetProcessResult> RunAsync(WinGetReadOnlyOperation operation, CancellationToken cancellationToken = default, string? exactPackageId = null);
}

// Later phases own these mutation and transport boundaries. Phase 3 does not implement them.
public interface IActionWorkerBoundary;
public interface IVendorProvider;
public interface ICredentialStore;
