using FareLang.Transfer;

internal static class PackageSourceChecks
{
    internal static void Run()
    {
        const string local = "Server=localhost;Database=Example";
        var pin = new string('a', 64);
        int passed = 0;

        void Reject(Action test)
        {
            try { test(); }
            catch (TransferException e) when (!e.Message.Contains("PRIVATE")) { passed++; return; }
            throw new Exception("Unsafe package configuration accepted.");
        }

        PackageSource.CheckRelease(pin, local, "Example");
        passed++;
        foreach (var bad in new[] { null, "", new string('0', 63), new string('g', 64) })
            Reject(() => PackageSource.CheckRelease(bad, local, "Example"));
        Reject(() => PackageSource.CheckRelease(pin, null, "Example"));
        Reject(() => PackageSource.CheckRelease(pin, local, null));
        Reject(() => PackageSource.CheckRelease(pin, local, "PRIVATE"));
        Reject(() => PackageSource.CheckRelease(pin, "Server=remote.invalid;Database=Example", "Example"));
        foreach (var name in new[] { "FareLang99_Acceptance", "FareLang119_Demo", "FareLang99_LocalDemo",
                     ImportOptions.DisposableDatabase, ImportOptions.FixtureCommitDatabase })
            Reject(() => PackageSource.CheckRelease(pin, $"Server=localhost;Database={name}", name));

        foreach (var key in new[] { "FARELANG_FIXTURE_SOURCE", "FARELANG_FIXTURE_ROUTE_IDS_FILE",
                     "FARELANG_FIXTURE_COMMIT_TARGET", "FARELANG_REHEARSAL_TARGET" })
            Reject(() => ImportOptions.RejectFixtureSettings(k => k == key ? "PRIVATE" : null));

        foreach (var key in new[] { "FARELANG_PACKAGE", "FARELANG_PACKAGE_MANIFEST_SHA256", "FARELANG_EXPECTED_DATABASE" })
            Reject(() => ImportOptions.RejectPackageSettings(k => k == key ? "PRIVATE" : null));

        // Neither mode may reach the filesystem with ambiguous source settings.
        foreach (var key in new[] { "FARELANG_SOURCE", "FARELANG_ROUTE_IDS_FILE" })
            Reject(() => PackageSource.RunAsync(false, k => k == "FARELANG_PACKAGE" || k == key ? "PRIVATE" : null)
                .GetAwaiter().GetResult());
        Reject(() => PackageSource.RunAsync(true, k => k == "FARELANG_PACKAGE" ? "PRIVATE" : null)
            .GetAwaiter().GetResult());
        Reject(() => ImportOptions.Parse(["--commit-package", "--verify-package"]));
        Reject(() => ImportOptions.Parse(["--commit", "--verify-package"]));
        Reject(() => ImportOptions.Parse(["--commit-fixture", "--commit-package"]));
        Console.WriteLine($"Package source checks passed: {passed}");
    }
}
