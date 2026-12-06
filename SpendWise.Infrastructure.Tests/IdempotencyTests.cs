using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SpendWise.Application.Common.Idempotency;
using SpendWise.Application.Interfaces;
using SpendWise.Domain.Entities;
using SpendWise.Infrastructure.Persistence;
using SpendWise.Infrastructure.Persistence.Repositories;

namespace SpendWise.Infrastructure.Tests
{
    public class IdempotencyTests
    {
        [Fact]
        public async Task Should_Rollback_IdempotencyRecord_When_Request_Fails()
        {
            var configuration = new ConfigurationBuilder()
                .AddUserSecrets<DatabaseMigrationTests>()
                .AddEnvironmentVariables()
                .Build();
            var connectionString = configuration.GetConnectionString("TestConnection");

            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(connectionString)
                .Options;

            var user = new User(
                Guid.NewGuid(),
                "FirstNameTest",
                "LastNameTest");

            var idempotencyKey = Guid.NewGuid().ToString();
            var requestHash = "TestRequestHash";
            await using (var setupContext = new ApplicationDbContext(options))
            {
                await setupContext.Database.MigrateAsync();
                setupContext.DomainUsers.Add(user);
                await setupContext.SaveChangesAsync();
            }
            //simulate a failed request
            await using (var context = new ApplicationDbContext(options))
            {
                var repository = new IdempotencyRequestRepository(context);
                var service = new IdempotencyService(context, repository);
                var transactionManager = new EfTransactionManager(context);

                await Assert.ThrowsAsync<InvalidOperationException>(
                    () => transactionManager.ExecuteAsync(async ct =>
                    {
                        var result = await service.StartOrGetAsync(
                            user.Id,
                            idempotencyKey,
                            requestHash,
                            ct);

                        Assert.Equal(
                            IdempotencyRequestState.New,
                            result.State);

                        throw new InvalidOperationException(
                            "Simulated request failure.");
                    }));
            }
            // Verify  the failed request was rolled back
            await using (var verificationContext =
                new ApplicationDbContext(options))
            {
                var requestExists = await verificationContext.IdempotencyRequests
                    .AnyAsync(i => i.UserId == user.Id &&
                    i.Key == idempotencyKey);

                Assert.False(requestExists);
            }
            // Second attempt: Retry using the same key
            await using (var retryContext = new ApplicationDbContext(options))
            {
                var repository = new IdempotencyRequestRepository(retryContext);
                var service = new IdempotencyService(retryContext, repository);
                var transactionManager = new EfTransactionManager(retryContext);

                IdempotencyRequestState? retryState = null;
                await transactionManager.ExecuteAsync(async ct =>
                {
                    var result = await service.StartOrGetAsync(
                        user.Id,
                        idempotencyKey,
                        requestHash,
                        ct);

                    retryState = result.State;

                    await service.CompleteRequestAsync(
                        user.Id,
                        idempotencyKey,
                        "{}",
                        200,
                        ct);
                });
                Assert.Equal(IdempotencyRequestState.New, retryState);
            }
        }

        [Fact]
        public async Task Should_Rollback_IdempotencyRecord_When_Transaction_Is_Disposed_Without_Commit()
        {
            var configuration = new ConfigurationBuilder()
                .AddUserSecrets<DatabaseMigrationTests>()
                .AddEnvironmentVariables()
                .Build();
            var connectionString = configuration.GetConnectionString("TestConnection");

            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(connectionString)
                .Options;

            var user = new User(
                Guid.NewGuid(),
                "FirstNameTest",
                "LastNameTest");

            var idempotencyKey = Guid.NewGuid().ToString();
            var requestHash = "TestRequestHash";

            await using (var setupContext = new ApplicationDbContext(options))
            {
                await setupContext.Database.MigrateAsync();
                setupContext.DomainUsers.Add(user);
                await setupContext.SaveChangesAsync();
            }
            // Start a database transaction & create an InProgress record
            await using (var context = new ApplicationDbContext(options))
            {
                await using var transaction = await context.Database.BeginTransactionAsync();

                var repository = new IdempotencyRequestRepository(context);
                var service = new IdempotencyService(context, repository);

                var result = await service.StartOrGetAsync(
                    user.Id,
                    idempotencyKey,
                    requestHash);

                Assert.Equal(IdempotencyRequestState.New, result.State);
                // SaveChanges happens inside StartOrGetAsync
                // The transaction is intentionally not committed
            }
            // Verify that the uncommitted record does not exist
            await using var retryContext = new ApplicationDbContext(options);
            var retryRepository = new IdempotencyRequestRepository(retryContext);
            var retryService = new IdempotencyService(retryContext, retryRepository);
            var retryTransactionManager = new EfTransactionManager(retryContext);

            IdempotencyRequestState retryState = default;

            await retryTransactionManager.ExecuteAsync(async ct =>
            {
                var result = await retryService.StartOrGetAsync(
                    user.Id,
                    idempotencyKey,
                    requestHash,
                    ct);
                retryState = result.State;

                await retryService.CompleteRequestAsync(
                    user.Id,
                    idempotencyKey,
                    "{}",
                    200,
                    ct);
            });
            Assert.Equal(IdempotencyRequestState.New, retryState);
        }
        [Fact]
        public async Task Should_Return_Previous_Response_When_Same_Request_Is_Sent_Again()
        {
            var configuration = new ConfigurationBuilder()
                .AddUserSecrets<DatabaseMigrationTests>()
                .AddEnvironmentVariables()
                .Build();

            var connectionString = configuration.GetConnectionString("TestConnection");
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(connectionString)
                .Options;

            var user = new User(
                Guid.NewGuid(),
                "FirstNameTest",
                "LastNameTest");

            var idempotencyKey = Guid.NewGuid().ToString();
            var requestHash = "TestRequestHash";
            var expectedResponse = "{\"accountId\":\"test-account\"}";

            await using (var setupContext = new ApplicationDbContext(options))
            {
                await setupContext.Database.MigrateAsync();
                setupContext.DomainUsers.Add(user);
                await setupContext.SaveChangesAsync();
            }
            //  request1: Start and complete successfully
            await using (var context = new ApplicationDbContext(options))
            {
                var repository = new IdempotencyRequestRepository(context);
                var service = new IdempotencyService(context, repository);
                var transactionManager = new EfTransactionManager(context);

                await transactionManager.ExecuteAsync(async ct =>
                {
                    var result = await service.StartOrGetAsync(
                        user.Id,
                        idempotencyKey,
                        requestHash,
                        ct);
                    Assert.Equal(IdempotencyRequestState.New, result.State);

                    await service.CompleteRequestAsync(
                        user.Id,
                        idempotencyKey,
                        expectedResponse,
                        200,
                        ct);
                });
            }
            //  request2: Reuse the same key
            await using (var retryContext = new ApplicationDbContext(options))
            {
                var repository = new IdempotencyRequestRepository(retryContext);
                var service = new IdempotencyService(retryContext, repository);

                var result = await service.StartOrGetAsync(
                    user.Id,
                    idempotencyKey,
                    requestHash);

                Assert.Equal(IdempotencyRequestState.Completed, result.State);
                Assert.Equal(expectedResponse, result.ResponseBody);
                Assert.Equal(200, result.HttpStatusCode);
            }
        }
    }

}

