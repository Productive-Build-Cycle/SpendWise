using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SpendWise.Application;
using SpendWise.Application.Common.Idempotency;
using SpendWise.Application.Features.Commands.Accounts.Create;
using SpendWise.Application.Interfaces;
using SpendWise.Domain.Entities;
using SpendWise.Domain.Enums;
using SpendWise.Infrastructure.Persistence;
using SpendWise.Infrastructure.Persistence.Repositories;
using System.Runtime.Intrinsics.Arm;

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

        [Fact]
        public async Task Should_Rollback_Account_And_IdempotencyRecord_When_Completion_Fails_And_Allow_Retry()
        {
            var configuration = new ConfigurationBuilder()
                .AddUserSecrets<DatabaseMigrationTests>()
                .AddEnvironmentVariables()
                .Build();
            var connectionString = configuration.GetConnectionString("TestConnection");

            Assert.False(string.IsNullOrWhiteSpace(connectionString));

            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(connectionString)
                .Options;

            // Create a test user
            var user = new User(
                Guid.NewGuid(),
                "FirstNameTest",
                "LastNameTest");

            // Save the user before creating an account
            await using (var setupContext = new ApplicationDbContext(options))
            {
                await setupContext.Database.MigrateAsync();
                setupContext.DomainUsers.Add(user);
                await setupContext.SaveChangesAsync();
            }

            var services = new ServiceCollection();
            services.AddLogging();
            services.AddApplication(configuration);

            services.AddDbContext<ApplicationDbContext>(
                options => options.UseNpgsql(connectionString));

            services.AddScoped<IApplicationDbContext>(
                sp => sp.GetRequiredService<ApplicationDbContext>());

            services.AddSingleton<ICurrentUser>(
                new TestCurrentUser(user.Id));

            services.AddScoped<ITransactionManager, EfTransactionManager>();

            services.AddScoped<IAccountRepository, AccountRepository>();

            services.AddScoped<IIdempotencyRequestRepository, IdempotencyRequestRepository>();

            services.AddScoped<IdempotencyService>();

            // Simulate failure only once
            services.AddSingleton<FailOnceController>();
            services.AddScoped<IIdempotencyService>(sp =>
            new FailOnceIdempotencyService(
                sp.GetRequiredService<IdempotencyService>(),
                sp.GetRequiredService<FailOnceController>()));

            using var serviceProvider = services.BuildServiceProvider();

            var idempotencyKey = Guid.NewGuid().ToString();

            var command = new CreateAccountCommand(
                AccountName: "Test Account",
                AccountType: "Chequing",
                OpeningBalance: 100m,
                CreditLimit: null,
                IdempotencyKey: idempotencyKey);

            // request1: simulate failure during idempotency completion
            using (var firstRequestScope = serviceProvider.CreateScope())
            {
                var sender = firstRequestScope.ServiceProvider
                    .GetRequiredService<ISender>();

                var exception = await Assert.ThrowsAsync<InvalidOperationException>(
                    () => sender.Send(command));

                Assert.Equal("Simulated failure before completing idempotency.",
                    exception.Message);
            }
            // Verify that both changes were rolled back
            await using (var verificationContext = new ApplicationDbContext(options))
            {
                var accountExists = await verificationContext.Accounts
                    .AnyAsync(a => a.UserId == user.Id &&
                    a.AccountName == "Test Account");

                var idempotencyRecordExists = await verificationContext.IdempotencyRequests
                    .AnyAsync(i => i.UserId == user.Id &&
                    i.Key == idempotencyKey);

                Assert.False(accountExists);
                Assert.False(idempotencyRecordExists);
            }
            //  request2: retry using the same command and idempotency key
            Guid accountId;
            using (var retryScope = serviceProvider.CreateScope())
            {
                var sender = retryScope.ServiceProvider
                    .GetRequiredService<ISender>();

                accountId = await sender.Send(command);
            }
            //account creation succeeded
            Assert.NotEqual(Guid.Empty, accountId);

            // Verify that the retry successfully committed both records
            await using (var finalContext = new ApplicationDbContext(options))
            {
                var accountCount = await finalContext.Accounts
                    .CountAsync(a => a.UserId == user.Id &&
                    a.AccountName == "Test Account");

                var accountExists = await finalContext.Accounts
                    .AnyAsync(a => a.Id == accountId && a.UserId == user.Id);
                Assert.True(accountExists);

                var idempotencyRequest = await finalContext.IdempotencyRequests
                    .SingleOrDefaultAsync(i => i.UserId == user.Id &&
                    i.Key == idempotencyKey);

                Assert.Equal(1, accountCount);
                Assert.NotNull(idempotencyRequest);
                Assert.Equal(IdempotencyStatus.Completed, idempotencyRequest.Status);
                Assert.Equal(200, idempotencyRequest.HttpStatusCode);
            }
        }

        //Tests that a handler failure rolls back the InProgress idempotency record
        //and allows the same Idempotency Key to be retried successfully.
        [Fact]
        public async Task Should_Rollback_IdempotencyRecord_When_Handler_Fails_And_Allow_Retry()
        {
            var configuration = new ConfigurationBuilder()
                .AddUserSecrets<DatabaseMigrationTests>()
                .AddEnvironmentVariables()
                .Build();

            var connectionString = configuration.GetConnectionString("TestConnection");

            Assert.False(string.IsNullOrWhiteSpace(connectionString));

            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(connectionString)
                .Options;

            var user = new User(Guid.NewGuid(), "FirstNameTest", "LastNameTest");

            await using (var setupContext = new ApplicationDbContext(options))
            {
                await setupContext.Database.MigrateAsync();
                setupContext.DomainUsers.Add(user);
                await setupContext.SaveChangesAsync();
            }
            var services = new ServiceCollection();

            services.AddLogging();
            services.AddApplication(configuration);
            services.AddDbContext<ApplicationDbContext>(
                options => options.UseNpgsql(connectionString));

            services.AddScoped<IApplicationDbContext>(
                sp => sp.GetRequiredService<ApplicationDbContext>());

            services.AddSingleton<ICurrentUser>(new TestCurrentUser(user.Id));
            services.AddScoped<ITransactionManager, EfTransactionManager>();

            // Simulate a repository failure only once
            services.AddSingleton<FailOnceController>();
            services.AddScoped<AccountRepository>();
            services.AddScoped<IAccountRepository>(sp =>
            new FailOnceAccountRepository(
                sp.GetRequiredService<AccountRepository>(),
                sp.GetRequiredService<FailOnceController>()));

            services.AddScoped<IIdempotencyRequestRepository, IdempotencyRequestRepository>();
            services.AddScoped<IdempotencyService>();

            services.AddScoped<IIdempotencyService>(
                sp => sp.GetRequiredService<IdempotencyService>());

            using var serviceProvider = services.BuildServiceProvider();

            var idempotencyKey = Guid.NewGuid().ToString();

            var command = new CreateAccountCommand(
                AccountName: "Test Account",
                AccountType: "Chequing",
                OpeningBalance: 100m,
                CreditLimit: null,
                IdempotencyKey: idempotencyKey);

            // First request: simulate a failure inside the handler
            using (var firstScope = serviceProvider.CreateScope())
            {
                var sender = firstScope.ServiceProvider.GetRequiredService<ISender>();
                var exception = await Assert.ThrowsAsync<InvalidOperationException>(
                    () => sender.Send(command));

                Assert.Equal(
                    "Simulated failure inside CreateAccountCommandHandler.",
                    exception.Message);
            }

            // Verify that both changes were rolled back
            await using (var verificationContext = new ApplicationDbContext(options))
            {
                var accountExists = await verificationContext.Accounts
                    .AnyAsync(a => a.UserId == user.Id &&
                    a.AccountName == "Test Account");

                var idempotencyRecordExists = await verificationContext.IdempotencyRequests
                    .AnyAsync(i => i.UserId == user.Id &&
                    i.Key == idempotencyKey);

                Assert.False(accountExists);
                Assert.False(idempotencyRecordExists);
            }

            // Second request: retry using the same Idempotency Key
            Guid accountId;
            using (var retryScope = serviceProvider.CreateScope())
            {
                var sender = retryScope.ServiceProvider.GetRequiredService<ISender>();
                accountId = await sender.Send(command);
            }

            // Verify successful retry
            await using (var finalContext = new ApplicationDbContext(options))
            {
                Assert.NotEqual(Guid.Empty, accountId);
                var accountCount = await finalContext.Accounts
                    .CountAsync(a => a.UserId == user.Id &&
                    a.AccountName == "Test Account");

                var accountExists = await finalContext.Accounts
                    .AnyAsync(a => a.Id == accountId && a.UserId == user.Id);

                var idempotencyRecord = await finalContext.IdempotencyRequests
                    .SingleOrDefaultAsync(i => i.UserId == user.Id &&
                    i.Key == idempotencyKey);

                Assert.Equal(1, accountCount);
                Assert.True(accountExists);
                Assert.NotNull(idempotencyRecord);
                Assert.Equal(IdempotencyStatus.Completed, idempotencyRecord.Status);
                Assert.Equal(200, idempotencyRecord.HttpStatusCode);
            }
        }

        //this handler ensures simulated failure happens only once 
        private sealed class FailOnceController
        {
            public bool ShouldFail { get; set; } = true;
        }
        //this handler simulates a failure during idempotency completion for testing
        private sealed class FailOnceIdempotencyService : IIdempotencyService
        {
            private readonly IIdempotencyService _actualIdempotencyService;
            private readonly FailOnceController _controller;

            public FailOnceIdempotencyService(
                IIdempotencyService actualIdempotencyService,
                FailOnceController failOnceController)
            {
                _actualIdempotencyService = actualIdempotencyService;
                _controller = failOnceController;
            }
            public Task<IdempotencyResult> StartOrGetAsync(
                Guid userId,
                string key,
                string requestHash,
                CancellationToken cancellationToken = default)
            {
                return _actualIdempotencyService.StartOrGetAsync(
                    userId,
                    key,
                    requestHash,
                    cancellationToken);
            }

            public async Task CompleteRequestAsync(
                Guid userId,
                string key,
                string responseBody,
                int httpStatusCode,
                CancellationToken cancellationToken = default)
            {
                if (_controller.ShouldFail)
                {
                    _controller.ShouldFail = false;

                    throw new InvalidOperationException(
                        "Simulated failure before completing idempotency.");
                }
                await _actualIdempotencyService.CompleteRequestAsync(
                    userId,
                    key,
                    responseBody,
                    httpStatusCode,
                    cancellationToken);
            }
        }
        // end of simulating a failure during idempotency completion for testing

        //which user is creating the account
        private sealed class TestCurrentUser : ICurrentUser
        {
            public Guid UserId { get; }
            public TestCurrentUser(Guid userId)
            {
                UserId = userId;
            }
        }

        //this handler simulates a one-time repository failure during CreateAccountCommandHandler execution
        private sealed class FailOnceAccountRepository : IAccountRepository
        {
            private readonly IAccountRepository _actualRepository;
            private readonly FailOnceController _controller;
            public FailOnceAccountRepository(
                IAccountRepository actualRepository,
                FailOnceController controller)
            {
                _actualRepository = actualRepository;
                _controller = controller;
            }
            public void Add(Account account)
            {
                if (_controller.ShouldFail)
                {
                    _controller.ShouldFail = false;

                    throw new InvalidOperationException(
                        "Simulated failure inside CreateAccountCommandHandler.");
                }
                _actualRepository.Add(account);
            }
            public Task<IReadOnlyList<Account>> ListByUserIdAsync(
                Guid userId, CancellationToken cancellationToken = default)
                 => _actualRepository.ListByUserIdAsync(userId, cancellationToken);

            public Task<Account?> FindByIdForUserAsync(
                Guid accountId, Guid userId, CancellationToken cancellationToken = default)
                => _actualRepository.FindByIdForUserAsync(accountId, userId, cancellationToken);

            public Task<Account?> FindByIdForUserReadOnlyAsync(
                 Guid accountId, Guid userId, CancellationToken cancellationToken = default)
                => _actualRepository.FindByIdForUserReadOnlyAsync(accountId, userId, cancellationToken);

            public Task<bool> HasReferencesAsync(
                 Guid accountId, CancellationToken cancellationToken = default)
                => _actualRepository.HasReferencesAsync(accountId, cancellationToken);

            public void Remove(Account account)
                => _actualRepository.Remove(account);
        }

    }

}

