using ReportJobs.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace ReportJobs.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Sale> Sales => Set<Sale>();
    public DbSet<ReportRequest> ReportRequests => Set<ReportRequest>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<Sale>(e =>
        {
            e.Property(s => s.ProductName).HasMaxLength(200);
            e.Property(s => s.Amount).HasColumnType("decimal(18,2)");
        });

        builder.Entity<ReportRequest>(e =>
        {
            e.Property(r => r.ReportType).HasConversion<string>().HasMaxLength(20);
            e.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(r => r.ErrorMessage).HasMaxLength(1000);
            e.Property(r => r.ResultSummary).HasMaxLength(2000);
            e.Property(r => r.ExportBlobName).HasMaxLength(200);
        });
    }
}
