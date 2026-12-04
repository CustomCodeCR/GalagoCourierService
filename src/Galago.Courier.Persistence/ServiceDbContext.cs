using Galago.Courier.Domain;
using Microsoft.EntityFrameworkCore;

namespace Galago.Courier.Persistence;
public sealed class ServiceDbContext(DbContextOptions<ServiceDbContext> options) : DbContext(options)
{
    public DbSet<MiamiLocker> MiamiLockers => Set<MiamiLocker>();
    public DbSet<OutboxEvent> Outbox => Set<OutboxEvent>();
    public DbSet<InboxEvent> Inbox => Set<InboxEvent>();
    protected override void OnModelCreating(ModelBuilder model) => Configure(model);
    public static void Configure(ModelBuilder model)
    {
        model.HasDefaultSchema("courier");
        var locker = model.Entity<MiamiLocker>();
        locker.ToTable("miami_lockers"); locker.HasKey(x => x.Id);
        locker.Ignore(x => x.LockerNumber);
        locker.Property(x => x.Number).ValueGeneratedNever().HasAnnotation("Npgsql:ValueGenerationStrategy", Npgsql.EntityFrameworkCore.PostgreSQL.Metadata.NpgsqlValueGenerationStrategy.None);
        locker.HasIndex(x => x.Number).IsUnique().HasFilter("\"HistoricalCode\" IS NULL");
        locker.HasIndex(x => x.Identification).IsUnique().HasFilter("\"HistoricalCode\" IS NULL AND \"Identification\" <> ''");
        locker.HasIndex(x => x.HistoricalCode).IsUnique();
        locker.HasIndex(x => x.HaciendaNextAttemptAtUtc);
        locker.Property(x => x.HistoricalCode).HasMaxLength(32);
        locker.Property(x => x.HaciendaStatus).HasMaxLength(20);
        locker.Property(x => x.Revision).IsConcurrencyToken();
        locker.Property(x => x.SjoAccountNumber).HasMaxLength(32);
        locker.Property(x => x.Identification).HasMaxLength(64);
        locker.Property(x => x.Executive).HasMaxLength(200);
        locker.Property(x => x.Name).HasMaxLength(200);
        locker.Property(x => x.Email).HasMaxLength(254);
        locker.Property(x => x.Phone).HasMaxLength(40);
        locker.Property(x => x.Address1USA).HasMaxLength(200);
        locker.Property(x => x.Address2USA).HasMaxLength(200);
        locker.Property(x => x.PhoneUSA).HasMaxLength(40);
        locker.Property(x => x.PostalCodeUSA).HasMaxLength(12);
        var outbox = model.Entity<OutboxEvent>(); outbox.ToTable("outbox"); outbox.HasKey(x => x.Id);
        outbox.Property(x => x.PayloadJson).HasColumnType("jsonb");
        outbox.HasIndex(x => new { x.PublishedAtUtc, x.NextAttemptAtUtc });
        var inbox = model.Entity<InboxEvent>(); inbox.ToTable("inbox"); inbox.HasKey(x => x.EventId);
    }
}
