// Run from the repository root. All writes and transaction callbacks are simulated.
ValidationChecks.Run();
PackageCsvChecks.Run();
PackageArchiveChecks.Run();
PackageSourceChecks.Run();
await GuardChecks.Run();
await FixtureChecks.Run();
await CopyChecks.Run();
Console.WriteLine("All offline transfer checks passed.");
