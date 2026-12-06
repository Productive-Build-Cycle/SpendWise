using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SpendWise.Application.Common.Exceptions;
using SpendWise.Application.Interfaces;
using SpendWise.Domain.Common;
using SpendWise.Domain.Entities;
using SpendWise.Infrastructure.Authentication.RefreshTokens;
using SpendWise.Infrastructure.Identity;


namespace SpendWise.Infrastructure.Persistence;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>, IApplicationDbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
    {
    }

    public DbSet<User> DomainUsers => Set<User>();
    public DbSet<RefreshTokenEntity> RefreshTokens => Set<RefreshTokenEntity>();

    public DbSet<Account> Accounts => Set<Account>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<Budget> Budgets => Set<Budget>();

    public DbSet<FinancialGoal> FinancialGoals => Set<FinancialGoal>();

    public DbSet<GoalContribution> GoalContributions => Set<GoalContribution>();

    public DbSet<GoalContributionRelease> GoalContributionReleases => Set<GoalContributionRelease>();

    public DbSet<Transactions> Transactions => Set<Transactions>();
    public DbSet<RecurringTransaction> RecurringTransactions => Set<RecurringTransaction>();

    public DbSet<IdempotencyRequest> IdempotencyRequests => Set<IdempotencyRequest>();


    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        SetAuditTimestamps();
        try
        {
            return await base.SaveChangesAsync(
            acceptAllChangesOnSuccess, cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyConflictException(
                "The record was modified by another request ," +
                "please refresh and try again", ex);
        }
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        SetAuditTimestamps();
        try
        {
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyConflictException(
                "he record was modified by another request ," +
                "lease refresh and try again", ex);
        }

    }

    private void SetAuditTimestamps()
    {
        var now = DateTime.UtcNow;

        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Property<DateTime>(nameof(BaseEntity.CreatedAtUtc)).CurrentValue = now;
                    entry.Property<DateTime?>(nameof(BaseEntity.UpdatedAtUtc)).CurrentValue = null;
                    break;

                case EntityState.Modified:
                    entry.Property<Guid>(nameof(BaseEntity.Id)).IsModified = false;
                    entry.Property<DateTime>(nameof(BaseEntity.CreatedAtUtc)).IsModified = false;

                    var updatedAt = entry.Property<DateTime?>(nameof(BaseEntity.UpdatedAtUtc));

                    updatedAt.CurrentValue = now;
                    updatedAt.IsModified = true;
                    break;
            }
        }
    }
}