using BuildingBlocks.Testing.Containers;

// One PostgreSQL container shared by all integration tests in this assembly (each test class gets its own database).
[assembly: AssemblyFixture(typeof(PostgresContainerFixture))]
