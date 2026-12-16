using Xunit;

// Every test class boots a real host (WebApplicationFactory) against its own PostgreSQL
// database. Building several hosts at the same time is not supported by the test host
// infrastructure and deadlocks, so collections run one after another. Each class still gets
// an isolated database, which keeps the tests independent without needing shared state.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
