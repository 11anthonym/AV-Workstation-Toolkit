using System.Text;
using AVWorkstationToolkit.Application.Inventory;
using AVWorkstationToolkit.Domain.Catalog;
using AVWorkstationToolkit.Infrastructure.Windows.Processes;
using AVWorkstationToolkit.Infrastructure.Windows.WinGet;
using AVWorkstationToolkit.Infrastructure.Windows.Catalog;

namespace AVWorkstationToolkit.Tests;

[TestClass]
public sealed class ProviderInfrastructureTests
{
    [TestMethod]
    public void ManagedCatalogJsonIsStrictAndTyped()
    {
        const string valid = """{"SchemaVersion":1,"ForbiddenPattern":"(?i)Forbidden","Packages":[{"Profile":"Standard","Name":"Fixture","Id":"Fixture.Tool","Vendor":"Fixture","Risk":"None","Note":"Fixture"}]}""";
        var catalog = RepositoryCatalogLoader.ParseManagedCatalog(valid);
        Assert.HasCount(1, catalog.Packages);
        Assert.AreEqual("Fixture.Tool", catalog.Packages[0].Id);
        Assert.Throws<InvalidDataException>(() => RepositoryCatalogLoader.ParseManagedCatalog(valid.Replace("\"Packages\"", "\"Unexpected\":true,\"Packages\"", StringComparison.Ordinal)));
        Assert.Throws<InvalidDataException>(() => RepositoryCatalogLoader.ParseManagedCatalog(valid.Replace("\"Profile\":\"Standard\"", "\"Profile\":\"Standard\",\"Profile\":\"Field\"", StringComparison.Ordinal)));
        Assert.Throws<InvalidDataException>(() => RepositoryCatalogLoader.ParseManagedCatalog(valid.Replace("\"SchemaVersion\":1", "\"SchemaVersion\":2", StringComparison.Ordinal)));
        // Duplicate detection compares decoded property names, so a JSON escape cannot disguise a repeat.
        Assert.Throws<InvalidDataException>(() => RepositoryCatalogLoader.ParseManagedCatalog(
            valid.Replace("\"Id\":\"Fixture.Tool\"", "\"Id\":\"Fixture.Tool\",\"\\u0049d\":\"Fixture.Other\"", StringComparison.Ordinal)));
        Assert.Throws<InvalidDataException>(() => RepositoryCatalogLoader.ParseManagedCatalog(
            valid.Replace("\"ForbiddenPattern\"", "\"\\u0046orbiddenPattern\":\"(?i)Forbidden\",\"ForbiddenPattern\"", StringComparison.Ordinal)));
        // Ordinal comparison: a case variant is not a duplicate, but it is an unmapped member.
        Assert.Throws<InvalidDataException>(() => RepositoryCatalogLoader.ParseManagedCatalog(
            valid.Replace("\"Id\":\"Fixture.Tool\"", "\"Id\":\"Fixture.Tool\",\"id\":\"Fixture.Other\"", StringComparison.Ordinal)));
        // An escape inside an ordinary string value is not a property name.
        Assert.AreEqual("Fixture\tTool", RepositoryCatalogLoader.ParseManagedCatalog(
            valid.Replace("\"Note\":\"Fixture\"", "\"Note\":\"Fixture\\tTool\"", StringComparison.Ordinal)).Packages[0].Note);

        // JSON token types are part of the contract: a quoted schema version, a non-string member, and
        // a single object where a package array is required are all rejected by deserialization.
        Assert.Throws<InvalidDataException>(() => RepositoryCatalogLoader.ParseManagedCatalog(
            valid.Replace("\"SchemaVersion\":1", "\"SchemaVersion\":\"1\"", StringComparison.Ordinal)));
        Assert.Throws<InvalidDataException>(() => RepositoryCatalogLoader.ParseManagedCatalog(
            valid.Replace("\"ForbiddenPattern\":\"(?i)Forbidden\"", "\"ForbiddenPattern\":123", StringComparison.Ordinal)));
        Assert.Throws<InvalidDataException>(() => RepositoryCatalogLoader.ParseManagedCatalog(
            valid.Replace("\"Id\":\"Fixture.Tool\"", "\"Id\":123", StringComparison.Ordinal)));
        Assert.Throws<InvalidDataException>(() => RepositoryCatalogLoader.ParseManagedCatalog(
            valid.Replace("\"Id\":\"Fixture.Tool\"", "\"Id\":[\"Fixture.Tool\"]", StringComparison.Ordinal)));
        Assert.Throws<InvalidDataException>(() => RepositoryCatalogLoader.ParseManagedCatalog(
            valid.Replace("\"Name\":\"Fixture\"", "\"Name\":true", StringComparison.Ordinal)));
        Assert.Throws<InvalidDataException>(() => RepositoryCatalogLoader.ParseManagedCatalog(
            valid.Replace("\"Packages\":[", "\"Packages\":", StringComparison.Ordinal).Replace("}]}", "}}", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task UnrelatedExportWarningsCannotImplicateGitOrPowerToys()
    {
        const string warnings = """
            Installed package is not available from any source: Digital Microphone Manager version 1.4.3
            Installed version of package is not available from any source: Logitech.LogiTune 3.12.193.0
            Installed version of package is not available from any source: Logitech.GHUB 2026.8.1032159
            Installed package is not available from any source: PowerToys FileLocksmith Context Menu
            Exported package requires license agreement to install: Microsoft SQL Server 2012 Native Client
            """;
        var runner = new InventoryScenarioRunner(
            Success(warnings, Export("""{"PackageIdentifier":"7zip.7zip","Version":"24.09"}""")),
            Success(Table(("7-Zip", "7zip.7zip", "24.09"))));
        var inventory = await new WinGetInstalledPackageInventory(runner,
            [("7zip.7zip", "7-Zip"), ("Git.Git", "Git"), ("Microsoft.PowerToys", "PowerToys")]).ReadAsync();

        Assert.AreEqual(ProviderQuality.Complete, inventory.Quality);
        Assert.AreEqual(new InstalledPackageRecord("7zip.7zip", "24.09"), inventory.Packages.Single());
        CollectionAssert.AreEquivalent(new[] { "Git.Git", "Microsoft.PowerToys" }, inventory.VerifiedAbsentIds!.ToArray());
        Assert.HasCount(2, runner.Calls);
        Assert.DoesNotContain("Logitech", inventory.DiagnosticOutput);
        Assert.DoesNotContain("Digital", inventory.DiagnosticOutput);
    }

    [TestMethod]
    public async Task ExactIdentityAndReviewedNamesIsolateUncertainPackages()
    {
        const string warnings = """
            Installed version of package is not available from any source: gIT.gIT 2.49.0
            Installed version of package is not available from any source: GIT.GIT 2.49.0
            Installed version of package is not available from any source: Git.Git.Helper 1.0
            Installed package is not available from any source: Git LFS version 3.4.0
            Installed package is not available from any source: Microsoft Visual Studio Code (User)
            Installed package is not available from any source: Mozilla Firefox (x64 en-US)
            Installed package is not available from any source: Tool version 2.0
            """;
        var runner = new InventoryScenarioRunner(Success(warnings, """{"Sources":[]}"""), NoMatch());
        var catalog = new (string, string)[]
        {
            ("Git.Git", "Git"), ("GitHub.cli", "GitHub CLI"), ("Microsoft.VisualStudioCode", "Visual Studio Code"),
            ("Mozilla.Firefox", "Mozilla Firefox"), ("Fixture.Tool", "Tool"), ("Fixture.ToolPro", "Tool Pro")
        };
        var inventory = await new WinGetInstalledPackageInventory(runner, catalog).ReadAsync();

        Assert.AreEqual(ProviderQuality.Partial, inventory.Quality);
        var issues = inventory.PackageIssues!;
        Assert.HasCount(4, issues);
        Assert.AreEqual(InstalledPackageIssueKind.MissingExportedVersion, issues["Git.Git"].Kind);
        Assert.AreEqual(InstalledPackageIssueKind.AmbiguousIdentity, issues["Mozilla.Firefox"].Kind);
        Assert.AreEqual(InstalledPackageIssueKind.AmbiguousIdentity, issues["Microsoft.VisualStudioCode"].Kind);
        Assert.AreEqual(InstalledPackageIssueKind.AmbiguousIdentity, issues["Fixture.Tool"].Kind);
        CollectionAssert.AreEquivalent(new[] { "GitHub.cli", "Fixture.ToolPro" }, inventory.VerifiedAbsentIds!.ToArray());
        Assert.AreEqual(1, inventory.DiagnosticOutput.Split("Git.Git", StringSplitOptions.None).Length - 1);
    }

    [TestMethod]
    public async Task HistoricalVersionWarningDoesNotRemoveStructuredEvidenceOrTriggerAnotherProcess()
    {
        var runner = new InventoryScenarioRunner(Success(
            "Installed version of package is not available from any source: GOOGLE.Chrome 158.0.8127.107",
            Export("""{"PackageIdentifier":"Google.Chrome","Version":"158.0.8127.107"}""")), NoMatch());
        var result = await new WinGetInstalledPackageInventory(runner, [("Google.Chrome", "Google Chrome")]).ReadAsync();
        Assert.AreEqual(ProviderQuality.Complete, result.Quality);
        Assert.AreEqual("158.0.8127.107", result.Packages.Single().InstalledVersion);
        Assert.HasCount(1, runner.Calls);
    }

    [TestMethod]
    [DataRow("Neue Meldung zur Quelle.")]
    [DataRow("Unrecognized WinGet export diagnostic containing C:\\Users\\Private\\app")]
    public async Task UnknownOutputPreservesPositivesAndWithholdsUnprovenAbsence(string warning)
    {
        var runner = new InventoryScenarioRunner(Success(warning, Export("""{"PackageIdentifier":"7zip.7zip","Version":"24.09"}""")),
            Success(Table(("7-Zip", "7zip.7zip", "24.09"))));
        var result = await new WinGetInstalledPackageInventory(runner, [("7zip.7zip", "7-Zip"), ("Git.Git", "Git")]).ReadAsync();
        Assert.AreEqual(ProviderQuality.Partial, result.Quality);
        Assert.HasCount(1, result.Packages);
        Assert.IsEmpty(result.VerifiedAbsentIds!);
        Assert.AreEqual(InstalledPackageIssueKind.UnrecognizedDiagnostic, result.PackageIssues!["Git.Git"].Kind);
        Assert.DoesNotContain(warning, result.DiagnosticOutput);
    }

    [TestMethod]
    public async Task BulkListRecoversAnExactInstallAndPreservesMultipleVersions()
    {
        var runner = new InventoryScenarioRunner(Success(
            "Installed package is not available from any source: Git version 2.49.0", """{"Sources":[]}"""),
            Success(Table(("Git", "gIT.gIT", "2.49.0"), ("Git", "Git.Git", "2.47.0"))));
        var result = await new WinGetInstalledPackageInventory(runner, [("Git.Git", "Git")]).ReadAsync();
        Assert.AreEqual(ProviderQuality.Complete, result.Quality);
        CollectionAssert.AreEqual(new[] { "2.47.0", "2.49.0" }, result.Packages.Single().Versions!.ToArray());
        Assert.IsEmpty(result.PackageIssues!);
    }

    [TestMethod]
    public async Task TruncatedIdFallbackIsBoundedAndRequiresAnExactResult()
    {
        var runner = new InventoryScenarioRunner(Success("", """{"Sources":[]}"""),
            Success(Table(("Tool", "Fixture.…", "1.0"))))
        {
            ExactResults = new Dictionary<string, WinGetProcessResult>
            {
                ["Fixture.A"] = NoMatch(),
                ["Fixture.B"] = Success(Table(("Wrong", "Fixture.Wrong", "2.0")))
            }
        };
        var result = await new WinGetInstalledPackageInventory(runner,
            [("Fixture.A", "A"), ("Fixture.B", "B"), ("Fixture.C", "C"), ("Other.Tool", "Other")]).ReadAsync();
        CollectionAssert.AreEqual(new string?[] { null, null, "Fixture.A", "Fixture.B" }, runner.Calls.Select(call => call.Id).ToArray());
        CollectionAssert.AreEquivalent(new[] { "Fixture.A", "Other.Tool" }, result.VerifiedAbsentIds!.ToArray());
        Assert.IsEmpty(result.Packages);
        Assert.HasCount(2, result.PackageIssues!);
        Assert.Contains("Fixture.B (unexpected or truncated ID)", result.DiagnosticOutput);
    }

    [TestMethod]
    [DataRow(ProviderFailureKind.TimedOut)]
    [DataRow(ProviderFailureKind.OutputLimitExceeded)]
    [DataRow(ProviderFailureKind.TrustFailure)]
    [DataRow(ProviderFailureKind.ExecutionFailed)]
    public async Task ExecutionFailureNeverAuthorizesAnOmittedPackage(ProviderFailureKind failure)
    {
        var failed = new WinGetProcessResult(1, "", "", "", false, false, false, failure);
        var initial = new InventoryScenarioRunner(failed, NoMatch());
        var result = await new WinGetInstalledPackageInventory(initial, [("Git.Git", "Git")]).ReadAsync();
        Assert.AreEqual(ProviderQuality.Unavailable, result.Quality);
        Assert.AreEqual(failure, result.Failure);
        Assert.HasCount(1, initial.Calls);

        var verification = new InventoryScenarioRunner(Success("", """{"Sources":[]}"""), failed);
        result = await new WinGetInstalledPackageInventory(verification, [("Git.Git", "Git")]).ReadAsync();
        Assert.AreEqual(ProviderQuality.Partial, result.Quality);
        Assert.IsEmpty(result.VerifiedAbsentIds!);
        Assert.AreEqual(InstalledPackageIssueKind.VerificationUnavailable, result.PackageIssues!["Git.Git"].Kind);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("No installed package found matching input criteria.\nFailed when searching source; results will not be included: winget")]
    [DataRow("Name   Id         Version   Available\n-------------------------------------")]
    [DataRow("Name   Id         Version   Available\n-------------------------------------\n<additional entries truncated due to result limit>")]
    public async Task EmptyMisleadingOrTruncatedListCannotConfirmAbsence(string list)
    {
        var result = await new WinGetInstalledPackageInventory(
            new InventoryScenarioRunner(Success("", """{"Sources":[]}"""), Success(list)), [("Git.Git", "Git")]).ReadAsync();
        Assert.AreEqual(ProviderQuality.Partial, result.Quality);
        Assert.IsEmpty(result.VerifiedAbsentIds!);
    }

    [TestMethod]
    public async Task SourceFailureWithZeroExitDoesNotTrustStructuredRecords()
    {
        var output = Success("Failed when searching source; results will not be included: winget",
            Export("""{"PackageIdentifier":"Git.Git","Version":"2.49"}"""));
        var result = await new WinGetInstalledPackageInventory(new InventoryScenarioRunner(output, NoMatch()), [("Git.Git", "Git")]).ReadAsync();
        Assert.AreEqual(ProviderQuality.Unavailable, result.Quality);
        Assert.IsEmpty(result.Packages);
    }

    [TestMethod]
    public async Task CancelledVerificationStopsTheScan()
    {
        using var cancellation = new CancellationTokenSource();
        var runner = new InventoryScenarioRunner(Success("", """{"Sources":[]}"""), NoMatch()) { OnList = cancellation.Cancel };
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            new WinGetInstalledPackageInventory(runner, [("Git.Git", "Git")]).ReadAsync(cancellation.Token));
    }

    [TestMethod]
    public async Task ContradictoryBulkEvidenceIsIsolatedToTheAffectedIdentity()
    {
        var runner = new InventoryScenarioRunner(Success("", Export("""
            {"PackageIdentifier":"Git.Git","Version":"2.47"}, {"PackageIdentifier":"7zip.7zip","Version":"24.09"}
            """)), Success(Table(("Git", "Git.Git", "2.49"), ("7-Zip", "7zip.7zip", "24.09"))));
        var result = await new WinGetInstalledPackageInventory(runner,
            [("Git.Git", "Git"), ("7zip.7zip", "7-Zip"), ("Mozilla.Firefox", "Mozilla Firefox")]).ReadAsync();
        Assert.AreEqual(InstalledPackageIssueKind.ConflictingEvidence, result.PackageIssues!["Git.Git"].Kind);
        Assert.AreEqual("7zip.7zip", result.Packages.Single().Id);
        Assert.Contains("Mozilla.Firefox", result.VerifiedAbsentIds!);
    }

    [TestMethod]
    public void InstalledParserCombinesDuplicateIdentitiesWithoutLosingVersions()
    {
        var json = Export("""
            {"PackageIdentifier":"Vendor.Tool","Version":"2.0"}, {"PackageIdentifier":"Vendor.Tool","Version":"1.0"}
            """);
        var packages = WinGetInventoryParsers.ParseInstalledExport(json);
        Assert.HasCount(1, packages);
        Assert.AreEqual("Vendor.Tool", packages[0].Id);
        Assert.AreEqual("1.0 / 2.0", packages[0].InstalledVersion);
    }

    [TestMethod]
    public void InstalledParserRejectsMissingIdentityAndTruncatedJson()
    {
        Assert.Throws<InvalidDataException>(() => WinGetInventoryParsers.ParseInstalledExport(Export("""{"Version":"1.0"}""")));
        Assert.Throws<System.Text.Json.JsonException>(() => WinGetInventoryParsers.ParseInstalledExport("{\"Sources\":["));
        Assert.Throws<InvalidDataException>(() => WinGetInventoryParsers.ParseInstalledExport("""{"Sources":[{}]}"""));
        Assert.Throws<InvalidDataException>(() => WinGetInventoryParsers.ParseInstalledExport(Export("").Replace("Microsoft.PreIndexed.Package", "Untrusted.Source", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void UpdateParserDistinguishesNoUpdatesFromMalformedOutput()
    {
        Assert.IsEmpty(WinGetInventoryParsers.ParseAvailableUpdates("No applicable upgrade found."));
        Assert.Throws<InvalidDataException>(() => WinGetInventoryParsers.ParseAvailableUpdates("arbitrary nonempty output"));
        Assert.Throws<InvalidDataException>(() => WinGetInventoryParsers.ParseAvailableUpdates("Name Id Version Available Source\n--------\nTool…"));
    }

    [TestMethod]
    public void UpdateParserReadsValidatedRows()
    {
        const string output = "Name                  Id           Version  Available Source\n---------------------------------------------------------------\nVendor Tool           Vendor.Tool  1.2.3    1.3.0     winget";
        var updates = WinGetInventoryParsers.ParseAvailableUpdates(output);
        Assert.HasCount(1, updates);
        Assert.AreEqual(new AvailableUpdateRecord("Vendor.Tool", "1.2.3", "1.3.0"), updates[0]);
    }

    [TestMethod]
    public void UpdateParserAcceptsCurrentWinGetTableWithoutSourceColumnAndKnownSummary()
    {
        const string output = "Name                  Id           Version  Available\n------------------------------------------------------\nVendor Tool           Vendor.Tool  1.2.3    1.3.0\n1 upgrade available.";
        var updates = WinGetInventoryParsers.ParseAvailableUpdates(output);
        Assert.HasCount(1, updates);
        Assert.AreEqual(new AvailableUpdateRecord("Vendor.Tool", "1.2.3", "1.3.0"), updates[0]);
    }

    [TestMethod]
    public void ReadOnlyInvocationPolicyExposesOnlyFixedInventoryVectors()
    {
        CollectionAssert.AreEqual(new[] { "--version" }, WinGetReadOnlyInvocationPolicy.GetArguments(WinGetReadOnlyOperation.Version).ToArray());
        CollectionAssert.AreEqual(new[] { "list", "--upgrade-available", "--source", "winget", "--disable-interactivity", "--accept-source-agreements" },
            WinGetReadOnlyInvocationPolicy.GetArguments(WinGetReadOnlyOperation.AvailableUpdates).ToArray());
        var exportPath = Path.Combine(Path.GetTempPath(), "AVWorkstationToolkit-winget-export-0123456789abcdef0123456789abcdef.json");
        var export = WinGetReadOnlyInvocationPolicy.GetArguments(WinGetReadOnlyOperation.InstalledInventory, exportPath);
        CollectionAssert.Contains(export.ToArray(), "export");
        CollectionAssert.Contains(export.ToArray(), "--include-versions");
        CollectionAssert.AreEqual(new[] { "list", "--source", "winget", "--disable-interactivity", "--accept-source-agreements" },
            WinGetReadOnlyInvocationPolicy.GetArguments(WinGetReadOnlyOperation.VerifyInstalledInventory).ToArray());
        CollectionAssert.AreEqual(new[] { "list", "--id", "Git.Git", "--exact", "--source", "winget", "--disable-interactivity", "--accept-source-agreements" },
            WinGetReadOnlyInvocationPolicy.GetArguments(WinGetReadOnlyOperation.VerifyInstalledPackage, exactPackageId: "Git.Git").ToArray());
        Assert.Throws<ArgumentException>(() => WinGetReadOnlyInvocationPolicy.GetArguments(WinGetReadOnlyOperation.VerifyInstalledPackage, exactPackageId: "--all"));
        var allArguments = string.Join(' ', new[] { export, WinGetReadOnlyInvocationPolicy.GetArguments(WinGetReadOnlyOperation.AvailableUpdates) }.SelectMany(value => value));
        StringAssert.DoesNotMatch(allArguments, new System.Text.RegularExpressions.Regex(@"(?i)\b(?:install|uninstall|import)\b|--all"));
        Assert.Throws<ArgumentException>(() => WinGetReadOnlyInvocationPolicy.GetArguments(WinGetReadOnlyOperation.InstalledInventory, @"C:\Temp\arbitrary.json"));
        Assert.Throws<ArgumentOutOfRangeException>(() => WinGetReadOnlyInvocationPolicy.GetArguments((WinGetReadOnlyOperation)999));
        Assert.Throws<ArgumentOutOfRangeException>(() => new WinGetReadOnlyProcessRunner(new StubResolver(), TimeSpan.FromMinutes(6)));
    }

    [TestMethod]
    public async Task ExactInventoryInvocationRequiresCatalogMembershipBeforeResolverRuns()
    {
        var runner = new WinGetReadOnlyProcessRunner(new StubResolver(), managedIds: ["Git.Git"]);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            runner.RunAsync(WinGetReadOnlyOperation.VerifyInstalledPackage, exactPackageId: "Vendor.Other"));
        var allowed = await runner.RunAsync(WinGetReadOnlyOperation.VerifyInstalledPackage, exactPackageId: "Git.Git");
        Assert.AreEqual(ProviderFailureKind.TrustFailure, allowed.Failure);
    }

    [TestMethod]
    public void WinGetOutputIsDecodedAsUtf8SoNonAsciiNamesKeepTheirColumns()
    {
        // WinGet writes UTF-8 to a redirected stream. The app has no console, so with no explicit
        // encoding .NET decodes with the ANSI code page: "®" (C2 AE) arrives as two characters and
        // shifts every later column of that row. This is the row that failed a technician's update check.
        var bytes = Encoding.UTF8.GetBytes(string.Join('\n',
            "Name".PadRight(11) + "Id".PadRight(14) + "Version".PadRight(8) + "Available",
            new string('-', 42),
            "HWiNFO® 64".PadRight(11) + "REALiX.HWiNFO".PadRight(14) + "8.50".PadRight(8) + "8.52",
            "1 upgrades available."));
        var executable = Candidate().ExecutablePath;
        var readOnly = WinGetReadOnlyProcessRunner.CreateStartInfo(executable, WinGetReadOnlyOperation.AvailableUpdates, string.Empty);
        var mutation = WinGetMutationProcessRunner.CreateStartInfo(executable, ["install", "--id", "Vendor.Tool"]);

        foreach (var startInfo in new[] { readOnly, mutation })
        {
            Assert.AreEqual(Encoding.UTF8.CodePage, startInfo.StandardOutputEncoding?.CodePage);
            Assert.AreEqual(Encoding.UTF8.CodePage, startInfo.StandardErrorEncoding?.CodePage);
            Assert.IsFalse(startInfo.UseShellExecute);
            Assert.IsTrue(startInfo.CreateNoWindow);
        }
        Assert.AreEqual(
            new AvailableUpdateRecord("REALiX.HWiNFO", "8.50", "8.52"),
            WinGetInventoryParsers.ParseAvailableUpdates(readOnly.StandardOutputEncoding!.GetString(bytes)).Single());

        // Latin-1 decodes these bytes exactly as the ANSI fallback did. The shifted row is still refused
        // rather than read from the wrong columns.
        Assert.Throws<InvalidDataException>(() => WinGetInventoryParsers.ParseAvailableUpdates(Encoding.Latin1.GetString(bytes)));
    }

    [TestMethod]
    public void WinGetTrustPolicyRejectsEveryUnsafeCandidateDimension()
    {
        var trusted = Candidate();
        Assert.IsTrue(WinGetCandidatePolicy.Evaluate(trusted).Trusted);
        Assert.IsFalse(WinGetCandidatePolicy.Evaluate(trusted with { PathContained = false }).Trusted);
        Assert.IsFalse(WinGetCandidatePolicy.Evaluate(trusted with { ReparseFree = false }).Trusted);
        Assert.IsFalse(WinGetCandidatePolicy.Evaluate(trusted with { SignatureValid = false }).Trusted);
        Assert.IsFalse(WinGetCandidatePolicy.Evaluate(trusted with { SignerSubject = "O=Example" }).Trusted);
        Assert.IsFalse(WinGetCandidatePolicy.Evaluate(trusted with { FileExists = false }).Trusted);
        Assert.IsFalse(WinGetCandidatePolicy.Evaluate(trusted with { ExecutablePath = @"C:\Temp\winget.exe", PathContained = false }).Trusted);
        Assert.IsFalse(WindowsWinGetResolver.IsExpectedExecutablePath(@"C:\Temp\winget.exe"));
    }

    [TestMethod]
    public void RegistryMatcherPreservesPartialAndPackageSpecificFailure()
    {
        var statuses = new[]
        {
            new RegistrySourceStatus(RegistryInventorySource.Hklm64, true, 1, "OK"),
            new RegistrySourceStatus(RegistryInventorySource.Hklm32, true, 0, "OK"),
            new RegistrySourceStatus(RegistryInventorySource.Hkcu, false, 0, "Denied")
        };
        var matcher = new ExternalInventoryMatcher();
        var partial = new RegistryInventoryResult(ProviderQuality.Partial, ProviderFailureKind.PartialInventory,
            [new(RegistryInventorySource.Hklm64, "Tool", "1.2")], statuses, "Partial");
        var detected = matcher.Match(Package("^Tool$", string.Empty), partial);
        Assert.IsTrue(detected.Reliable);
        Assert.AreEqual(InventoryQuality.Partial, detected.InventoryQuality);
        Assert.AreEqual("1.2", detected.InstalledVersion);
        var malformed = matcher.Match(Package("^Tool$", string.Empty), partial with
        {
            Records = [new(RegistryInventorySource.Hklm64, "Tool", "banana")]
        });
        Assert.IsFalse(malformed.Reliable);
        Assert.AreEqual(InventoryQuality.PackageError, malformed.InventoryQuality);

        var awareness = matcher.Match(Package(string.Empty, string.Empty, DetectionMode.None), partial);
        Assert.IsTrue(awareness.Reliable);
        Assert.IsFalse(awareness.Installed);
        Assert.AreEqual(InventoryQuality.NotApplicable, awareness.InventoryQuality);
    }

    [TestMethod]
    public async Task ProvidersDoNotCollapseExecutionFailureIntoEmptySuccess()
    {
        var runner = new StubRunner(new(5, string.Empty, "failure", string.Empty, false, false, false, ProviderFailureKind.ExecutionFailed));
        var installed = await new WinGetInstalledPackageInventory(runner, []).ReadAsync();
        var updates = await new WinGetAvailableUpdateInventory(runner).ReadAsync();
        Assert.AreEqual(ProviderQuality.Unavailable, installed.Quality);
        Assert.AreEqual(ProviderQuality.Unavailable, updates.Quality);
        Assert.AreEqual(ProviderFailureKind.ExecutionFailed, installed.Failure);
        Assert.AreEqual(ProviderFailureKind.ExecutionFailed, updates.Failure);
    }

    private static WinGetCandidateFacts Candidate() =>
        new("Microsoft.DesktopAppInstaller", "O=Microsoft Corporation", "1.29.0.0",
            @"C:\Program Files\WindowsApps\Microsoft.DesktopAppInstaller_1.29.0.0_x64__8wekyb3d8bbwe",
            @"C:\Program Files\WindowsApps\Microsoft.DesktopAppInstaller_1.29.0.0_x64__8wekyb3d8bbwe\winget.exe",
            true, true, true, true, true, "O=Microsoft Corporation");

    private static PackageDefinition Package(string displayPattern, string versionPattern, DetectionMode detectionMode = DetectionMode.Registry) =>
        new("Fixture.Tool", "Fixture Tool", "Fixture", string.Empty, "Fixture", ProviderKind.External,
            CatalogAuthority.OperationalExternal, PackageProfile.Optional, PackagePriority.P2, PackageRisk.None,
            DeploymentPolicy.ManualHold, MaintenancePolicy.Hold, DeploymentClass.InventoryOnly, CatalogMaintenancePolicy.Manual,
            VersionRule.InventoryOnly, VersionCouplingMode.Independent, string.Empty, Lifecycle.Current,
            [ApplicationType.FieldUtility], [], [], [LicensingModel.UnknownCost], ["UNKNOWN-ACCESS"], DistributionPolicy.LinkOnly,
            [], [SupportedOperatingSystem.Windows], DeliveryMode.InventoryOnly, ReleaseMode.InventoryOnly, detectionMode,
            detectionMode == DetectionMode.None ? DetectionVersionPolicy.None : DetectionVersionPolicy.AtLeast, "Inventory", string.Empty, string.Empty, string.Empty, [], null, null, null, null,
            null, null, null, null, null, string.Empty, [], displayPattern, versionPattern);

    private static string Export(string packages) => $$"""
        {"Sources":[{"SourceDetails":{"Name":"winget","Type":"Microsoft.PreIndexed.Package",
        "Identifier":"Microsoft.Winget.Source_8wekyb3d8bbwe","Argument":"https://cdn.winget.microsoft.com/cache"},
        "Packages":[{{packages}}]}]}
        """;

    private static WinGetProcessResult Success(string output, string json = "") =>
        new(0, output, "", json, false, false, false, ProviderFailureKind.None);

    private static WinGetProcessResult NoMatch() =>
        new(unchecked((int)0x8A150014), "No installed package found matching input criteria.", "", "", false, false, false, ProviderFailureKind.ExecutionFailed);

    private static string Table(params (string Name, string Id, string Version)[] rows) =>
        string.Join('\n', new[] { "Name                  Id                               Version       Available", new string('-', 79) }
            .Concat(rows.Select(row => row.Name.PadRight(22) + row.Id.PadRight(33) + row.Version)));

    private sealed class InventoryScenarioRunner(WinGetProcessResult export, WinGetProcessResult list) : IWinGetReadOnlyProcessRunner
    {
        public List<(WinGetReadOnlyOperation Operation, string? Id)> Calls { get; } = [];
        public Action? OnList { get; init; }
        public IReadOnlyDictionary<string, WinGetProcessResult> ExactResults { get; init; } = new Dictionary<string, WinGetProcessResult>();

        public Task<WinGetProcessResult> RunAsync(WinGetReadOnlyOperation operation, CancellationToken cancellationToken = default, string? exactPackageId = null)
        {
            Calls.Add((operation, exactPackageId));
            if (operation == WinGetReadOnlyOperation.VerifyInstalledInventory) OnList?.Invoke();
            return Task.FromResult(operation switch
            {
                WinGetReadOnlyOperation.InstalledInventory => export,
                WinGetReadOnlyOperation.VerifyInstalledPackage => ExactResults[exactPackageId!],
                _ => list
            });
        }
    }

    private sealed class StubRunner(WinGetProcessResult result) : IWinGetReadOnlyProcessRunner
    {
        public Task<WinGetProcessResult> RunAsync(WinGetReadOnlyOperation operation, CancellationToken cancellationToken = default, string? exactPackageId = null) => Task.FromResult(result);
    }

    private sealed class StubResolver : IWinGetResolver
    {
        public Task<TrustedWinGetResolution> ResolveAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new TrustedWinGetResolution(false, string.Empty, ProviderFailureKind.TrustFailure, "Fixture resolver is unavailable."));
    }
}
