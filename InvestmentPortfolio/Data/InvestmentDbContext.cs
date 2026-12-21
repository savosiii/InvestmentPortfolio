// Назначение: Контекст Entity Framework для моделей и таблиц базы данных.
using InvestmentPortfolio.Models;
using Microsoft.EntityFrameworkCore;

namespace InvestmentPortfolio.Data;

public class InvestmentDbContext(DbContextOptions<InvestmentDbContext> options) : DbContext(options)
{
    public DbSet<Asset> Assets => Set<Asset>();

    public DbSet<InvestmentTransaction> Transactions => Set<InvestmentTransaction>();

    public DbSet<User> Users => Set<User>();

    public DbSet<PortfolioTarget> PortfolioTargets => Set<PortfolioTarget>();

    public DbSet<ExchangeOrder> ExchangeOrders => Set<ExchangeOrder>();

    public decimal GetAvailableQuantity(int userId, int assetId)
    {
        var operations = Transactions
            .AsNoTracking()
            .Where(transaction => transaction.UserId == userId && transaction.AssetId == assetId)
            .Select(transaction => new { transaction.Type, transaction.Quantity })
            .ToList();

        return operations.Sum(transaction => transaction.Type == TransactionType.Buy
            ? transaction.Quantity
            : -transaction.Quantity);
    }

    public decimal GetReservedQuantity(int userId, int assetId, int? excludedOrderId = null)
    {
        return ExchangeOrders
            .Where(order => order.UserId == userId
                && order.AssetId == assetId
                && order.Side == OrderSide.Sell
                && (order.Status == OrderStatus.Open || order.Status == OrderStatus.PartiallyFilled)
                && (!excludedOrderId.HasValue || order.Id != excludedOrderId.Value))
            .Select(order => order.RemainingQuantity)
            .AsEnumerable()
            .Sum();
    }

    public decimal GetTradableQuantity(int userId, int assetId, int? excludedOrderId = null) =>
        // Количество для новой сделки — фактический остаток минус объём активных заявок на продажу.
        GetAvailableQuantity(userId, assetId) - GetReservedQuantity(userId, assetId, excludedOrderId);

    public decimal GetAvailableCash(int userId, int? excludedOrderId = null)
    {
        var balance = Users.Where(user => user.Id == userId).Select(user => user.CashBalance).Single();
        // Для лимитной покупки резервируется остаток стоимости и комиссии; исполненная часть уже списана с баланса.
        var reserved = ExchangeOrders
            .Where(order => order.UserId == userId
                && order.Side == OrderSide.Buy
                && order.Type == OrderType.Limit
                && (order.Status == OrderStatus.Open || order.Status == OrderStatus.PartiallyFilled)
                && (!excludedOrderId.HasValue || order.Id != excludedOrderId.Value))
            .AsEnumerable()
            .Sum(ExchangeRules.GetReservedCash);
        return balance - reserved;
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(user => user.Id);
            entity.HasIndex(user => user.NormalizedUsername).IsUnique();
            entity.Property(user => user.Username).HasMaxLength(30).IsRequired();
            entity.Property(user => user.NormalizedUsername).HasMaxLength(30).IsRequired();
            entity.Property(user => user.PasswordHash).IsRequired();
            entity.Property(user => user.PasswordSalt).IsRequired();
            entity.Property(user => user.CreatedAt).IsRequired();
            entity.Property(user => user.CashBalance).HasPrecision(18, 6).HasDefaultValue(1_000_000m);
        });

        modelBuilder.Entity<Asset>(entity =>
        {
            entity.HasKey(asset => asset.Id);
            entity.HasIndex(asset => asset.Ticker).IsUnique();
            entity.Property(asset => asset.Ticker).HasMaxLength(20).IsRequired();
            entity.Property(asset => asset.Name).HasMaxLength(150).IsRequired();
            entity.Property(asset => asset.Currency).HasMaxLength(3).IsRequired();
            entity.Property(asset => asset.CurrentPrice).HasPrecision(18, 6);
            entity.Property(asset => asset.Type).HasConversion<string>().HasMaxLength(30);
        });

        modelBuilder.Entity<InvestmentTransaction>(entity =>
        {
            entity.HasKey(transaction => transaction.Id);
            entity.Property(transaction => transaction.Date).IsRequired();
            entity.Property(transaction => transaction.Quantity).HasPrecision(18, 6);
            entity.Property(transaction => transaction.Price).HasPrecision(18, 6);
            entity.Property(transaction => transaction.Commission).HasPrecision(18, 6);
            entity.Property(transaction => transaction.Comment).HasMaxLength(1000).IsRequired();
            entity.Property(transaction => transaction.Type).HasConversion<string>().HasMaxLength(10);
            entity.HasOne(transaction => transaction.Asset)
                .WithMany(asset => asset.Transactions)
                .HasForeignKey(transaction => transaction.AssetId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(transaction => transaction.User)
                .WithMany(user => user.Transactions)
                .HasForeignKey(transaction => transaction.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(transaction => transaction.CounterpartyUser)
                .WithMany()
                .HasForeignKey(transaction => transaction.CounterpartyUserId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(transaction => transaction.TradeGroupId);
            entity.HasOne(transaction => transaction.Order)
                .WithMany(order => order.Transactions)
                .HasForeignKey(transaction => transaction.OrderId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ExchangeOrder>(entity =>
        {
            entity.HasKey(order => order.Id);
            entity.Property(order => order.Quantity).HasPrecision(18, 6);
            entity.Property(order => order.RemainingQuantity).HasPrecision(18, 6);
            entity.Property(order => order.LimitPrice).HasPrecision(18, 6);
            entity.Property(order => order.ExecutedValue).HasPrecision(18, 6);
            entity.Property(order => order.CommissionPaid).HasPrecision(18, 6);
            entity.Property(order => order.CreatedAt).IsRequired();
            entity.Property(order => order.Side).HasConversion<string>().HasMaxLength(10);
            entity.Property(order => order.Type).HasConversion<string>().HasMaxLength(10);
            entity.Property(order => order.Status).HasConversion<string>().HasMaxLength(20);
            entity.HasOne(order => order.User)
                .WithMany()
                .HasForeignKey(order => order.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(order => order.Asset)
                .WithMany()
                .HasForeignKey(order => order.AssetId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(order => new { order.AssetId, order.Side, order.Status, order.CreatedAt });
        });

        modelBuilder.Entity<PortfolioTarget>(entity =>
        {
            entity.HasKey(target => target.Id);
            entity.HasIndex(target => new { target.UserId, target.AssetId }).IsUnique();
            entity.Property(target => target.TargetAllocationPercent).HasPrecision(5, 2);
            entity.HasOne(target => target.User)
                .WithMany()
                .HasForeignKey(target => target.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(target => target.Asset)
                .WithMany()
                .HasForeignKey(target => target.AssetId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
