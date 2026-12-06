using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SpendWise.Application.Common.Exceptions;
using SpendWise.Domain.Entities;
using SpendWise.Domain.Enums;
using SpendWise.Domain.ValueObjects;
using SpendWise.Infrastructure.Persistence;


namespace SpendWise.Infrastructure.Tests
{
    public class AccountConcurrencyTests
    {
        [Fact]
        public async Task Should_Throw_ConcurrencyConflict_When_Two_request_Withdraw_Simultaneously()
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

            var user = new User(
                Guid.NewGuid(),
                "FirstNameTest",
                "LastNameTest");

            var account = new Account(
                user.Id,
                "AccountTestConcurrency",
                AccountType.Chequing,
                new Money(100, new Currency("USD"))
                );

            await using (var setupContext = new ApplicationDbContext(options))
            {
                await setupContext.Database.MigrateAsync();

                setupContext.DomainUsers.Add(user);
                setupContext.Accounts.Add(account);
                await setupContext.SaveChangesAsync();
            }

            await using var setupContextA = new ApplicationDbContext(options);
            await using var setupContextB = new ApplicationDbContext(options);

            var accountA = await setupContextA.Accounts
                .SingleAsync(a => a.Id == account.Id);

            var accountB = await setupContextB.Accounts
                .SingleAsync(a => a.Id == account.Id);

            var withdraw = new Money(80, new Currency("USD"));

            accountA.Withdraw(withdraw);
            accountB.Withdraw(withdraw);

            await setupContextA.SaveChangesAsync();

            await Assert.ThrowsAsync<ConcurrencyConflictException>(
                () => setupContextB.SaveChangesAsync());

            await using var verificationContext = new ApplicationDbContext(options);

            var finalAccount = await verificationContext.Accounts
                .SingleAsync(a => a.Id == account.Id);

            Assert.Equal(20m, finalAccount.Balance.Amount);
        }
    }
}
