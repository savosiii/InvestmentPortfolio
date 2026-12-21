// Назначение: Создаёт контекст базы данных для инструментов Entity Framework.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace InvestmentPortfolio.Data;

public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<InvestmentDbContext>
{
    public InvestmentDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<InvestmentDbContext>()
            .UseSqlite("Data Source=portfolio-design.db")
            .Options;

        return new InvestmentDbContext(options);
    }
}
