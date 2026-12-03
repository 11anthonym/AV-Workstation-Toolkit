using System.ComponentModel;
using AVWorkstationToolkit.App.Services;
using AVWorkstationToolkit.Infrastructure.Windows.Catalog;
using AVWorkstationToolkit.App.ViewModels;
using AVWorkstationToolkit.Application.Inventory;
using AVWorkstationToolkit.Application.Planning;
using AVWorkstationToolkit.Domain.Catalog;
using AVWorkstationToolkit.Domain.Planning;
using AVWorkstationToolkit.Application.Providers;
using System.Text.Json;
using AVWorkstationToolkit.Application.Compatibility;
using AVWorkstationToolkit.Application.Catalog;
using AVWorkstationToolkit.Application.Details;
using AVWorkstationToolkit.Application.Vendors;
using System.Diagnostics;
using System.Collections.Specialized;
using System.Windows.Threading;

namespace AVWorkstationToolkit.Tests;

[TestClass]
public sealed class CompiledPresentationTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void ReadOnlyIntegrationContractExercisesEveryCompleteProvider()
    {
        var outcomes = ReadOnlyIntegrationContract.Evaluate(new ProviderRefreshSummary(
            ProviderQuality.Complete, ProviderQuality.Complete, ProviderQuality.Complete, ProviderQuality.Complete, []));

        Assert.HasCount(4, outcomes);
        Assert.IsTrue(outcomes.All(outcome => outcome.Classification == ReadOnlyIntegrationContract.ProviderClassification.Exercised));
        CollectionAssert.AreEqual(
            new[] { "WinGetInstalledInventory", "WinGetUpdateCheck", "ExternalApplicationInventory", "RestartDetection" },
            outcomes.Select(outcome => outcome.Name).ToArray());
        Assert.AreEqual("READONLY_PROVIDER name=RestartDetection quality=Complete classification=exercised", outcomes[3].Report());
    }

    [TestMethod]
    public void ReadOnlyIntegrationContractFailsAProviderThatWasExercisedAndReturnedMalformedOutput()
    {
        var outcomes = ReadOnlyIntegrationContract.Evaluate(new ProviderRefreshSummary(
            ProviderQuality.Complete, ProviderQuality.Malformed, ProviderQuality.Complete, ProviderQuality.Complete, [],
            ProviderFailureKind.None, ProviderFailureKind.MalformedOutput, ProviderFailureKind.None, ProviderFailureKind.None,
            "", "WinGet update output contains a malformed package row.\r\nLine 4"));

        var failed = outcomes.Where(outcome => outcome.Classification == ReadOnlyIntegrationContract.ProviderClassification.Failed).ToArray();
        Assert.HasCount(1, failed);
        Assert.AreEqual("WinGetUpdateCheck", failed[0].Name);
        // The diagnostic has to name the provider and its quality, and stay on one reportable line.
        var report = failed[0].Report();
        Assert.IsTrue(report.Contains("quality=Malformed", StringComparison.Ordinal), report);
        Assert.IsTrue(report.Contains("failure=MalformedOutput", StringComparison.Ordinal), report);
        Assert.IsTrue(report.Contains("classification=failed", StringComparison.Ordinal), report);
        Assert.DoesNotContain("\n", report);
    }

    [TestMethod]
    public void ReadOnlyIntegrationContractTreatsUntrustedWinGetAsNotApplicableRatherThanAFailure()
    {
        // A workstation with no trusted Desktop App Installer WinGet is a supported configuration:
        // the plan degrades to unavailable managed inventory and warns rather than failing.
        var outcomes = ReadOnlyIntegrationContract.Evaluate(new ProviderRefreshSummary(
            ProviderQuality.Unavailable, ProviderQuality.Unavailable, ProviderQuality.Complete, ProviderQuality.Complete, [],
            ProviderFailureKind.TrustFailure, ProviderFailureKind.TrustFailure, ProviderFailureKind.None, ProviderFailureKind.None,
            "WinGet candidate failed Desktop App Installer trust policy.", "WinGet candidate failed Desktop App Installer trust policy."));

        Assert.IsFalse(outcomes.Any(outcome => outcome.Classification == ReadOnlyIntegrationContract.ProviderClassification.Failed));
        Assert.AreEqual(2, outcomes.Count(outcome => outcome.Classification == ReadOnlyIntegrationContract.ProviderClassification.NotApplicable));
        // A tolerated provider must still be reported, never silently dropped.
        Assert.IsTrue(outcomes[0].Report().Contains("classification=not-applicable", StringComparison.Ordinal), outcomes[0].Report());
    }

    [TestMethod]
    public void ReadOnlyIntegrationContractStillFailsProvidersThatAreAlwaysApplicable()
    {
        // The not-applicable allowance is scoped to the WinGet trust disposition. A registry provider
        // that could not be read, or one that returned a partial answer, remains a failure.
        var outcomes = ReadOnlyIntegrationContract.Evaluate(new ProviderRefreshSummary(
            ProviderQuality.Complete, ProviderQuality.Complete, ProviderQuality.Unavailable, ProviderQuality.Partial, [],
            ProviderFailureKind.None, ProviderFailureKind.None, ProviderFailureKind.ProviderUnavailable, ProviderFailureKind.PartialInventory,
            "", "", "All registry sources are unavailable.", "Reboot-state detection was incomplete for 1 of 2 supported signals."));

        var failed = outcomes.Where(outcome => outcome.Classification == ReadOnlyIntegrationContract.ProviderClassification.Failed).ToArray();
        CollectionAssert.AreEqual(new[] { "ExternalApplicationInventory", "RestartDetection" }, failed.Select(outcome => outcome.Name).ToArray());
    }

    [TestMethod]
    public void ReadOnlyIntegrationContractFailsWinGetFailuresOtherThanAnAbsentProvider()
    {
        // Unavailable on its own is not the tolerated case: only the trust disposition is.
        var outcomes = ReadOnlyIntegrationContract.Evaluate(new ProviderRefreshSummary(
            ProviderQuality.Unavailable, ProviderQuality.Unavailable, ProviderQuality.Complete, ProviderQuality.Complete, [],
            ProviderFailureKind.ExecutionFailed, ProviderFailureKind.TimedOut, ProviderFailureKind.None, ProviderFailureKind.None));

        var failed = outcomes.Where(outcome => outcome.Classification == ReadOnlyIntegrationContract.ProviderClassification.Failed).ToArray();
        CollectionAssert.AreEqual(new[] { "WinGetInstalledInventory", "WinGetUpdateCheck" }, failed.Select(outcome => outcome.Name).ToArray());
    }

    [TestMethod]
    public void WindowPlacementFitsOversizedWindowInsideUsableWorkArea()
    {
        var fitted = WindowWorkAreaPlacement.Fit(
            new WindowWorkAreaPlacement.PixelBounds(-128, -90, 1280, 860),
            new WindowWorkAreaPlacement.PixelBounds(0, 40, 1024, 680));

        Assert.AreEqual(new WindowWorkAreaPlacement.PixelBounds(0, 40, 1024, 680), fitted);
    }

    [TestMethod]
    public void WindowPlacementCentersNormalWindowOnMonitorWithNegativeCoordinates()
    {
        var fitted = WindowWorkAreaPlacement.Fit(
            new WindowWorkAreaPlacement.PixelBounds(0, 0, 800, 600),
            new WindowWorkAreaPlacement.PixelBounds(-1920, 0, 1920, 1040));

        Assert.AreEqual(new WindowWorkAreaPlacement.PixelBounds(-1360, 220, 800, 600), fitted);
    }

    [TestMethod]
    public async Task SearchTextSetterIsImmediateAndDebouncesCatalogWork()
    {
        var debounce = TimeSpan.FromMilliseconds(120);
        var clock = new SteppedTimeProvider();
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries(), searchDebounce: debounce, timeProvider: clock);
        await viewModel.RefreshAsync();
        // Let the search the refresh started finish first. Without a UI dispatcher its result would otherwise
        // be applied on a pool thread in the middle of the edit below; the app applies both on the UI thread.
        await viewModel.SearchCompletion;
        var stopwatch = Stopwatch.StartNew();

        viewModel.SearchText = "DM-NVX-363";

        stopwatch.Stop();
        Assert.IsLessThan(75, stopwatch.ElapsedMilliseconds, "The typing path performed synchronous catalog work.");
        Assert.IsTrue(viewModel.SearchInProgress);
        Assert.AreEqual("Searching…", viewModel.SearchStatusText);
        Assert.IsEmpty(viewModel.CompatibilityMatches);
        clock.Advance(debounce - TimeSpan.FromMilliseconds(1));
        await Task.Delay(40); // Time for a search that skipped the debounce to surface; the stepped clock holds the real one.
        Assert.IsEmpty(viewModel.CompatibilityMatches, "The compatibility search ran before the debounce interval.");

        clock.Advance(TimeSpan.FromMilliseconds(1));
        await viewModel.SearchCompletion;
        Assert.IsFalse(viewModel.SearchInProgress);
        Assert.AreEqual("DM-NVX-363", viewModel.CompatibilityMatches.First().Title);
    }

    [TestMethod]
    public async Task FirstCharacterAndClearBothStayOffTheTypingPathUntilDebounceCompletes()
    {
        var debounce = TimeSpan.FromMilliseconds(120);
        var clock = new SteppedTimeProvider();
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries(), searchDebounce: debounce, timeProvider: clock);
        await viewModel.RefreshAsync();
        // Let the search the refresh started finish first. Without a UI dispatcher its result would otherwise
        // be applied on a pool thread in the middle of the edit below; the app applies both on the UI thread.
        await viewModel.SearchCompletion;

        viewModel.SearchText = "Z";

        Assert.IsTrue(viewModel.SearchInProgress);
        Assert.HasCount(6, viewModel.VisiblePackages);
        clock.Advance(debounce - TimeSpan.FromMilliseconds(1));
        await Task.Delay(40); // Time for a search that skipped the debounce to surface; the stepped clock holds the real one.
        Assert.HasCount(6, viewModel.VisiblePackages, "A one-character query rebuilt rows before the debounce interval.");
        clock.Advance(TimeSpan.FromMilliseconds(1));
        await viewModel.SearchCompletion;
        Assert.HasCount(1, viewModel.VisiblePackages);
        Assert.AreEqual("Fixture.Awareness", viewModel.VisiblePackages[0].Id);

        viewModel.SearchText = string.Empty;

        Assert.IsTrue(viewModel.SearchInProgress);
        Assert.HasCount(1, viewModel.VisiblePackages);
        clock.Advance(debounce - TimeSpan.FromMilliseconds(1));
        await Task.Delay(40); // Time for a search that skipped the debounce to surface; the stepped clock holds the real one.
        Assert.HasCount(1, viewModel.VisiblePackages, "Clearing search rebuilt rows on the typing path.");
        clock.Advance(TimeSpan.FromMilliseconds(1));
        await viewModel.SearchCompletion;
        Assert.HasCount(6, viewModel.VisiblePackages);
        Assert.AreEqual(string.Empty, viewModel.SearchStatusText);
    }

    [TestMethod]
    public async Task RapidTypingCancelsStaleSearchAndOnlyNewestQueryApplies()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries(), searchDebounce: TimeSpan.FromMilliseconds(80));
        await viewModel.RefreshAsync();

        viewModel.SearchText = "CP4N";
        var staleSearch = viewModel.SearchCompletion;
        await Task.Delay(20);
        viewModel.SearchText = "Core 110f";
        await Task.Delay(20);
        viewModel.SearchText = "CAM520 Pro2";
        await viewModel.SearchCompletion;
        await staleSearch;

        Assert.IsFalse(viewModel.SearchInProgress);
        Assert.IsTrue(viewModel.CompatibilityMatches.Any(item => item.Title == "CAM520 Pro2"));
        Assert.IsFalse(viewModel.CompatibilityMatches.Any(item => item.Title is "CP4N" or "Core 110f"));
    }

    [TestMethod]
    public async Task SearchBoundsResultsAndClearingOrShortQueriesResetState()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries(), searchDebounce: TimeSpan.Zero);
        await viewModel.RefreshAsync();

        viewModel.SearchText = "e";
        await viewModel.SearchCompletion;
        Assert.IsEmpty(viewModel.CompatibilityMatches);
        Assert.AreEqual("Type at least 2 characters to search devices and software.", viewModel.SearchStatusText);

        viewModel.SearchText = "software";
        await viewModel.SearchCompletion;
        Assert.IsLessThanOrEqualTo(MainWindowViewModel.LiveCompatibilityResultLimit, viewModel.CompatibilityMatches.Count);

        viewModel.SearchText = string.Empty;
        await viewModel.SearchCompletion;
        Assert.IsEmpty(viewModel.CompatibilityMatches);
        Assert.AreEqual(string.Empty, viewModel.SearchStatusText);
        Assert.HasCount(viewModel.Packages.Count, viewModel.VisiblePackages);
    }

    [TestMethod]
    public async Task PackageSearchIndexIsBuiltOncePerPlanAndVisibleBindingRemainsStable()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreateLargePlan(360)), searchDebounce: TimeSpan.Zero);
        await viewModel.RefreshAsync();
        var visibleBinding = viewModel.VisiblePackages;
        var visiblePropertyReplacements = 0;
        var visibleCollectionResets = 0;
        viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MainWindowViewModel.VisiblePackages)) visiblePropertyReplacements++;
        };
        ((INotifyCollectionChanged)viewModel.VisiblePackages).CollectionChanged += (_, args) =>
        {
            if (args.Action == NotifyCollectionChangedAction.Reset) visibleCollectionResets++;
        };

        foreach (var query in new[] { "App 0", "Vendor 2", "control", "Fixture.App035", string.Empty })
        {
            viewModel.SearchText = query;
            await viewModel.SearchCompletion;
        }

        var metrics = viewModel.ResponsivenessMetrics;
        Assert.AreSame(visibleBinding, viewModel.VisiblePackages, "Search replaced the DataGrid ItemsSource binding.");
        Assert.AreEqual(0, visiblePropertyReplacements, "Search rebound the full VisiblePackages property.");
        Assert.IsLessThanOrEqualTo(5, visibleCollectionResets, "Search emitted more than one bounded result reset per query.");
        Assert.AreEqual(1L, metrics.PackageSearchIndexBuilds);
        Assert.AreEqual(360L, metrics.PackageSearchEntriesIndexed, "Search text was rebuilt after the plan snapshot was indexed.");
    }

    [TestMethod]
    public async Task ApplyPlanAndBulkSelectionUseBoundedNotifications()
    {
        using var viewModel = new MainWindowViewModel(
            new QueueCoordinator(CreateLargePlan(360), CreateLargePlan(360)), searchDebounce: TimeSpan.Zero);
        await viewModel.RefreshAsync();
        var packageEvents = 0;
        ((INotifyCollectionChanged)viewModel.Packages).CollectionChanged += (_, _) => packageEvents++;
        var selectionBefore = viewModel.ResponsivenessMetrics.SelectionStateUpdates;

        viewModel.QuickViewCommand.Execute("Missing");
        viewModel.ClearSelection();
        var bulkSelectionUpdates = viewModel.ResponsivenessMetrics.SelectionStateUpdates - selectionBefore;
        await viewModel.RefreshAsync();

        Assert.AreEqual(2L, bulkSelectionUpdates, "Quick View and Clear Selection should each publish selection state once.");
        Assert.AreEqual(1, packageEvents, "A refreshed 360-row plan should publish one batched package collection reset.");
    }

    [TestMethod]
    public void ProductionScaleInteractionKeepsTheDispatcherResponsive()
    {
        Exception? failure = null;
        TimeSpan dispatcherLatency = TimeSpan.MaxValue;
        PresentationResponsivenessMetrics? finalMetrics = null;
        using var completed = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            try
            {
                var dispatcher = Dispatcher.CurrentDispatcher;
                MainWindowViewModel? viewModel = null;
                _ = dispatcher.BeginInvoke(DispatcherPriority.Normal, () =>
                {
                    viewModel = new MainWindowViewModel(
                        new QueueCoordinator(CreateLargePlan(360), CreateLargePlan(360)),
                        searchDebounce: TimeSpan.FromMilliseconds(175),
                        presentationDispatcher: dispatcher);
                    viewModel.RefreshAsync().GetAwaiter().GetResult();

                    _ = dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
                    {
                        foreach (var query in new[] { "D", "DM", "DM-", "DM-N", "DM-NVX", "DM-NVX-363" })
                            viewModel.SearchText = query;
                        viewModel.SelectedManufacturer = viewModel.ManufacturerOptions.Single(item => item.Value == "Vendor 3");
                        viewModel.SelectedPriority = viewModel.PriorityOptions.Single(item => item.Value == PackagePriority.P1);
                        viewModel.QuickViewCommand.Execute("Missing");
                        viewModel.ClearSelection();
                        viewModel.SetSort("VendorSortKey", ListSortDirection.Descending);
                        _ = viewModel.RefreshAsync();
                    });

                    var probe = DispatcherResponsivenessProbe.MeasureAsync(dispatcher);
                    _ = FinishAsync(probe, viewModel, dispatcher);
                });
                Dispatcher.Run();
            }
            catch (Exception exception)
            {
                failure = exception;
                completed.Set();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.IsTrue(completed.Wait(TimeSpan.FromSeconds(15)), "The production-scale dispatcher probe timed out.");
        thread.Join(TimeSpan.FromSeconds(2));
        if (failure is not null) throw new AssertFailedException("The dispatcher responsiveness probe failed.", failure);

        Assert.IsLessThan(250d, dispatcherLatency.TotalMilliseconds,
            $"Production-scale interaction stalled the dispatcher for {dispatcherLatency.TotalMilliseconds:F1} ms.");
        Assert.IsNotNull(finalMetrics);
        Assert.AreEqual(2L, finalMetrics.PackageSearchIndexBuilds);
        Assert.AreEqual(720L, finalMetrics.PackageSearchEntriesIndexed);
        Assert.IsLessThanOrEqualTo(5L, finalMetrics.SelectionStateUpdates,
            "Production-scale bulk operations published a selection notification storm.");
        TestContext.WriteLine(
            $"360-package dispatcher latency: {dispatcherLatency.TotalMilliseconds:F1} ms; " +
            $"index builds: {finalMetrics.PackageSearchIndexBuilds}; visible resets: {finalMetrics.VisibleCollectionResets}; " +
            $"selection state updates: {finalMetrics.SelectionStateUpdates}.");

        async Task FinishAsync(Task<TimeSpan> probe, MainWindowViewModel viewModel, Dispatcher dispatcher)
        {
            try
            {
                dispatcherLatency = await probe.ConfigureAwait(false);
                await viewModel.SearchCompletion.ConfigureAwait(false);
                finalMetrics = viewModel.ResponsivenessMetrics;
                viewModel.Dispose();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
            finally
            {
                dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
                completed.Set();
            }
        }
    }

    [TestMethod]
    public async Task InFlightSearchCannotOverwriteNewProfileAndFilterState()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries(), searchDebounce: TimeSpan.FromMilliseconds(120));
        await viewModel.RefreshAsync();
        viewModel.SearchText = "Fixture";
        var staleSearch = viewModel.SearchCompletion;

        viewModel.StandardProfile = false;
        viewModel.SelectedManufacturer = viewModel.ManufacturerOptions.Single(item => item.Value == "Vendor B");
        viewModel.SelectedDiscipline = viewModel.DisciplineOptions.Single(item => item.Value == CatalogDiscipline.Control);
        viewModel.SelectedRole = viewModel.RoleOptions.Single(item => item.Value == PackageRole.ControlProgramming);
        viewModel.SelectedCatalogPreset = viewModel.CatalogPresetOptions.Single(item => item.Value == CatalogPreset.P1);
        await viewModel.SearchCompletion;
        await staleSearch;

        Assert.HasCount(1, viewModel.VisiblePackages);
        Assert.AreEqual("Fixture.Update", viewModel.VisiblePackages[0].Id);
    }

    [TestMethod]
    public async Task InFlightSearchCannotOverwriteNewSortOrder()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries(), searchDebounce: TimeSpan.FromMilliseconds(120));
        await viewModel.RefreshAsync();
        viewModel.SearchText = "Fixture";
        var staleSearch = viewModel.SearchCompletion;

        viewModel.SetSort("VendorSortKey", ListSortDirection.Descending);
        await viewModel.SearchCompletion;
        await staleSearch;

        var vendors = viewModel.VisiblePackages.Select(item => item.VendorSortKey).ToArray();
        CollectionAssert.AreEqual(vendors.OrderByDescending(value => value, StringComparer.OrdinalIgnoreCase).ToArray(), vendors);
    }

    [TestMethod]
    public async Task RefreshInvalidatesSearchUsingPreviousPackageSnapshot()
    {
        using var viewModel = new MainWindowViewModel(
            new QueueCoordinator(CreatePlan(), CreatePlan(updateStatus: PackageStatus.Current)),
            compatibilityService: CreateCompatibilityQueries(), searchDebounce: TimeSpan.FromMilliseconds(120));
        await viewModel.RefreshAsync();
        viewModel.SearchText = "update";
        var staleSearch = viewModel.SearchCompletion;

        await viewModel.RefreshAsync();
        await viewModel.SearchCompletion;
        await staleSearch;

        var refreshed = viewModel.Packages.Single(item => item.Id == "Fixture.Update");
        Assert.AreEqual(PackageStatus.Current, refreshed.Status);
        Assert.AreSame(refreshed, viewModel.VisiblePackages.Single());
    }

    [TestMethod]
    public async Task QuickViewInvalidatesInFlightSearchBeforeSelectingCurrentRows()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries(), searchDebounce: TimeSpan.FromMilliseconds(120));
        await viewModel.RefreshAsync();
        viewModel.SearchText = "Fixture";
        var staleSearch = viewModel.SearchCompletion;

        viewModel.QuickViewCommand.Execute("Missing");
        await viewModel.SearchCompletion;
        await staleSearch;

        Assert.IsTrue(viewModel.IsMissingQuickView);
        Assert.IsTrue(viewModel.VisiblePackages.Any(item => item.Id == "Fixture.Missing"));
        Assert.IsFalse(viewModel.VisiblePackages.Any(item => item.Id == "Fixture.Update"));
        Assert.AreEqual("Fixture.Missing", viewModel.Packages.Single(item => item.Selected).Id);
    }

    [TestMethod]
    public async Task RapidTextAndStateChangesApplyOnlyNewestCompleteRequest()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries(), searchDebounce: TimeSpan.FromMilliseconds(80));
        await viewModel.RefreshAsync();
        viewModel.SearchText = "Fixture";
        viewModel.SelectedManufacturer = viewModel.ManufacturerOptions.Single(item => item.Value == "Vendor B");
        viewModel.SearchText = "update";
        viewModel.SelectedPriority = viewModel.PriorityOptions.Single(item => item.Value == PackagePriority.P1);
        viewModel.SelectedDiscipline = viewModel.DisciplineOptions.Single(item => item.Value == CatalogDiscipline.Control);
        viewModel.SelectedRole = viewModel.RoleOptions.Single(item => item.Value == PackageRole.ControlProgramming);
        viewModel.SetSort("ApplicationSortKey", ListSortDirection.Ascending);

        await viewModel.SearchCompletion;

        Assert.HasCount(1, viewModel.VisiblePackages);
        Assert.AreEqual("Fixture.Update", viewModel.VisiblePackages[0].Id);
        Assert.AreEqual("update", viewModel.SearchText);
    }

    [TestMethod]
    public async Task SuccessfulRefreshBuildsVisibleRowsAndSummary()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()));
        await viewModel.RefreshAsync();
        Assert.HasCount(6, viewModel.Packages);
        Assert.HasCount(6, viewModel.VisiblePackages);
        Assert.AreEqual("6 of 6 apps · 1 up to date · 2 install or update actions · 1 vendor step · 1 inventory only · 0 incomplete checks · 1 information only", viewModel.StatusText);
        Assert.IsFalse(viewModel.IsBusy);
    }

    [TestMethod]
    public async Task FiltersComposeAcrossProfilePriorityManufacturerDisciplineRoleAndSearch()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()));
        await viewModel.RefreshAsync();
        viewModel.SelectedManufacturer = viewModel.ManufacturerOptions.Single(item => item.Value == "Vendor B");
        viewModel.SelectedPriority = viewModel.PriorityOptions.Single(item => item.Value == PackagePriority.P1);
        viewModel.SelectedDiscipline = viewModel.DisciplineOptions.Single(item => item.Value == CatalogDiscipline.Control);
        viewModel.SelectedRole = viewModel.RoleOptions.Single(item => item.Value == PackageRole.ControlProgramming);
        viewModel.SearchText = "update";
        await viewModel.SearchCompletion;
        Assert.HasCount(1, viewModel.VisiblePackages);
        Assert.AreEqual("Fixture.Update", viewModel.VisiblePackages[0].Id);
        viewModel.FieldProfile = false;
        Assert.IsEmpty(viewModel.VisiblePackages);
    }

    [TestMethod]
    public async Task QuickViewsSelectOnlyEligibleManagedActions()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()));
        await viewModel.RefreshAsync();
        viewModel.QuickViewCommand.Execute("Missing");
        Assert.AreEqual(QuickView.Missing, viewModel.QuickView);
        Assert.AreEqual(1, viewModel.InstallCount);
        Assert.AreEqual("Fixture.Missing", viewModel.Packages.Single(item => item.Selected).Id);
        viewModel.QuickViewCommand.Execute("Updates");
        Assert.AreEqual(1, viewModel.UpdateCount);
        Assert.AreEqual("Fixture.Update", viewModel.Packages.Single(item => item.Selected).Id);
        Assert.IsFalse(viewModel.Packages.Single(item => item.Id == "Fixture.Awareness").Selected);
    }

    [TestMethod]
    public async Task SortingIsStableAndDoesNotChangeSelection()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()));
        await viewModel.RefreshAsync();
        var selected = viewModel.Packages.Single(item => item.Id == "Fixture.Missing");
        selected.Selected = true;
        viewModel.SetSort("VendorSortKey", ListSortDirection.Descending);
        Assert.AreEqual("Vendor C", viewModel.VisiblePackages[0].Vendor);
        Assert.IsTrue(selected.Selected);
        viewModel.SetSort("ApplicationSortKey", ListSortDirection.Ascending);
        CollectionAssert.AreEqual(viewModel.VisiblePackages.Select(item => item.Name).Order(StringComparer.Ordinal).ToArray(), viewModel.VisiblePackages.Select(item => item.Name).ToArray());
    }

    [TestMethod]
    public async Task CheckboxSelectionOwnsCountsButtonsAndDeselection()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()));
        await viewModel.RefreshAsync();
        var install = viewModel.Packages.Single(item => item.Id == "Fixture.Missing");
        var update = viewModel.Packages.Single(item => item.Id == "Fixture.Update");
        Assert.AreEqual("Priority 1", update.Priority);
        Assert.AreEqual("Driver change", update.RiskLabel);
        install.Selected = true;
        update.Selected = true;
        Assert.AreEqual("2 selected · 1 to install · 1 to update", viewModel.SelectionSummary);
        Assert.AreEqual("Install selected (1)", viewModel.InstallButtonText);
        Assert.AreEqual("Update selected (1)", viewModel.UpdateButtonText);
        Assert.IsTrue(viewModel.CanInstall);
        Assert.IsTrue(viewModel.CanUpdate, "A driver change is confirmed when the update starts, not by ticking something first.");
        Assert.IsTrue(viewModel.SystemImpactSelected);
        Assert.AreEqual("1 selected app makes system-level changes. You'll be asked to confirm when you start.", viewModel.SystemImpactNote);
        update.Selected = false;
        Assert.AreEqual(0, viewModel.UpdateCount);
        Assert.IsFalse(viewModel.CanUpdate);
        Assert.IsFalse(viewModel.SystemImpactSelected);
        Assert.AreEqual(string.Empty, viewModel.SystemImpactNote);
    }

    [TestMethod]
    public async Task APreviewBuildRefusesARiskBearingUpdateWithoutAskingToConfirmIt()
    {
        var confirmation = new SystemImpactConfirmationTests.RecordingConfirmation(answer: true);
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()), actionConfirmation: confirmation);
        await viewModel.RefreshAsync();
        var update = viewModel.Packages.Single(item => item.Id == "Fixture.Update");
        var commandChanges = 0;
        viewModel.UpdateCommand.CanExecuteChanged += (_, _) => commandChanges++;
        update.Selected = true;

        Assert.IsTrue(viewModel.UpdateCommand.CanExecute(null));
        Assert.IsGreaterThan(0, commandChanges);
        Assert.IsFalse(viewModel.SystemImpactNoteVisible, "Only the packaged app can run an update, so there is nothing to confirm here.");

        viewModel.UpdateCommand.Execute(null);
        for (var attempt = 0; attempt < 20 && viewModel.MutationRefusalCount == 0; attempt++) await Task.Delay(10);
        Assert.AreEqual(1, viewModel.MutationRefusalCount);
        Assert.IsEmpty(confirmation.Prompts);
    }

    [TestMethod]
    public async Task CompiledApplicationMenuCommandsInvokeTypedWorkflowsAndDialogs()
    {
        var menu = new RecordingApplicationMenuWorkflow();
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()), applicationMenuWorkflow: menu);
        var safety = 0;
        var about = 0;
        viewModel.SafetySecurityRequested += () => safety++;
        viewModel.AboutRequested += () => about++;
        await viewModel.RefreshAsync();

        Assert.IsTrue(viewModel.ExportPlanCommand.CanExecute(null));
        Assert.IsTrue(viewModel.OpenLogsCommand.CanExecute(null));
        viewModel.ExportPlanCommand.Execute(null);
        viewModel.OpenLogsCommand.Execute(null);
        viewModel.SafetySecurityCommand.Execute(null);
        viewModel.AboutCommand.Execute(null);

        Assert.AreEqual(1, menu.ExportCalls);
        Assert.AreEqual(1, menu.OpenLogsCalls);
        Assert.AreEqual(1, safety);
        Assert.AreEqual(1, about);
        StringAssert.Contains(viewModel.ActivityText, "Exported app status");
        StringAssert.Contains(viewModel.ActivityText, "Opened the log folder");
    }

    [TestMethod]
    public void PlanExportFormatterProducesSchemaThreeSanitizedTypedReport()
    {
        var plan = CreatePlan();
        var compromised = plan.Packages[0] with { StatusDetail = "password=cleartext" };
        plan = plan with { Packages = [compromised, .. plan.Packages.Skip(1)] };

        var json = PlanExportFormatter.Format(plan, new DateTimeOffset(2026, 9, 1, 12, 0, 0, TimeSpan.Zero));
        using var document = JsonDocument.Parse(json);

        Assert.AreEqual(3, document.RootElement.GetProperty("SchemaVersion").GetInt32());
        Assert.AreEqual("Fixture.Current", document.RootElement.GetProperty("Packages")[0].GetProperty("Id").GetString());
        Assert.AreEqual("password=[REDACTED]", document.RootElement.GetProperty("Packages")[0].GetProperty("StatusDetail").GetString());
        Assert.DoesNotContain("cleartext", json, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task RefreshRetainsOnlyStillEligibleSelections()
    {
        var first = CreatePlan();
        var second = CreatePlan(updateStatus: PackageStatus.Current);
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(first, second));
        await viewModel.RefreshAsync();
        viewModel.Packages.Single(item => item.Id == "Fixture.Missing").Selected = true;
        viewModel.Packages.Single(item => item.Id == "Fixture.Update").Selected = true;
        await viewModel.RefreshAsync();
        Assert.IsTrue(viewModel.Packages.Single(item => item.Id == "Fixture.Missing").Selected);
        Assert.IsFalse(viewModel.Packages.Single(item => item.Id == "Fixture.Update").Selected);
        Assert.AreEqual(1, viewModel.SelectedCount);
    }

    [TestMethod]
    public async Task BusyStateDisablesSelectionAndRefreshCompletes()
    {
        var completion = new TaskCompletionSource<WorkstationPlan>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var viewModel = new MainWindowViewModel(new DelegateCoordinator((_, _) => completion.Task));
        var refresh = viewModel.RefreshAsync();
        Assert.IsTrue(viewModel.IsBusy);
        Assert.IsFalse(viewModel.RefreshCommand.CanExecute(null));
        completion.SetResult(CreatePlan());
        await refresh;
        Assert.IsFalse(viewModel.IsBusy);
    }

    [TestMethod]
    public async Task StaleRefreshCannotOverwriteNewerPlan()
    {
        var first = new TaskCompletionSource<WorkstationPlan>(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new TaskCompletionSource<WorkstationPlan>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        using var viewModel = new MainWindowViewModel(new DelegateCoordinator((_, _) => ++calls == 1 ? first.Task : second.Task));
        var oldRefresh = viewModel.RefreshAsync();
        var newRefresh = viewModel.RefreshAsync();
        second.SetResult(CreatePlan());
        await newRefresh;
        first.SetResult(CreatePlan(updateStatus: PackageStatus.Current));
        await oldRefresh;
        Assert.AreEqual(PackageStatus.UpdateAvailable, viewModel.Packages.Single(item => item.Id == "Fixture.Update").Status);
    }

    [TestMethod]
    public async Task RebootWarningBlocksRiskBearingButtonButNotLowRiskButton()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan(rebootPending: true)));
        await viewModel.RefreshAsync();
        viewModel.Packages.Single(item => item.Id == "Fixture.Missing").Selected = true;
        viewModel.Packages.Single(item => item.Id == "Fixture.Update").Selected = true;
        Assert.IsTrue(viewModel.WarningVisible);
        Assert.IsTrue(viewModel.CanInstall);
        Assert.IsFalse(viewModel.CanUpdate);
        Assert.AreEqual("1 selected app makes system-level changes, so it waits until this PC restarts.", viewModel.SystemImpactNote);
    }

    [TestMethod]
    public async Task ProviderFailureIsPresentedWithoutReplacingExistingPlan()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan(), new InvalidOperationException("provider failed\u001b[31m")));
        await viewModel.RefreshAsync();
        await viewModel.RefreshAsync();
        Assert.HasCount(6, viewModel.Packages);
        StringAssert.Contains(viewModel.StatusText, "Refresh failed");
        Assert.DoesNotContain('\u001b', viewModel.ActivityText);
    }

    [TestMethod]
    public async Task InventoryWarningAndAwarenessRemainNeutralAndNonActionable()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan(inventoryWarning: true)));
        await viewModel.RefreshAsync();
        var inventory = viewModel.Packages.Single(item => item.Id == "Fixture.Inventory");
        var awareness = viewModel.Packages.Single(item => item.Id == "Fixture.Awareness");
        Assert.AreEqual(PackageStatus.InventoryIncomplete, inventory.Status);
        Assert.IsFalse(inventory.SelectionEnabled);
        Assert.AreEqual(PackageStatus.Awareness, awareness.Status);
        Assert.IsFalse(awareness.SelectionEnabled);
        Assert.IsTrue(viewModel.WarningVisible);
    }

    [TestMethod]
    public async Task WinGetUpdateFailureExplainsCauseImpactAndDiagnosticsPath()
    {
        var original = CreatePlan();
        var states = original.Packages.Select(item => item.Package.Provider == ProviderKind.WinGet && item.Installed
            ? item with
            {
                Status = PackageStatus.CheckUnavailable,
                StatusDetail = "Installed version detected, but update availability could not be verified.",
                ReasonCode = "WingetUpdateCheckUnavailable",
                Action = PackageAction.None,
                InventoryQuality = InventoryQuality.Unavailable
            }
            : item).ToArray();
        var providers = original.Providers with
        {
            WinGetUpdateQuality = ProviderQuality.Malformed,
            Warnings = ["WinGet update check: WinGet update output contains a malformed package row."],
            WinGetUpdateFailure = ProviderFailureKind.MalformedOutput,
            WinGetUpdateDetail = "WinGet update output contains a malformed package row."
        };
        var plan = original with { Packages = states, Summary = Summarize(states), Providers = providers };
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(plan));
        DiagnosticsViewModel? requested = null;
        viewModel.DiagnosticsRequested += value => requested = value;

        await viewModel.RefreshAsync();

        Assert.IsTrue(viewModel.WarningVisible);
        Assert.AreEqual("CHECK FAILED", viewModel.WarningSeverityText);
        Assert.AreEqual("Couldn't check for updates", viewModel.WarningTitle);
        StringAssert.Contains(viewModel.WarningText, "update availability is unknown");
        StringAssert.Contains(viewModel.WarningDetailText, "malformed package row");
        StringAssert.Contains(viewModel.ActivityText, "Couldn't check for updates");
        StringAssert.Contains(viewModel.Diagnostics!.Text, "Request: (none)");
        viewModel.DiagnosticsCommand.Execute(null);
        Assert.AreSame(viewModel.Diagnostics, requested);
    }

    [TestMethod]
    public async Task PartialInstalledInventoryExplainsScopeAndPreservesConfirmedActions()
    {
        var original = CreatePlan();
        var actionable = original.Packages.First(item => item.CanSelect);
        var uncertain = original.Packages.First(item => item.Package.Provider == ProviderKind.WinGet && item.Package.Id != actionable.Package.Id);
        var states = original.Packages.Select(item => item == uncertain ? item with
        {
            Installed = false,
            Status = PackageStatus.InventoryIncomplete,
            Action = PackageAction.None,
            StatusDetail = "This display name could not be correlated.",
            ReasonCode = "WingetInstalledStateUncertain",
            InventoryQuality = InventoryQuality.Partial
        } : item).ToArray();
        var providers = original.Providers with { WinGetInventoryQuality = ProviderQuality.Partial, WinGetInventoryDetail = "One installed check is incomplete." };
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(original with { Packages = states, Summary = Summarize(states), Providers = providers }));
        await viewModel.RefreshAsync();

        Assert.AreEqual("Some managed apps need an installed check", viewModel.WarningTitle);
        Assert.Contains("actions stay available for confirmed apps", viewModel.WarningText);
        Assert.Contains("This display name could not be correlated.", viewModel.Diagnostics!.Text);
        Assert.Contains(actionable.Package.Id, viewModel.Packages.Where(item => item.State.CanSelect).Select(item => item.State.Package.Id));
        Assert.DoesNotContain(uncertain.Package.Id, viewModel.Packages.Where(item => item.State.CanSelect).Select(item => item.State.Package.Id));
    }

    [TestMethod]
    public async Task PendingRestartDoesNotHideProviderFailureDetail()
    {
        var original = CreatePlan(rebootPending: true, inventoryWarning: true);
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(original));

        await viewModel.RefreshAsync();

        Assert.AreEqual("Several checks need attention", viewModel.WarningTitle);
        StringAssert.Contains(viewModel.WarningDetailText, "Pending restart");
        StringAssert.Contains(viewModel.WarningDetailText, "External application inventory");
    }

    [TestMethod]
    public async Task CompiledActionButtonsRefuseMutation()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()));
        await viewModel.RefreshAsync();
        viewModel.Packages.Single(item => item.Id == "Fixture.Missing").Selected = true;
        viewModel.InstallCommand.Execute(null);
        Assert.AreEqual(1, viewModel.MutationRefusalCount);
        StringAssert.Contains(viewModel.ActivityText, "Preview only");
        Assert.AreEqual(1, viewModel.InstallCount);
    }

    [TestMethod]
    public async Task GetPackageCommandUsesVendorDeliveryWorkflowInsteadOfDetailsCommand()
    {
        var catalog = new RepositoryCatalogLoader().Load(FindRepositoryRoot());
        var package = catalog.GetRequired("Crestron.Toolbox");
        var state = State(package, PackageStatus.ManualUpdate, PackageAction.Manual, true, "3.124.0", "3.125.0");
        var summary = Summarize([state]);
        var providers = new ProviderRefreshSummary(ProviderQuality.Complete, ProviderQuality.Complete, ProviderQuality.Complete, ProviderQuality.Complete, []);
        var release = new ExternalReleaseEvidence(package.Id, "3.125.0", "3.125.0", true, true,
            "https://www.crestron.com/liveupdate/MasterInstallerSFTP.xml", string.Empty, "validated",
            [new("137", "Crestron Toolbox", "3.125.0", "/software/Toolbox/3.125.0/setup.exe", "setup.exe", 1_048_576, false)]);
        var plan = new WorkstationPlan([state], summary, RebootState.Clear, providers,
            new Dictionary<string, ExternalReleaseEvidence>(StringComparer.OrdinalIgnoreCase) { [package.Id] = release });
        var delivery = new RecordingPackageDeliveryWorkflow();
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(plan), packageDeliveryWorkflow: delivery);
        await viewModel.RefreshAsync();
        viewModel.SelectedRow = viewModel.VisiblePackages.Single();

        Assert.IsTrue(viewModel.GetPackageCommand.CanExecute(null));
        Assert.AreEqual("Download package", viewModel.GetPackageButtonText);
        viewModel.GetPackageCommand.Execute(null);
        for (var attempt = 0; attempt < 20 && delivery.Calls == 0; attempt++) await Task.Delay(10);

        Assert.AreEqual(1, delivery.Calls);
        Assert.AreEqual(package.Id, delivery.PackageId);
        Assert.IsNull(viewModel.SelectedDetail);
        StringAssert.Contains(viewModel.ActivityText, "Vendor workflow invoked");
    }

    [TestMethod]
    public async Task FindAppsDeviceMatchOpensApprovedCp4nSoftwareWithoutSelectionAuthority()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries());
        await viewModel.RefreshAsync();

        viewModel.SearchText = "CP4N";
        await viewModel.SearchCompletion;

        var match = viewModel.CompatibilityMatches.Single(item => item.Kind == CompatibilitySearchResultKind.Device &&
            item.Title.Equals("CP4N", StringComparison.Ordinal));
        Assert.AreEqual("CP4N", match.Title);
        Assert.IsFalse(match.CanSelect);
        Assert.AreEqual(0, viewModel.SelectedCount);
        match.OpenCommand.Execute(null);
        await WaitForAsync(() => viewModel.SelectedCompatibilityDetail is not null);

        var detail = viewModel.SelectedCompatibilityDetail!;
        var software = detail.Groups.SelectMany(group => group.Fields).Select(field => field.Label).ToHashSet(StringComparer.OrdinalIgnoreCase);
        CollectionAssert.IsSubsetOf(new[] { "Crestron SIMPL Windows", "Crestron Database", "Crestron Device Database", "Crestron Toolbox" }, software.ToArray());
        Assert.IsTrue(detail.Groups.Any(group => group.Name == "Programming"));
        Assert.IsTrue(detail.Groups.Any(group => group.Name == "Diagnostics"));
        Assert.IsTrue(detail.Groups.Any(group => group.Name == "Firmware"));
        Assert.AreEqual(0, viewModel.SelectedCount);
    }

    [TestMethod]
    [DataRow("CP4N")]
    [DataRow("DM-NVX")]
    [DataRow("Q-SYS Core")]
    [DataRow("Nexia")]
    public async Task FindAppsRecognizesReferenceDeviceModelsAndAliases(string search)
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries());
        await viewModel.RefreshAsync();

        viewModel.SearchText = search;
        await viewModel.SearchCompletion;

        Assert.IsTrue(viewModel.CompatibilityMatches.Any(item => item.Kind == CompatibilitySearchResultKind.Device));
        Assert.IsTrue(viewModel.CompatibilityMatches.All(item => !item.CanSelect));
        Assert.AreEqual(0, viewModel.SelectedCount);
    }

    [TestMethod]
    public async Task DmNvxDeviceViewKeepsToolAndToolboxPurposesDistinct()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries());
        await viewModel.RefreshAsync();
        viewModel.SearchText = "DM-NVX";
        await viewModel.SearchCompletion;
        var match = viewModel.CompatibilityMatches.First(item => item.Kind == CompatibilitySearchResultKind.Device &&
            item.Title.Equals("Crestron DM NVX Endpoints", StringComparison.Ordinal));
        match.OpenCommand.Execute(null);
        await WaitForAsync(() => viewModel.SelectedCompatibilityDetail is not null);

        var detail = viewModel.SelectedCompatibilityDetail!;
        Assert.IsTrue(detail.Groups.Single(group => group.Name == "Configuration").Fields.Any(field => field.Label == "Crestron DM NVX Tool"));
        Assert.IsTrue(detail.Groups.Single(group => group.Name == "Discovery").Fields.Any(field => field.Label == "Crestron Toolbox"));
        Assert.IsFalse(detail.Groups.Single(group => group.Name == "Discovery").Fields.Any(field => field.Label == "Crestron DM NVX Tool"));
    }

    [TestMethod]
    public async Task AliasDeviceViewPreservesTheMatchedRelationshipScopeInsteadOfUsingDisplayText()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries());
        await viewModel.RefreshAsync();
        viewModel.SearchText = "PTZApp2";
        await viewModel.SearchCompletion;

        var match = viewModel.CompatibilityMatches.Single(item => item.Kind == CompatibilitySearchResultKind.Device);
        Assert.AreEqual("PTZApp2", match.Title);
        match.OpenCommand.Execute(null);
        await WaitForAsync(() => viewModel.SelectedCompatibilityDetail is not null);

        var software = viewModel.SelectedCompatibilityDetail!.Groups.SelectMany(group => group.Fields)
            .Select(field => field.Label).ToArray();
        CollectionAssert.Contains(software, "AVer PTZApp 2");
        CollectionAssert.DoesNotContain(software, "AVer Room Management");
    }

    [TestMethod]
    public async Task CameraAndConferencingDeviceResultsRemainReadOnlyAndShowVerifiedOrUnresolvedCoverage()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries());
        await viewModel.RefreshAsync();

        viewModel.SearchText = "CAM520 Pro2";
        await viewModel.SearchCompletion;
        var aver = viewModel.CompatibilityMatches.Single(item => item.Kind == CompatibilitySearchResultKind.Device && item.Title == "CAM520 Pro2");
        Assert.IsFalse(aver.CanSelect);
        aver.OpenCommand.Execute(null);
        await WaitForAsync(() => viewModel.SelectedCompatibilityDetail is not null);
        Assert.IsTrue(viewModel.SelectedCompatibilityDetail!.RelatedSoftware.Any(item => item.ProductName == "AVer Room Management"));

        viewModel.SearchText = "Poly Studio X52";
        await viewModel.SearchCompletion;
        var poly = viewModel.CompatibilityMatches.Single(item => item.Kind == CompatibilitySearchResultKind.Device && item.Title == "Poly Studio X52");
        StringAssert.Contains(poly.Subtitle, "not yet verified");
        Assert.IsFalse(poly.CanSelect);
        poly.OpenCommand.Execute(null);
        await WaitForAsync(() => viewModel.SelectedCompatibilityDetail is not null && viewModel.SelectedCompatibilityDetail.RelatedSoftware.Count == 0);
        var coverage = viewModel.SelectedCompatibilityDetail!.Groups.Single(group => group.Name == "Software for this device").Fields.Single();
        StringAssert.Contains(coverage.Value, "haven't verified which software applies");
        Assert.AreEqual(0, viewModel.SelectedCount);
    }

    [TestMethod]
    public async Task CameraAndConferencingBatchBResultsKeepDesktopAndCloudOnlyWorkflowsSeparate()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries());
        await viewModel.RefreshAsync();

        viewModel.SearchText = "Move 4K 20X";
        await viewModel.SearchCompletion;
        var ptzOptics = viewModel.CompatibilityMatches.Single(item => item.Kind == CompatibilitySearchResultKind.Device && item.Title == "Move 4K 20X");
        Assert.IsFalse(ptzOptics.CanSelect);
        ptzOptics.OpenCommand.Execute(null);
        await WaitForAsync(() => viewModel.SelectedCompatibilityDetail is not null);
        Assert.IsTrue(viewModel.SelectedCompatibilityDetail!.RelatedSoftware.Any(item => item.ProductName == "PTZOptics Camera Management Platform"));

        viewModel.SearchText = "Neat Board 50";
        await viewModel.SearchCompletion;
        var neat = viewModel.CompatibilityMatches.Single(item => item.Kind == CompatibilitySearchResultKind.Device && item.Title == "Neat Board 50");
        StringAssert.Contains(neat.Subtitle, "not yet verified");
        Assert.IsFalse(neat.CanSelect);
        neat.OpenCommand.Execute(null);
        await WaitForAsync(() => viewModel.SelectedCompatibilityDetail is not null && viewModel.SelectedCompatibilityDetail.RelatedSoftware.Count == 0);
        var coverage = viewModel.SelectedCompatibilityDetail!.Groups.Single(group => group.Name == "Software for this device").Fields.Single();
        StringAssert.Contains(coverage.Value, "doesn't mean no software is needed");
        Assert.AreEqual(0, viewModel.SelectedCount);
    }

    [TestMethod]
    public async Task DeviceSearchShowsEveryCompatibilityMatchAndExplainsUnresolvedModels()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries());
        await viewModel.RefreshAsync();

        viewModel.SearchText = "DSP";
        await viewModel.SearchCompletion;
        var expected = CreateCompatibilityQueries().SearchDevices("DSP").Count + CreateCompatibilityQueries().SearchProducts("DSP").Count;
        Assert.HasCount(Math.Min(expected, MainWindowViewModel.LiveCompatibilityResultLimit), viewModel.CompatibilityMatches);
        if (expected > MainWindowViewModel.LiveCompatibilityResultLimit)
            StringAssert.Contains(viewModel.CompatibilityMatchSummary, $"of {expected}");
        Assert.IsFalse(viewModel.CompatibilitySearchOutcomeVisible);

        viewModel.SearchText = "RMC4";
        await viewModel.SearchCompletion;
        var rmc4 = viewModel.CompatibilityMatches.First(item => item.Kind == CompatibilitySearchResultKind.Device);
        Assert.AreEqual("RMC4", rmc4.Title);
        StringAssert.Contains(rmc4.Subtitle, "Exact model");
        Assert.IsFalse(rmc4.CanSelect);
        Assert.IsFalse(viewModel.CompatibilitySearchOutcomeVisible);
        Assert.AreEqual(0, viewModel.SelectedCount);
    }

    [TestMethod]
    public async Task DisplayProjectorDeviceLookupRendersExactModelSoftwareAsReadOnlyCompatibility()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries());
        await viewModel.RefreshAsync();

        viewModel.SearchText = "UDX4K22";
        await viewModel.SearchCompletion;
        var device = viewModel.CompatibilityMatches.Single(item => item.Kind == CompatibilitySearchResultKind.Device && item.Title == "UDX-4K22");
        StringAssert.Contains(device.Subtitle, "Exact model");
        Assert.IsFalse(device.CanSelect);
        device.OpenCommand.Execute(null);
        await WaitForAsync(() => viewModel.SelectedCompatibilityDetail is not null);

        var detail = viewModel.SelectedCompatibilityDetail!;
        Assert.IsTrue(detail.RelatedSoftware.Any(item => item.ProductName == "Barco Projector Toolset"));
        Assert.AreEqual(0, viewModel.SelectedCount);
    }

    [TestMethod]
    public async Task HardwareIdentityResultsShowVerifiedAndUnresolvedCoverageWithoutInferringSoftware()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries());
        await viewModel.RefreshAsync();

        viewModel.SearchText = "CP 4N";
        await viewModel.SearchCompletion;
        var verified = viewModel.CompatibilityMatches.Single(item => item.Kind == CompatibilitySearchResultKind.Device);
        Assert.AreEqual("CP4N", verified.Title);
        StringAssert.Contains(verified.Subtitle, "Exact model");
        verified.OpenCommand.Execute(null);
        await WaitForAsync(() => viewModel.SelectedCompatibilityDetail is not null);
        var verifiedDetail = viewModel.SelectedCompatibilityDetail!;
        var identity = verifiedDetail.Groups.Single(group => group.Name == "Hardware identity").Fields;
        CollectionAssert.Contains(identity.Select(field => field.Label).ToArray(), "Manufacturer");
        CollectionAssert.Contains(identity.Select(field => field.Label).ToArray(), "Coverage");
        Assert.IsTrue(verifiedDetail.RelatedSoftware.Any(item => item.ProductName == "Crestron SIMPL Windows"));

        viewModel.SearchText = "RLNK-910R";
        await viewModel.SearchCompletion;
        var unresolved = viewModel.CompatibilityMatches.Single(item => item.Kind == CompatibilitySearchResultKind.Device);
        Assert.AreEqual("RLNK-910R-IEC-NS", unresolved.Title);
        StringAssert.Contains(unresolved.Subtitle, "not yet verified");
        Assert.IsFalse(unresolved.CanSelect);
        unresolved.OpenCommand.Execute(null);
        await WaitForAsync(() => viewModel.SelectedCompatibilityDetail is not null && viewModel.SelectedCompatibilityDetail != verifiedDetail);
        var unresolvedDetail = viewModel.SelectedCompatibilityDetail!;
        Assert.HasCount(0, unresolvedDetail.RelatedSoftware);
        var coverage = unresolvedDetail.Groups.Single(group => group.Name == "Software for this device").Fields.Single();
        StringAssert.Contains(coverage.Value, "haven't verified which software applies");
        StringAssert.Contains(coverage.Value, "doesn't mean no software is needed");
    }

    [TestMethod]
    public async Task FinalDeviceLookupPresentationUsesReadableCategoryLabelsAndExplicitUnresolvedLanguage()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries());
        await viewModel.RefreshAsync();

        viewModel.SearchText = "Core 110f";
        await viewModel.SearchCompletion;
        var dsp = viewModel.CompatibilityMatches.Single(item => item.Kind == CompatibilitySearchResultKind.Device && item.Title == "Core 110f");
        StringAssert.Contains(dsp.Subtitle, "Audio DSP");
        Assert.DoesNotContain("Audio Dsp", dsp.Subtitle, StringComparison.Ordinal);

        viewModel.SearchText = "DM NVX 363";
        await viewModel.SearchCompletion;
        var avoip = viewModel.CompatibilityMatches.Single(item => item.Kind == CompatibilitySearchResultKind.Device && item.Title == "DM-NVX-363");
        StringAssert.Contains(avoip.Subtitle, "AV-over-IP");

        viewModel.SearchText = "QM65C";
        await viewModel.SearchCompletion;
        var unresolved = viewModel.CompatibilityMatches.Single(item => item.Kind == CompatibilitySearchResultKind.Device && item.Title == "QM65C");
        StringAssert.Contains(unresolved.Subtitle, "not yet verified");
        StringAssert.Contains(unresolved.MatchDetail, "doesn't mean no software is needed");
        Assert.IsFalse(unresolved.CanSelect);
        unresolved.OpenCommand.Execute(null);
        await WaitForAsync(() => viewModel.SelectedCompatibilityDetail?.Name == "QM65C");
        Assert.HasCount(0, viewModel.SelectedCompatibilityDetail!.RelatedSoftware);
        Assert.IsTrue(viewModel.SelectedCompatibilityDetail.Groups.SelectMany(group => group.Fields)
            .Any(field => field.Value.Contains("doesn't mean no software is needed", StringComparison.OrdinalIgnoreCase)));
    }

    [TestMethod]
    public async Task ShortModelAndControlInterfaceDeviceResultsRetainExactIdentityAndReadOnlyScopes()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries());
        await viewModel.RefreshAsync();

        viewModel.SearchText = "110F";
        await viewModel.SearchCompletion;
        var core = viewModel.CompatibilityMatches.First(item => item.Kind == CompatibilitySearchResultKind.Device);
        Assert.AreEqual("Core 110f", core.Title);
        StringAssert.Contains(core.Subtitle, "Q-SYS");
        StringAssert.Contains(core.Subtitle, "Exact model");
        Assert.IsFalse(core.CanSelect);
        core.OpenCommand.Execute(null);
        await WaitForAsync(() => viewModel.SelectedCompatibilityDetail is not null);
        Assert.IsTrue(viewModel.SelectedCompatibilityDetail!.RelatedSoftware.Any(item => item.ProductName == "Q-SYS Designer Software"));
        Assert.IsTrue(viewModel.SelectedCompatibilityDetail.Groups.SelectMany(group => group.Fields)
            .Any(field => field.Value.Contains("2 GB", StringComparison.OrdinalIgnoreCase)));

        viewModel.SearchText = "NBP1200C";
        await viewModel.SearchCompletion;
        var panel = viewModel.CompatibilityMatches.Single(item => item.Kind == CompatibilitySearchResultKind.Device && item.Title == "NBP 1200C");
        StringAssert.Contains(panel.Subtitle, "Control Panel");
        Assert.IsFalse(panel.CanSelect);
        panel.OpenCommand.Execute(null);
        await WaitForAsync(() => viewModel.SelectedCompatibilityDetail is not null &&
            viewModel.SelectedCompatibilityDetail.RelatedSoftware.Any(item => item.ProductName == "Extron Toolbelt"));
        Assert.IsTrue(viewModel.SelectedCompatibilityDetail!.RelatedSoftware.Any(item => item.ProductName == "Extron Global Configurator Plus"));
        Assert.IsTrue(viewModel.SelectedCompatibilityDetail.RelatedSoftware.Any(item => item.ProductName == "Extron Global Scripter"));
        Assert.AreEqual(0, viewModel.SelectedCount);
    }

    [TestMethod]
    public async Task SignalDistributionResultsRenderVerifiedAndUnresolvedHardwareWithoutSelectionAuthority()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries());
        await viewModel.RefreshAsync();

        viewModel.SearchText = "IN1808";
        await viewModel.SearchCompletion;
        var verified = viewModel.CompatibilityMatches.Single(item => item.Kind == CompatibilitySearchResultKind.Device && item.Title == "IN1808");
        StringAssert.Contains(verified.Subtitle, "Signal Distribution");
        Assert.IsFalse(verified.CanSelect);
        verified.OpenCommand.Execute(null);
        await WaitForAsync(() => viewModel.SelectedCompatibilityDetail is not null);
        Assert.IsTrue(viewModel.SelectedCompatibilityDetail!.RelatedSoftware.Any(item => item.ProductName == "Extron Product Configuration Software"));

        viewModel.SearchText = "KD PS42";
        await viewModel.SearchCompletion;
        var unresolved = viewModel.CompatibilityMatches.Single(item => item.Kind == CompatibilitySearchResultKind.Device && item.Title == "KD-PS42");
        StringAssert.Contains(unresolved.Subtitle, "not yet verified");
        Assert.IsFalse(unresolved.CanSelect);
        unresolved.OpenCommand.Execute(null);
        await WaitForAsync(() => viewModel.SelectedCompatibilityDetail is not null &&
            viewModel.SelectedCompatibilityDetail.Name == "KD-PS42");
        Assert.HasCount(0, viewModel.SelectedCompatibilityDetail!.RelatedSoftware);
        Assert.AreEqual(0, viewModel.SelectedCount);
    }

    [TestMethod]
    public async Task DeviceSoftwareSelectionNavigatesWithinCompatibilityDetails()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries());
        await viewModel.RefreshAsync();
        viewModel.SearchText = "CP4N";
        await viewModel.SearchCompletion;
        viewModel.CompatibilityMatches.Single(item => item.Kind == CompatibilitySearchResultKind.Device).OpenCommand.Execute(null);
        await WaitForAsync(() => viewModel.SelectedCompatibilityDetail is not null);
        var deviceDetail = viewModel.SelectedCompatibilityDetail!;
        CompatibilityDetailViewModel? navigated = null;
        deviceDetail.NavigationRequested += detail => navigated = detail;

        deviceDetail.RelatedSoftware.Single(item => item.ProductName == "Crestron SIMPL Windows").OpenCommand.Execute(null);
        await WaitForAsync(() => navigated is not null);

        Assert.AreEqual("Crestron.SIMPLWindows", navigated!.ContextId);
        Assert.IsTrue(navigated.Groups.Any(group => group.Name == "CP4N"));
    }

    [TestMethod]
    public async Task QsysProductDetailShowsOneProductFamiliesAndExplicitUnknownEvidence()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries());
        await viewModel.RefreshAsync();
        viewModel.SearchText = "Q-SYS Designer";
        await viewModel.SearchCompletion;

        Assert.HasCount(1, viewModel.CompatibilityMatches.Where(item => item.Kind == CompatibilitySearchResultKind.Software));
        viewModel.CompatibilityMatches.Single(item => item.Kind == CompatibilitySearchResultKind.Software).OpenCommand.Execute(null);
        await WaitForAsync(() => viewModel.SelectedCompatibilityDetail is not null);
        var detail = viewModel.SelectedCompatibilityDetail!;
        var families = detail.Groups.Single(group => group.Name == "Version branches").Fields;
        CollectionAssert.AreEqual(new[] { "Current — Current", "LTS — LTS", "Archived — Archived" }, families.Select(field => field.Label).ToArray());
        var installed = detail.Groups.Single(group => group.Name == "Versions found on this PC").Fields.Single();
        StringAssert.StartsWith(installed.Value, "We haven't verified");
        Assert.DoesNotContain("Not installed", installed.Value, StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public async Task SoftwareDetailShowsApplicableDevicesAndUsesReadOnlyEvidenceHandoff()
    {
        var handoff = new RecordingCompatibilityHandoff();
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()), handoffService: handoff,
            compatibilityService: CreateCompatibilityQueries());
        await viewModel.RefreshAsync();
        viewModel.SearchText = "Crestron Toolbox Software";
        await viewModel.SearchCompletion;
        viewModel.CompatibilityMatches.Single(item => item.Kind == CompatibilitySearchResultKind.Software).OpenCommand.Execute(null);
        await WaitForAsync(() => viewModel.SelectedCompatibilityDetail is not null);

        var detail = viewModel.SelectedCompatibilityDetail!;
        Assert.IsTrue(detail.Groups.Any(group => group.Name == "CP4N"));
        Assert.IsTrue(detail.Groups.Any(group => group.Name.Contains("DM NVX", StringComparison.OrdinalIgnoreCase)));
        var evidence = detail.Links.First(link => link.Label.Contains("documentation", StringComparison.OrdinalIgnoreCase));
        evidence.Command.Execute(null);

        Assert.IsNotNull(handoff.Intent);
        Assert.AreEqual(OfficialUriKind.Evidence, handoff.Intent.Kind);
        Assert.AreEqual(Uri.UriSchemeHttps, handoff.Intent.Uri.Scheme);
        Assert.IsFalse(viewModel.Packages.Any(item => item.Selected));
    }

    [TestMethod]
    public async Task CompatibilitySearchDoesNotChangeExistingPackageFiltering()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries());
        await viewModel.RefreshAsync();
        viewModel.SearchText = "update";
        await viewModel.SearchCompletion;
        Assert.AreEqual("Fixture.Update", viewModel.VisiblePackages.Single().Id);
        Assert.IsTrue(viewModel.CompatibilityMatches.Any(item => item.Title == "Green-GO Update Connection"));
    }

    [TestMethod]
    public async Task DeviceSearchListsDocumentedReferenceSoftwareInTheSoftwareTable()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries(), searchDebounce: TimeSpan.Zero);
        await viewModel.RefreshAsync();

        viewModel.SearchText = "DD-BTN44";
        await viewModel.SearchCompletion;

        Assert.AreEqual("DD-BTN44", viewModel.CompatibilityMatches.Single(item => item.Kind == CompatibilitySearchResultKind.Device).Title);
        Assert.IsEmpty(viewModel.VisiblePackages);
        var reference = (ReferenceSoftwareRowViewModel)viewModel.SoftwareRows.Single();
        Assert.AreEqual("RDL.Console", reference.ProductId.Value);
        Assert.AreEqual("RDL Console", reference.Name);
        Assert.AreEqual("Radio Design Labs", reference.Vendor);
        CollectionAssert.AreEqual(new[] { DeviceSoftwarePurpose.Configuration }, reference.Purposes.ToArray());
        Assert.AreEqual("Configuration software for DD-BTN44.", reference.Note);
        Assert.AreEqual("Reference only", reference.StatusLabel);
        StringAssert.Contains(reference.StatusDetail, "doesn't install, update, or check");
        Assert.AreEqual(string.Empty, reference.VersionLabel);
        Assert.AreEqual(string.Empty, reference.AvailableLabel);
        Assert.AreEqual(string.Empty, reference.RiskLabel);
        Assert.AreEqual(string.Empty, reference.Priority);

        viewModel.SearchText = string.Empty;
        await viewModel.SearchCompletion;
        Assert.IsFalse(viewModel.SoftwareRows.OfType<ReferenceSoftwareRowViewModel>().Any());
        Assert.HasCount(viewModel.Packages.Count, viewModel.SoftwareRows);
    }

    [TestMethod]
    public async Task DdRn31SearchListsRdlConsoleWithoutChangingSelectedActions()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries(), searchDebounce: TimeSpan.Zero);
        await viewModel.RefreshAsync();
        var missing = viewModel.Packages.Single(item => item.Id == "Fixture.Missing");
        missing.Selected = true;

        viewModel.SearchText = "DD-RN31";
        await viewModel.SearchCompletion;

        Assert.AreEqual("DD-RN31", viewModel.CompatibilityMatches.Single(item => item.Kind == CompatibilitySearchResultKind.Device).Title);
        var reference = (ReferenceSoftwareRowViewModel)viewModel.SoftwareRows.Single();
        Assert.AreEqual("RDL.Console", reference.ProductId.Value);
        CollectionAssert.AreEqual(new[] { DeviceSoftwarePurpose.Configuration }, reference.Purposes.ToArray());
        Assert.AreEqual("Configuration software for DD-RN31.", reference.Note);
        Assert.AreEqual("Reference only", reference.StatusLabel);
        Assert.IsFalse(reference.SelectionEnabled);
        Assert.IsTrue(missing.Selected);
        Assert.AreEqual(1, viewModel.SelectedCount);
        Assert.AreEqual(1, viewModel.InstallCount);
        Assert.AreEqual(0, viewModel.UpdateCount);
    }

    [TestMethod]
    public async Task DdRn31DetailLeadsToTheRdlConsolePageAndBackToEveryCoveredModel()
    {
        var handoff = new RecordingCompatibilityHandoff();
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()), handoffService: handoff,
            compatibilityService: CreateCompatibilityQueries(), searchDebounce: TimeSpan.Zero);
        await viewModel.RefreshAsync();
        viewModel.SearchText = "DDRN31";
        await viewModel.SearchCompletion;
        viewModel.CompatibilityMatches.Single(item => item.Kind == CompatibilitySearchResultKind.Device).OpenCommand.Execute(null);
        await WaitForAsync(() => viewModel.SelectedCompatibilityDetail is not null);
        var device = viewModel.SelectedCompatibilityDetail!;
        CompatibilityDetailViewModel? console = null;
        device.NavigationRequested += detail => console = detail;

        Assert.AreEqual("DD-RN31", device.Name);
        var related = device.RelatedSoftware.Single();
        Assert.AreEqual("RDL Console", related.ProductName);
        Assert.AreEqual("Configuration", related.Purpose);
        related.OpenCommand.Execute(null);
        await WaitForAsync(() => console is not null);

        Assert.AreEqual("RDL.Console", console!.ContextId);
        var official = console.Links.Single(link => link.Label == "Official product page");
        Assert.AreEqual("https://rdlnet.com/console-software/", official.Description);
        official.Command.Execute(null);
        Assert.AreEqual(OfficialUriKind.Product, handoff.Intent!.Kind);
        Assert.AreEqual("https://rdlnet.com/console-software/", handoff.Intent.Uri.AbsoluteUri);
        Assert.AreEqual("DD-RN31, DDB-RN31, DDS-RN31",
            console.Groups.Single(group => group.Name == "DD-RN31").Fields.Single(field => field.Label == "Models").Value);
        Assert.IsFalse(viewModel.Packages.Any(item => item.Selected));
    }

    [TestMethod]
    public async Task SoftwareProductSearchListsReferenceOnlyProductInTheSoftwareTable()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries(), searchDebounce: TimeSpan.Zero);
        await viewModel.RefreshAsync();

        viewModel.SearchText = "RDL Console";
        await viewModel.SearchCompletion;

        Assert.AreEqual("RDL Console", viewModel.CompatibilityMatches.Single(item => item.Kind == CompatibilitySearchResultKind.Software).Title);
        var reference = (ReferenceSoftwareRowViewModel)viewModel.SoftwareRows.Single();
        Assert.AreEqual("RDL.Console", reference.ProductId.Value);
        Assert.IsEmpty(reference.Purposes);
        Assert.AreEqual("Listed in the device reference catalog.", reference.Note);
        Assert.AreEqual("Reference only", reference.StatusLabel);
        Assert.IsFalse(reference.SelectionEnabled);
    }

    [TestMethod]
    public async Task ReferenceOnlySoftwareRowsHaveNoInstallUpdateOrSelectionAuthority()
    {
        using var viewModel = new MainWindowViewModel(new QueueCoordinator(CreatePlan()),
            compatibilityService: CreateCompatibilityQueries(), searchDebounce: TimeSpan.Zero);
        await viewModel.RefreshAsync();
        viewModel.SearchText = "DD-BTN44";
        await viewModel.SearchCompletion;
        var reference = viewModel.SoftwareRows.OfType<ReferenceSoftwareRowViewModel>().Single();

        reference.Selected = true;
        Assert.IsFalse(reference.Selected);
        Assert.IsFalse(reference.SelectionEnabled);
        Assert.IsFalse(reference.CanSelect);
        StringAssert.Contains(reference.SelectionHint, "can't install or update");
        Assert.AreEqual(0, viewModel.SelectedCount);
        Assert.IsFalse(viewModel.CanInstall);
        Assert.IsFalse(viewModel.CanUpdate);
        Assert.IsFalse(viewModel.Packages.Any(item => item.Selected));

        viewModel.SelectedTableRow = reference;
        Assert.IsNull(viewModel.SelectedRow);
        Assert.IsFalse(viewModel.GetPackageCommand.CanExecute(null));
        Assert.IsTrue(viewModel.DetailsCommand.CanExecute(null));
        viewModel.DetailsCommand.Execute(null);
        await WaitForAsync(() => viewModel.SelectedCompatibilityDetail is not null);
        Assert.AreEqual("RDL.Console", viewModel.SelectedCompatibilityDetail!.ContextId);
        Assert.IsNull(viewModel.SelectedDetail);

        // Quick views describe install state that reference-only software doesn't have, so they don't list it.
        viewModel.QuickViewCommand.Execute("Missing");
        await viewModel.SearchCompletion;
        Assert.IsFalse(viewModel.SoftwareRows.OfType<ReferenceSoftwareRowViewModel>().Any());
        Assert.IsNull(viewModel.SelectedTableRow);
        Assert.AreEqual(0, viewModel.SelectedCount);
        viewModel.QuickViewCommand.Execute("All");
        await viewModel.SearchCompletion;
        Assert.HasCount(1, viewModel.SoftwareRows.OfType<ReferenceSoftwareRowViewModel>());
    }

    [TestMethod]
    public async Task DeviceSearchShowsDocumentedCatalogAppThroughItsOwnManagedRow()
    {
        var toolboxDefinition = new CatalogParser(new DateOnly(2026, 8, 28)).NormalizeManagedCatalog(
            [new("Standard", "Crestron Toolbox", "Crestron.Toolbox", "Crestron", "None", "diagnostics", null, null)],
            "NeverMatchThisFixture").Items.Single();
        using var viewModel = new MainWindowViewModel(
            new QueueCoordinator(CreatePlanWith(State(toolboxDefinition, PackageStatus.Missing, PackageAction.Install, false, string.Empty))),
            compatibilityService: CreateCompatibilityQueries(), searchDebounce: TimeSpan.Zero);
        await viewModel.RefreshAsync();
        var toolbox = viewModel.Packages.Single(item => item.Id == "Crestron.Toolbox");
        var statusBefore = toolbox.StatusLabel;

        viewModel.SearchText = "CP4N";
        await viewModel.SearchCompletion;

        Assert.AreSame(toolbox, viewModel.VisiblePackages.Single());
        Assert.AreSame(toolbox, viewModel.SoftwareRows[0]);
        Assert.AreEqual(statusBefore, toolbox.StatusLabel);
        Assert.IsTrue(toolbox.SelectionEnabled);
        var references = viewModel.SoftwareRows.OfType<ReferenceSoftwareRowViewModel>().ToArray();
        Assert.IsFalse(references.Any(row => row.ProductId.Value == "Crestron.Toolbox"), "A catalog app was duplicated as reference-only software.");
        var simpl = references.Single(row => row.ProductId.Value == "Crestron.SIMPLWindows");
        CollectionAssert.Contains(simpl.Purposes.ToArray(), DeviceSoftwarePurpose.Programming);
        StringAssert.Contains(simpl.Note, "CP4N");

        toolbox.Selected = true;
        Assert.AreEqual(1, viewModel.InstallCount);
        Assert.AreEqual(1, viewModel.SelectedCount);
        Assert.IsTrue(viewModel.CanInstall);
    }

    [TestMethod]
    public void RepositoryCatalogLoaderReadsAllThreeCurrentCatalogClasses()
    {
        var root = FindRepositoryRoot();
        var catalog = new RepositoryCatalogLoader().Load(root);
        Assert.HasCount(30, catalog.Items.Where(item => item.Authority == CatalogAuthority.ManagedWinGet));
        Assert.IsTrue(catalog.Items.Any(item => item.Authority == CatalogAuthority.OperationalExternal));
        Assert.IsTrue(catalog.Items.Any(item => item.Authority == CatalogAuthority.AwarenessOnly));
        Assert.AreEqual(catalog.Items.Count, catalog.Items.Select(item => item.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [TestMethod]
    public async Task CatalogUpdateMenuAndViewModelUseTypedNonExecutingUpdateService()
    {
        var service = new RecordingReferenceCatalogUpdateService();
        using var main = new MainWindowViewModel(new QueueCoordinator(CreatePlan()), referenceCatalogUpdates: service);
        IReferenceCatalogUpdateService? requested = null;
        main.CatalogUpdatesRequested += value => requested = value;
        Assert.IsTrue(main.CatalogUpdatesCommand.CanExecute(null));
        main.CatalogUpdatesCommand.Execute(null);
        Assert.AreSame(service, requested);

        var updates = new CatalogUpdateViewModel(service);
        await updates.CheckAsync();
        Assert.AreEqual(ReferenceCatalogUpdateState.UpdateAvailable, updates.Status.State);
        Assert.IsTrue(updates.InstallCommand.CanExecute(null));
        await updates.InstallAsync();
        Assert.AreEqual(ReferenceCatalogUpdateState.Completed, updates.Status.State);
        Assert.AreEqual("Device catalog saved", updates.StateLabel);
        StringAssert.Contains(updates.DetailLabel, "Restart AV Workstation Toolkit");
        Assert.AreEqual(1, service.InstallCalls);
        Assert.IsFalse(updates.InstallCommand.CanExecute(null));
        Assert.IsFalse(updates.IsBusy);
    }

    [TestMethod]
    public async Task ManagedCatalogMenuShowsVerifiedSourceRevisionAndRestartRequirement()
    {
        var service = new RecordingManagedCatalogUpdateService();
        using var main = new MainWindowViewModel(new QueueCoordinator(CreatePlan()), managedCatalogUpdates: service);
        IManagedCatalogUpdateService? requested = null;
        main.ManagedCatalogUpdatesRequested += value => requested = value;
        Assert.IsTrue(main.ManagedCatalogUpdatesCommand.CanExecute(null));
        main.ManagedCatalogUpdatesCommand.Execute(null);
        Assert.AreSame(service, requested);

        var updates = new ManagedCatalogUpdateViewModel(service);
        await updates.CheckAsync();
        Assert.AreEqual(ManagedCatalogUpdateState.UpdateAvailable, updates.Status.State);
        Assert.IsTrue(updates.InstallCommand.CanExecute(null));
        StringAssert.Contains(updates.VerificationLabel, "verified");
        await updates.InstallAsync();
        Assert.AreEqual("Managed app catalog saved", updates.StateLabel);
        StringAssert.Contains(updates.RestartLabel, "Restart required");
        Assert.AreEqual(1, service.InstallCalls);
    }

    private static WorkstationPlan CreatePlan(
        PackageStatus updateStatus = PackageStatus.UpdateAvailable,
        bool rebootPending = false,
        bool inventoryWarning = false)
    {
        var parser = new CatalogParser(new DateOnly(2026, 8, 28));
        var definitions = parser.NormalizeManagedCatalog(
        [
            new("Standard", "Alpha current", "Fixture.Current", "Vendor A", "None", "current", null, null),
            new("Standard", "Beta missing", "Fixture.Missing", "Vendor A", "None", "missing", null, null),
            new("Field", "Gamma update", "Fixture.Update", "Vendor B", "Driver", "update control", null, null),
            new("Field", "Delta inventory", "Fixture.Inventory", "Vendor B", "None", "inventory", null, null)
        ], "NeverMatchThisFixture").Items;
        var external = definitions[3] with
        {
            Provider = ProviderKind.External,
            Authority = CatalogAuthority.OperationalExternal,
            Deployment = DeploymentPolicy.ManualHold,
            Maintenance = MaintenancePolicy.Hold,
            DeploymentClass = DeploymentClass.InventoryOnly,
            CatalogMaintenancePolicy = CatalogMaintenancePolicy.Manual,
            DetectionMode = DetectionMode.Registry,
            ReleaseMode = ReleaseMode.InventoryOnly,
            Roles = [PackageRole.FieldService],
            ApplicationTypes = [ApplicationType.FieldUtility]
        };
        var updateDefinition = definitions[2] with
        {
            Priority = PackagePriority.P1,
            ApplicationTypes = [ApplicationType.ControlSystem],
            Roles = [PackageRole.ControlProgramming]
        };
        var awareness = external with
        {
            Id = "Fixture.Awareness",
            Name = "Zeta awareness",
            Vendor = "Vendor C",
            Authority = CatalogAuthority.AwarenessOnly,
            DeploymentClass = DeploymentClass.AwarenessOnly,
            DetectionMode = DetectionMode.None,
            DeliveryMode = DeliveryMode.Awareness
        };
        var manual = external with { Id = "Fixture.Manual", Name = "Epsilon manual", DeploymentClass = DeploymentClass.ManualHandoff, ReleaseMode = ReleaseMode.VendorPage, KnownVersion = "2.0" };
        var states = new[]
        {
            State(definitions[0], PackageStatus.Current, PackageAction.None, true, "1.0"),
            State(definitions[1], PackageStatus.Missing, PackageAction.Install, false, string.Empty),
            State(updateDefinition, updateStatus, updateStatus == PackageStatus.UpdateAvailable ? PackageAction.Update : PackageAction.None, true, "1.0", updateStatus == PackageStatus.UpdateAvailable ? "1.1" : string.Empty),
            State(external, inventoryWarning ? PackageStatus.InventoryIncomplete : PackageStatus.Inventory, PackageAction.None, true, "3.0", quality: inventoryWarning ? InventoryQuality.Partial : InventoryQuality.Complete),
            State(manual, PackageStatus.Manual, PackageAction.Manual, false, string.Empty, "2.0"),
            State(awareness, PackageStatus.Awareness, PackageAction.None, false, string.Empty, quality: InventoryQuality.NotApplicable)
        };
        var summary = Summarize(states);
        var warnings = inventoryWarning ? new[] { "External inventory: one source unavailable." } : [];
        var providers = new ProviderRefreshSummary(ProviderQuality.Complete, ProviderQuality.Complete, inventoryWarning ? ProviderQuality.Partial : ProviderQuality.Complete, ProviderQuality.Complete, warnings);
        var reboot = rebootPending ? new RebootState(true, [RebootReason.WindowsUpdate], "Windows Update") : RebootState.Clear;
        return new WorkstationPlan(states, summary, reboot, providers);
    }

    private static WorkstationPlan CreatePlanWith(PackageState additional)
    {
        var fixture = CreatePlan();
        PackageState[] states = [.. fixture.Packages, additional];
        return new WorkstationPlan(states, Summarize(states), fixture.Reboot, fixture.Providers);
    }

    private static WorkstationPlan CreateLargePlan(int count)
    {
        var parser = new CatalogParser(new DateOnly(2026, 9, 14));
        var inputs = Enumerable.Range(0, count)
            .Select(index => new ManagedPackageInput(
                index % 2 == 0 ? "Standard" : "Field",
                $"App {index:D3}",
                $"Fixture.App{index:D3}",
                $"Vendor {index % 12}",
                index % 17 == 0 ? "Driver" : "None",
                $"control and field workflow {index:D3}",
                null,
                null))
            .ToArray();
        var definitions = parser.NormalizeManagedCatalog(inputs, "NeverMatchThisLargeFixture").Items;
        var states = definitions.Select((definition, index) =>
        {
            var package = definition with
            {
                Priority = PackagePriority.P1,
                ApplicationTypes = [index % 2 == 0 ? ApplicationType.ControlSystem : ApplicationType.FieldUtility],
                Roles = [index % 2 == 0 ? PackageRole.ControlProgramming : PackageRole.FieldService]
            };
            return (index % 3) switch
            {
                0 => State(package, PackageStatus.Current, PackageAction.None, true, "1.0"),
                1 => State(package, PackageStatus.Missing, PackageAction.Install, false, string.Empty),
                _ => State(package, PackageStatus.UpdateAvailable, PackageAction.Update, true, "1.0", "1.1")
            };
        }).ToArray();
        return new WorkstationPlan(
            states,
            Summarize(states),
            RebootState.Clear,
            new ProviderRefreshSummary(ProviderQuality.Complete, ProviderQuality.Complete, ProviderQuality.Complete, ProviderQuality.Complete, []));
    }

    private static CompatibilityCatalogQueryService CreateCompatibilityQueries() => new(
        new RepositoryCompatibilityCatalogLoader().Load(FindRepositoryRoot()),
        new UnresolvedInstalledVersionEvidenceProvider(),
        new RepositoryHardwareIdentityCatalogLoader().Load(FindRepositoryRoot()));

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 50 && !condition(); attempt++) await Task.Delay(10);
        Assert.IsTrue(condition(), "The compatibility UI command did not complete in time.");
    }

    private sealed class RecordingCompatibilityHandoff : IValidatedUserHandoffService
    {
        public OpenOfficialUriIntent? Intent { get; private set; }
        public void OpenOfficialUri(OpenOfficialUriIntent intent) => Intent = intent;
        public void RevealVerifiedPayload(VendorDeliveryAuthorization authorization, VendorDownloadResult payload, string explicitDataRoot) =>
            throw new AssertFailedException("Compatibility links must not reveal vendor payloads.");
        public void OpenLogs(string explicitDataRoot) => throw new AssertFailedException("Compatibility links must not open logs.");
    }

    private static PackageState State(PackageDefinition package, PackageStatus status, PackageAction action, bool installed, string installedVersion, string availableVersion = "", InventoryQuality quality = InventoryQuality.Complete) =>
        new(package, installed, installedVersion, installed ? [installedVersion] : [], availableVersion, status is PackageStatus.UpdateAvailable or PackageStatus.ManualUpdate,
            status, status.ToString(), status.ToString(), action, quality);

    private static WorkstationPlanSummary Summarize(IReadOnlyList<PackageState> states) => new(
        states.Count,
        states.Count(item => item.Status == PackageStatus.Current),
        states.Count(item => item.Status == PackageStatus.Missing),
        states.Count(item => item.Status == PackageStatus.UpdateAvailable),
        states.Count(item => item.Status == PackageStatus.Manual),
        states.Count(item => item.Status == PackageStatus.ManualUpdate),
        states.Count(item => item.Status == PackageStatus.Held),
        states.Count(item => item.Status == PackageStatus.Inventory),
        states.Count(item => item.Status == PackageStatus.NotDetected),
        states.Count(item => item.Status == PackageStatus.InventoryIncomplete),
        states.Count(item => item.Status == PackageStatus.InventoryUnavailable),
        states.Count(item => item.Status == PackageStatus.CheckUnavailable),
        states.Count(item => item.Status == PackageStatus.Awareness),
        states.Count(item => item.Status == PackageStatus.Error));

    private static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "VERSION"))) current = current.Parent;
        return current?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }

    private sealed class QueueCoordinator : IWorkstationPlanningCoordinator
    {
        private readonly Queue<object> results;
        public QueueCoordinator(params object[] results) => this.results = new Queue<object>(results);
        public Task<WorkstationPlan> RefreshAsync(IProgress<PlanningRefreshStage>? progress = null, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = results.Dequeue();
            return result is Exception exception ? Task.FromException<WorkstationPlan>(exception) : Task.FromResult((WorkstationPlan)result);
        }
    }

    // Search-debounce timers fire only when a test advances this clock, so no assertion races a real timer.
    private sealed class SteppedTimeProvider : TimeProvider
    {
        private readonly List<SteppedTimer> timers = [];
        private TimeSpan elapsed;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new SteppedTimer(this, callback, state);
            timer.Change(dueTime, period);
            return timer;
        }

        public void Advance(TimeSpan by)
        {
            SteppedTimer[] due;
            lock (timers)
            {
                elapsed += by;
                due = [.. timers.Where(timer => timer.DueAt <= elapsed)];
                foreach (var timer in due) timers.Remove(timer);
            }
            foreach (var timer in due) timer.Fire();
        }

        private sealed class SteppedTimer(SteppedTimeProvider clock, TimerCallback callback, object? state) : ITimer
        {
            public TimeSpan DueAt { get; private set; }

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                lock (clock.timers)
                {
                    clock.timers.Remove(this);
                    if (dueTime == Timeout.InfiniteTimeSpan) return true;
                    DueAt = clock.elapsed + dueTime;
                    clock.timers.Add(this);
                }
                return true;
            }

            public void Fire() => callback(state);
            public void Dispose() { lock (clock.timers) clock.timers.Remove(this); }
            public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
        }
    }

    private sealed class DelegateCoordinator(Func<IProgress<PlanningRefreshStage>?, CancellationToken, Task<WorkstationPlan>> callback) : IWorkstationPlanningCoordinator
    {
        public Task<WorkstationPlan> RefreshAsync(IProgress<PlanningRefreshStage>? progress = null, CancellationToken cancellationToken = default) => callback(progress, cancellationToken);
    }

    private sealed class RecordingPackageDeliveryWorkflow : IPackageDeliveryWorkflow
    {
        public int Calls { get; private set; }
        public string PackageId { get; private set; } = string.Empty;
        public bool CanHandle(PackageState state, WorkstationPlan plan) => state.Package.DeliveryMode == DeliveryMode.ParentProvider;
        public Task<PackageDeliveryOutcome> DeliverAsync(PackageState state, WorkstationPlan plan, CancellationToken cancellationToken = default)
        {
            Calls++;
            PackageId = state.Package.Id;
            return Task.FromResult(new PackageDeliveryOutcome(true, "Vendor workflow invoked; no installer executed."));
        }
    }

    private sealed class RecordingApplicationMenuWorkflow : IApplicationMenuWorkflow
    {
        public int ExportCalls { get; private set; }
        public int OpenLogsCalls { get; private set; }
        public PlanExportOutcome ExportPlan(WorkstationPlan plan)
        {
            ExportCalls++;
            return new(true, "C:\\fixture\\plan.json", "Exported app status: C:\\fixture\\plan.json");
        }
        public string OpenLogs()
        {
            OpenLogsCalls++;
            return "C:\\fixture\\logs";
        }
    }

    private sealed class RecordingReferenceCatalogUpdateService : IReferenceCatalogUpdateService
    {
        public int InstallCalls { get; private set; }
        public ReferenceCatalogUpdateStatus Status { get; private set; } = new(ReferenceCatalogUpdateState.Current, 0, "Embedded", 0, string.Empty, "Current");
        public ReferenceCatalogSet LoadActiveOrEmbedded() => throw new AssertFailedException("Presentation commands must not reload catalog data directly.");
        public Task<ReferenceCatalogUpdateStatus> CheckAsync(CancellationToken cancellationToken = default)
        {
            Status = new(ReferenceCatalogUpdateState.UpdateAvailable, 0, "Embedded", 1, "2026.9.12.1", "Available",
                new(0, 0, 1, 1, 0, 0, 0, "One exact model added."));
            return Task.FromResult(Status);
        }
        public Task<ReferenceCatalogUpdateStatus> InstallAvailableAsync(CancellationToken cancellationToken = default)
        {
            InstallCalls++;
            Status = new(ReferenceCatalogUpdateState.Completed, 1, "2026.9.12.1", 0, string.Empty, "Installed");
            return Task.FromResult(Status);
        }
    }

    private sealed class RecordingManagedCatalogUpdateService : IManagedCatalogUpdateService
    {
        public int InstallCalls { get; private set; }
        public ManagedCatalogUpdateStatus Status { get; private set; } =
            new(ManagedCatalogUpdateState.Current, 1, "2026.9.21.1", "Signed embedded baseline", 0, string.Empty, true, false, "Current");
        public ManagedCatalogSet LoadActiveOrEmbedded() => throw new AssertFailedException("Presentation commands must not reload catalog data directly.");
        public Task<ManagedCatalogUpdateStatus> CheckAsync(CancellationToken cancellationToken = default)
        {
            Status = new(ManagedCatalogUpdateState.UpdateAvailable, 1, "2026.9.21.1", "Signed embedded baseline",
                2, "2026.9.21.2", true, false, "Available");
            return Task.FromResult(Status);
        }
        public Task<ManagedCatalogUpdateStatus> InstallAvailableAsync(CancellationToken cancellationToken = default)
        {
            InstallCalls++;
            Status = new(ManagedCatalogUpdateState.Completed, 1, "2026.9.21.1", "Signed embedded baseline",
                2, "2026.9.21.2", true, true, "Installed");
            return Task.FromResult(Status);
        }
    }
}
