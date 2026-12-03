using AVWorkstationToolkit.Infrastructure.Windows.Processes;
using AVWorkstationToolkit.Infrastructure.Windows.Reboot;
using AVWorkstationToolkit.Infrastructure.Windows.Registry;
using AVWorkstationToolkit.Infrastructure.Windows.WinGet;
using AVWorkstationToolkit.Application.Inventory;
using AVWorkstationToolkit.Domain.Catalog;
using AVWorkstationToolkit.Infrastructure.Windows.Catalog;

namespace AVWorkstationToolkit.IntegrationTests;

/// <summary>
/// Exercises the production read-only Windows providers against the current host and reports what
/// each one could actually observe. It never installs, updates or otherwise mutates state, and it
/// never treats the host's software list as expected data.
/// </summary>
public static class ProviderLiveChecks
{
    public static async Task<object> RunAsync()
    {
        var resolver = new WindowsWinGetResolver();
        var resolution = await resolver.ResolveAsync().ConfigureAwait(false);
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "VERSION"))) root = root.Parent;
        if (root is null) throw new DirectoryNotFoundException("Repository root was not found for read-only provider checks.");
        var managed = new RepositoryCatalogLoader().Load(root.FullName).Items.Where(item => item.Authority == CatalogAuthority.ManagedWinGet)
            .Select(item => (item.Id, item.Name)).ToArray();
        var runner = new WinGetReadOnlyProcessRunner(resolver, TimeSpan.FromSeconds(30), managed.Select(item => item.Id));
        var inventoryTimer = System.Diagnostics.Stopwatch.StartNew();
        var installed = await new WinGetInstalledPackageInventory(runner, managed).ReadAsync().ConfigureAwait(false);
        var installedMilliseconds = inventoryTimer.ElapsedMilliseconds;
        inventoryTimer.Restart();
        var updates = await new WinGetAvailableUpdateInventory(runner).ReadAsync().ConfigureAwait(false);
        var updateMilliseconds = inventoryTimer.ElapsedMilliseconds;
        var registry = await new WindowsUninstallRegistryInventory().ReadAsync().ConfigureAwait(false);
        var reboot = await new WindowsRebootStateProvider().ReadAsync().ConfigureAwait(false);
        // Which installed managed apps the open-app check can locate programs for, read-only. Nothing is closed.
        var locator = new RegistryInstalledProgramLocator();
        var ids = AVWorkstationToolkit.Domain.Workstation.ManagedApplicationDetectors.Patterns.Keys.ToArray();
        var timer = System.Diagnostics.Stopwatch.StartNew();
        var located = ids
            .Select(id => new { Id = id, Programs = locator.Locate(id).Count })
            .Where(item => item.Programs > 0)
            .OrderBy(item => item.Id, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var firstPass = timer.ElapsedMilliseconds;
        timer.Restart();
        foreach (var id in ids) _ = locator.Locate(id);
        var secondPass = timer.ElapsedMilliseconds;
        return new
        {
            OpenAppProgramsLocated = located,
            OpenAppLocateMilliseconds = new { Packages = ids.Length, FirstPass = firstPass, SecondPass = secondPass },
            WinGetResolution = resolution.Trusted ? "Available" : "Unavailable",
            WinGetResolutionDetail = resolution.Detail,
            InstalledInventory = installed.Quality.ToString(),
            InstalledFailure = installed.Failure.ToString(),
            InstalledCount = installed.Packages.Count,
            InstalledDetail = installed.Detail,
            InstalledMilliseconds = installedMilliseconds,
            UpdateMilliseconds = updateMilliseconds,
            VerifiedAbsent = installed.VerifiedAbsentIds?.Count ?? 0,
            Uncertain = installed.PackageIssues?.Count ?? 0,
            InstalledIssues = (installed.PackageIssues ?? new Dictionary<string, InstalledPackageIssue>())
                .Select(item => new { Id = item.Key, Classification = item.Value.Kind.ToString() }),
            UpdateInventory = updates.Quality.ToString(),
            UpdateFailure = updates.Failure.ToString(),
            UpdateCount = updates.Updates.Count,
            RegistryInventory = registry.Quality.ToString(),
            RegistrySources = registry.Sources.Select(source => new { Source = source.Source.ToString(), source.Available, source.EntryCount }),
            RebootDetection = reboot.Quality.ToString(),
            reboot.Pending,
            Reasons = reboot.Reasons.Select(reason => reason.ToString())
        };
    }
}
