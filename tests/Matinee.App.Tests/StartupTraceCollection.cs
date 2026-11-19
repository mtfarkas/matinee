namespace Matinee.App.Tests;

/// <summary>Tests that read the process-wide <c>StartupTrace</c> (its marks and its HomeInteractive event). Any Home
/// view another test shows raises that event, so this collection runs on its own, after the parallel ones.</summary>
[CollectionDefinition(nameof(StartupTraceTests), DisableParallelization = true)]
public sealed class StartupTraceCollection;
