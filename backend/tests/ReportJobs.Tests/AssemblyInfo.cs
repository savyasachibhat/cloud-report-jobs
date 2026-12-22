using Xunit;

// Every integration test class here spins up its own full Hangfire in-memory server (a real
// background worker thread, real polling), not a mock - that's the point (see
// CustomWebApplicationFactory). xUnit runs different test classes' collections in parallel by
// default, which means every Hangfire worker across every test class competes for the same CPU
// threads at once. In isolation, a report completes in well under a second; under that
// contention, it reliably took 20+ seconds and occasionally timed out outright (found while
// adding ReportExportTests - confirmed by running the new class alone vs. the full suite side
// by side, not assumed). Running everything sequentially instead removes the contention
// entirely rather than papering over it with an ever-larger timeout.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
