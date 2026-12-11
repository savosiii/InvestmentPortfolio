using InvestmentPortfolio.Models;
using Microsoft.EntityFrameworkCore;

namespace InvestmentPortfolio.Data;

public class InvestmentDbContext(DbContextOptions<InvestmentDbContext> options) : DbContext(options)
{
    public DbSet<Asset> Assets => Set<Asset>();

    public DbSet<InvestmentTransaction> Transactions => Set<InvestmentTransaction>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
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
            entity.Property(transaction => transaction.Type).HasConversion<string>().HasMaxLength(10);
            entity.HasOne(transaction => transaction.Asset)
                .WithMany(asset => asset.Transactions)
                .HasForeignKey(transaction => transaction.AssetId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
