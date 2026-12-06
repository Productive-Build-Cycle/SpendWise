using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

//Disabled test parallelization to prevent database operations from running
//while migrations are being applied to the shared test database