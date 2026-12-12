using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using SpendWise.Infrastructure.Persistence;
using Npgsql;
using SpendWise.Domain.Entities;
using SpendWise.Domain.Enums;
using SpendWise.Domain.ValueObjects;
using SpendWise.Application.Common.Exceptions;

namespace SpendWise.Infrastructure.Tests
{
    public class DatabaseMigrationTests
    {
        [Fact]
        public async Task Should_Connect_To_Test_Database()
        {
            var configuration = new ConfigurationBuilder()
                .AddUserSecrets<DatabaseMigrationTests>()
                .AddEnvironmentVariables()
                .Build();
            var connectionString =
                configuration.GetConnectionString("TestConnection");
            await using var connection =
                new NpgsqlConnection(connectionString);
            await connection.OpenAsync();


            Assert.Equal(System.Data.ConnectionState.Open,
                connection.State);
        }

        [Fact]
        public async Task Should_Connect_To_Test_Database_Using_ApplicationDbContext()
        {
            var configuration = new ConfigurationBuilder()
                .AddUserSecrets<DatabaseMigrationTests>()
                .AddEnvironmentVariables()
                .Build();
            var connectionString =
                configuration.GetConnectionString("TestConnection");
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(connectionString)
                .Options;
            await using var dbContext = new ApplicationDbContext(options);

            Assert.True(await dbContext.Database.CanConnectAsync());
        }

        [Fact]
        public async Task Should_Apply_Migrations_To_Test_Database()
        {
            var configuration = new ConfigurationBuilder()
                .AddUserSecrets<DatabaseMigrationTests>()
                .AddEnvironmentVariables()
                .Build();

            var connectionString =
                configuration.GetConnectionString("TestConnection");

            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(connectionString)
                .Options;

            await using var dbContext = new ApplicationDbContext(options);

            await dbContext.Database.MigrateAsync();

        }

    }
}
