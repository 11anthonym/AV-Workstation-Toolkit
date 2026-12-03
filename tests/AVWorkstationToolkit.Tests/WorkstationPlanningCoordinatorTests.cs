using AVWorkstationToolkit.Application.Inventory;
using AVWorkstationToolkit.Application.Planning;
using AVWorkstationToolkit.Application.Providers;
using AVWorkstationToolkit.Domain.Catalog;
using AVWorkstationToolkit.Infrastructure.Windows.Catalog;

namespace AVWorkstationToolkit.Tests;

[TestClass]
public sealed class WorkstationPlanningCoordinatorTests
{
    [TestMethod]
    public async Task PartialWinGetEvidenceAllowsOnlyIndependentlyConfirmedActions()
    {
        var ids = new[] { "Fixture.A", "Fixture.B", "Fixture.C", "Fixture.D", "Fixture.E", "Fixture.F", "Fixture.G", "Fixture.H", "Git.Git" };
        var catalog = new CatalogParser(new DateOnly(2026, 8, 28)).NormalizeManagedCatalog(
            ids.Select(id => new ManagedPackageInput("Standard", "Fixture", id, id, "None", "fixture", null, null)), "NeverMatch");
        var installed = new InstalledPackageInventoryResult(ProviderQuality.Partial, ProviderFailureKind.PartialInventory,
            [new("Fixture.A", "2.0"), new("Fixture.B", "1.0"), new("Fixture.E", "Unknown"), new("Fixture.F", "3.0")],
            "Partial", "", new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Fixture.C", "Fixture.H", "Git.Git" },
            new Dictionary<string, InstalledPackageIssue>(StringComparer.OrdinalIgnoreCase)
            {
                ["Fixture.D"] = new(InstalledPackageIssueKind.AmbiguousIdentity, "Cannot correlate this display name.")
            });
        var updates = new AvailableUpdateInventoryResult(ProviderQuality.Complete, ProviderFailureKind.None,
            [new("Fixture.B", "1.0", "2.0"), new("Fixture.D", "1.0", "2.0"), new("Fixture.F", "1.0", "2.0"),
             new("Fixture.H", "1.0", "2.0")],
            "ok", "");
        var registry = Registry(ProviderQuality.Complete) with
        {
            Records = [new(RegistryInventorySource.Hklm64, "Git version 2.39.0", "2.39.0")]
        };
        var plan = await new WorkstationPlanningCoordinator(catalog, new InstalledProvider(installed), new UpdateProvider(updates),
            new RegistryProvider(registry), new RebootProvider(new(false, [], ProviderQuality.Complete, ProviderFailureKind.None, "clear")))
            .RefreshAsync();

        var states = plan.Packages.ToDictionary(item => item.Package.Id);
        Assert.AreEqual(PackageStatus.Current, states["Fixture.A"].Status);
        Assert.AreEqual(PackageAction.Update, states["Fixture.B"].Action);
        Assert.AreEqual(PackageAction.Install, states["Fixture.C"].Action);
        Assert.AreEqual(PackageStatus.InventoryIncomplete, states["Fixture.D"].Status);
        Assert.IsTrue(states["Fixture.E"].Installed);
        Assert.AreEqual(PackageStatus.CheckUnavailable, states["Fixture.E"].Status);
        Assert.AreEqual("3.0", states["Fixture.F"].InstalledVersion);
        Assert.AreEqual(PackageStatus.CheckUnavailable, states["Fixture.F"].Status);
        Assert.AreEqual(PackageStatus.InventoryIncomplete, states["Fixture.G"].Status);
        Assert.AreEqual(PackageStatus.InventoryIncomplete, states["Fixture.H"].Status);
        Assert.AreEqual(PackageStatus.InventoryIncomplete, states["Git.Git"].Status);
        Assert.AreEqual(2, plan.Summary.ManagedActions);
        Assert.AreEqual(6, plan.Summary.InventoryWarnings);
        Assert.AreEqual(0, plan.Summary.Errors);
    }

    [TestMethod]
    public async Task UnavailableWinGetInventoryCannotBecomeMissingOrCurrent()
    {
        var catalog = new CatalogParser(new DateOnly(2026, 8, 28)).NormalizeManagedCatalog(
            [new("Standard", "Fixture", "Fixture.Managed", "Fixture", "None", "fixture", null, null)], "NeverMatch");
        var coordinator = new WorkstationPlanningCoordinator(
            catalog,
            new InstalledProvider(new(ProviderQuality.Unavailable, ProviderFailureKind.ProviderUnavailable, [], "unavailable", string.Empty)),
            new UpdateProvider(new(ProviderQuality.Unavailable, ProviderFailureKind.ProviderUnavailable, [], "unavailable", string.Empty)),
            new RegistryProvider(Registry(ProviderQuality.Complete)),
            new RebootProvider(new(false, [], ProviderQuality.Complete, ProviderFailureKind.None, "clear")));

        var plan = await coordinator.RefreshAsync();

        Assert.AreEqual(PackageStatus.Error, plan.Packages[0].Status);
        Assert.AreEqual("WingetInventoryUnavailable", plan.Packages[0].ReasonCode);
        Assert.HasCount(2, plan.Providers.Warnings);
    }

    [TestMethod]
    public async Task MalformedWinGetUpdateInventoryCannotPresentInstalledPackageAsCurrent()
    {
        var catalog = new CatalogParser(new DateOnly(2026, 8, 28)).NormalizeManagedCatalog(
            [new("Standard", "Fixture", "Fixture.Managed", "Fixture", "None", "fixture", null, null)], "NeverMatch");
        var coordinator = new WorkstationPlanningCoordinator(
            catalog,
            new InstalledProvider(new(ProviderQuality.Complete, ProviderFailureKind.None,
                [new("Fixture.Managed", "1.0")], "installed inventory loaded", string.Empty)),
            new UpdateProvider(new(ProviderQuality.Malformed, ProviderFailureKind.MalformedOutput, [],
                "WinGet update output contains a malformed package row.", string.Empty)),
            new RegistryProvider(Registry(ProviderQuality.Complete)),
            new RebootProvider(new(false, [], ProviderQuality.Complete, ProviderFailureKind.None, "clear")));

        var plan = await coordinator.RefreshAsync();
        var state = plan.Packages.Single();

        Assert.IsTrue(state.Installed);
        Assert.AreEqual("1.0", state.InstalledVersion);
        Assert.AreEqual(PackageStatus.CheckUnavailable, state.Status);
        Assert.AreEqual("WingetUpdateCheckUnavailable", state.ReasonCode);
        Assert.AreEqual(PackageAction.None, state.Action);
        Assert.AreEqual(InventoryQuality.Unavailable, state.InventoryQuality);
        Assert.IsFalse(state.CanSelect);
        Assert.AreEqual(0, plan.Summary.Current);
        Assert.AreEqual(1, plan.Summary.CheckUnavailable);
        Assert.HasCount(1, plan.Providers.Warnings);
    }

    [TestMethod]
    public async Task PartialExternalInventoryProducesExplicitIncompleteState()
    {
        const string externalJson = """
        {"SchemaVersion":3,"Packages":[{"Profile":"Field","Name":"Fixture external","Id":"Fixture.External","Risk":"None","Note":"fixture","Deployment":"ManualHold","Maintenance":"Hold","KnownVersion":"1.0","Detection":{"RegistryDisplayNamePattern":"^Fixture External$","RegistryVersionPattern":"(?<Version>\\d+\\.\\d+)","VersionPolicy":"AtLeast"},"Release":{"Mode":"VendorPage","Channel":"Current","Uri":"https://example.com/tool","VersionPattern":"(?<Version>\\d+\\.\\d+)"},"Delivery":{"Mode":"VendorPage","Uri":"https://example.com/tool"},"Metadata":{"Vendor":"Fixture","ProductFamily":"Fixture","ApplicationType":["FieldUtility"],"Priority":"P2","Roles":["FieldService"],"DeploymentClass":"ManualHandoff","MaintenancePolicy":"VendorManaged","VersionRule":"Latest","CurrentOrLegacy":"Current","LicensingModel":["FREE"],"DownloadAccess":["PUBLIC-PAGE"],"SupportedOS":["Windows"],"OfficialProductUri":"https://example.com/tool","ValidationMethod":["Registry"]}}]}
        """;
        var catalog = new CatalogParser(new DateOnly(2026, 8, 28)).ParseExternalCatalog(externalJson);
        var registry = new RegistryInventoryResult(
            ProviderQuality.Partial, ProviderFailureKind.PartialInventory, [],
            [new(RegistryInventorySource.Hklm64, true, 0, "ok"), new(RegistryInventorySource.Hklm32, true, 0, "ok"), new(RegistryInventorySource.Hkcu, false, 0, "failed")],
            "1 of 3 registry sources unavailable.");
        var coordinator = new WorkstationPlanningCoordinator(
            catalog,
            new InstalledProvider(new(ProviderQuality.Complete, ProviderFailureKind.None, [], "ok", string.Empty)),
            new UpdateProvider(new(ProviderQuality.Complete, ProviderFailureKind.None, [], "ok", string.Empty)),
            new RegistryProvider(registry),
            new RebootProvider(new(false, [], ProviderQuality.Complete, ProviderFailureKind.None, "clear")));

        var plan = await coordinator.RefreshAsync();

        Assert.AreEqual(PackageStatus.InventoryIncomplete, plan.Packages[0].Status);
        Assert.AreEqual(InventoryQuality.Partial, plan.Packages[0].InventoryQuality);
        Assert.HasCount(1, plan.Providers.Warnings);
    }

    [TestMethod]
    public async Task ParentCatalogEvidencePreventsRepresentativeCrestronChildrenFromFallingIntoCheckUnavailable()
    {
        var catalog = new RepositoryCatalogLoader().Load(RepositoryRoot());
        var cases = new[]
        {
            new { Id = "Crestron.Database", Name = "Crestron Database", ProductId = "9", Installed = "209.0", Available = "210.0" },
            new { Id = "Crestron.DeviceDatabase", Name = "Crestron Device Database", ProductId = "10", Installed = "119.0", Available = "120.0" },
            new { Id = "Crestron.Toolbox", Name = "Crestron Toolbox", ProductId = "137", Installed = "3.124.0", Available = "3.125.0" },
            new { Id = "Crestron.SmartGraphics", Name = "Crestron Smart Graphics", ProductId = "400", Installed = "2.17.0", Available = "2.18.0" },
            new { Id = "Crestron.DMNVXTool", Name = "Crestron DM NVX Tool", ProductId = "406", Installed = "1.4.0", Available = "1.5.0" }
        };
        var registry = new RegistryInventoryResult(ProviderQuality.Complete, ProviderFailureKind.None,
            [.. cases.Select(item => new RegistryUninstallRecord(RegistryInventorySource.Hklm64, item.Name, item.Installed))],
            [new(RegistryInventorySource.Hklm64, true, cases.Length, "ok"), new(RegistryInventorySource.Hklm32, true, 0, "ok"), new(RegistryInventorySource.Hkcu, true, 0, "ok")], "ok");
        var releases = cases.Select(item => new ExternalReleaseEvidence(item.Id, item.Available, item.Available, true, true,
            "https://www.crestron.com/liveupdate/MasterInstallerSFTP.xml", string.Empty,
            $"Parent provider catalog reports {item.Available} for product {item.ProductId}.",
            [new(item.ProductId, item.Name, item.Available, $"/software/{item.ProductId}/{item.Available}/setup.exe", "setup.exe", 1_048_576, false)])).ToArray();
        var coordinator = new WorkstationPlanningCoordinator(catalog,
            new InstalledProvider(new(ProviderQuality.Complete, ProviderFailureKind.None, [], "ok", string.Empty)),
            new UpdateProvider(new(ProviderQuality.Complete, ProviderFailureKind.None, [], "ok", string.Empty)),
            new RegistryProvider(registry),
            new RebootProvider(new(false, [], ProviderQuality.Complete, ProviderFailureKind.None, "clear")),
            externalReleases: new ReleaseProvider(new(releases, ProviderQuality.Complete, ProviderFailureKind.None, "ok")));

        var plan = await coordinator.RefreshAsync();
        foreach (var item in cases)
        {
            var state = plan.Packages.Single(package => package.Package.Id == item.Id);
            Assert.AreEqual(PackageStatus.ManualUpdate, state.Status, item.Id);
            Assert.AreEqual(item.Available, state.AvailableVersion, item.Id);
            Assert.AreNotEqual(PackageStatus.CheckUnavailable, state.Status, item.Id);
            Assert.AreEqual(item.Available, plan.ExternalReleases![item.Id].ObservedVersion, item.Id);
            Assert.IsFalse(state.Package.HasManagedExecutionAuthority, item.Id);
        }
    }

    private static RegistryInventoryResult Registry(ProviderQuality quality) => new(
        quality, ProviderFailureKind.None, [],
        [new(RegistryInventorySource.Hklm64, true, 0, "ok"), new(RegistryInventorySource.Hklm32, true, 0, "ok"), new(RegistryInventorySource.Hkcu, true, 0, "ok")], "ok");

    private sealed class InstalledProvider(InstalledPackageInventoryResult result) : IInstalledPackageInventory
    {
        public Task<InstalledPackageInventoryResult> ReadAsync(CancellationToken cancellationToken = default) => Task.FromResult(result);
    }
    private sealed class UpdateProvider(AvailableUpdateInventoryResult result) : IAvailableUpdateInventory
    {
        public Task<AvailableUpdateInventoryResult> ReadAsync(CancellationToken cancellationToken = default) => Task.FromResult(result);
    }
    private sealed class RegistryProvider(RegistryInventoryResult result) : IExternalApplicationInventory
    {
        public Task<RegistryInventoryResult> ReadAsync(CancellationToken cancellationToken = default) => Task.FromResult(result);
    }
    private sealed class RebootProvider(RebootDetectionResult result) : IRebootStateProvider
    {
        public Task<RebootDetectionResult> ReadAsync(CancellationToken cancellationToken = default) => Task.FromResult(result);
    }
    private sealed class ReleaseProvider(ExternalReleaseInventoryResult result) : IExternalReleaseInventory
    {
        public Task<ExternalReleaseInventoryResult> ReadAsync(CancellationToken cancellationToken = default) => Task.FromResult(result);
    }

    private static string RepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "VERSION"))) current = current.Parent;
        return current?.FullName ?? throw new DirectoryNotFoundException("Repository root was not found.");
    }
}
