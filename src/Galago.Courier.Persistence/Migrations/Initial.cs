using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Galago.Courier.Persistence.Migrations;
[DbContext(typeof(ServiceDbContext))]
[Migration("20261203000100_Initial")]
public sealed class Initial : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
CREATE SCHEMA IF NOT EXISTS courier;
CREATE TABLE courier.miami_lockers (
 "Id" uuid PRIMARY KEY, "Number" bigint GENERATED ALWAYS AS IDENTITY UNIQUE,
 "Identification" varchar(12) NOT NULL UNIQUE, "Executive" varchar(200) NOT NULL,
 "Name" varchar(200) NOT NULL, "Email" varchar(254) NOT NULL, "Phone" varchar(40) NOT NULL,
 "Address1USA" varchar(200) NOT NULL, "Address2USA" varchar(200) NOT NULL,
 "PhoneUSA" varchar(40) NOT NULL, "CityUSA" text NOT NULL, "StateUSA" text NOT NULL,
 "PostalCodeUSA" varchar(12) NOT NULL, "CreatedAtUtc" timestamptz NOT NULL,
 "CreatedBy" text NOT NULL, "UpdatedAtUtc" timestamptz NULL, "UpdatedBy" text NULL,
 "Revision" bigint NOT NULL, "IsActive" boolean NOT NULL);
CREATE TABLE courier.outbox ("Id" uuid PRIMARY KEY, "EventType" text NOT NULL, "PayloadJson" jsonb NOT NULL,
 "CreatedAtUtc" timestamptz NOT NULL, "NextAttemptAtUtc" timestamptz NOT NULL, "PublishedAtUtc" timestamptz NULL,
 "Attempts" integer NOT NULL, "LastError" text NULL);
CREATE INDEX "IX_outbox_PublishedAtUtc_NextAttemptAtUtc" ON courier.outbox ("PublishedAtUtc","NextAttemptAtUtc");
CREATE TABLE courier.inbox ("EventId" uuid PRIMARY KEY, "ProcessedAtUtc" timestamptz NOT NULL);
""");
    }
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("DROP TABLE courier.inbox; DROP TABLE courier.outbox; DROP TABLE courier.miami_lockers;");
    protected override void BuildTargetModel(ModelBuilder modelBuilder) => CourierMigrationModel.Build(modelBuilder);
}
[DbContext(typeof(ServiceDbContext))]
public sealed class ServiceDbContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder) => ConfigurableLockerSequence.BuildModel(modelBuilder);
}

internal static class CourierMigrationModel
{
    public static void Build(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("courier").HasAnnotation("ProductVersion", "10.0.13").HasAnnotation("Relational:MaxIdentifierLength", 63);
        NpgsqlModelBuilderExtensions.UseIdentityByDefaultColumns(modelBuilder);
        modelBuilder.Entity("Galago.Courier.Domain.MiamiLocker", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<long>("Number").ValueGeneratedOnAdd().HasColumnType("bigint");
            b.Property<string>("Identification").IsRequired().HasMaxLength(12).HasColumnType("character varying(12)");
            b.Property<string>("Executive").IsRequired().HasMaxLength(200).HasColumnType("character varying(200)");
            b.Property<string>("Name").IsRequired().HasMaxLength(200).HasColumnType("character varying(200)");
            b.Property<string>("Email").IsRequired().HasMaxLength(254).HasColumnType("character varying(254)");
            b.Property<string>("Phone").IsRequired().HasMaxLength(40).HasColumnType("character varying(40)");
            b.Property<string>("Address1USA").IsRequired().HasMaxLength(200).HasColumnType("character varying(200)");
            b.Property<string>("Address2USA").IsRequired().HasMaxLength(200).HasColumnType("character varying(200)");
            b.Property<string>("PhoneUSA").IsRequired().HasMaxLength(40).HasColumnType("character varying(40)");
            b.Property<string>("CityUSA").IsRequired().HasColumnType("text");
            b.Property<string>("StateUSA").IsRequired().HasColumnType("text");
            b.Property<string>("PostalCodeUSA").IsRequired().HasMaxLength(12).HasColumnType("character varying(12)");
            b.Property<DateTimeOffset>("CreatedAtUtc").HasColumnType("timestamp with time zone");
            b.Property<string>("CreatedBy").IsRequired().HasColumnType("text");
            b.Property<DateTimeOffset?>("UpdatedAtUtc").HasColumnType("timestamp with time zone");
            b.Property<string>("UpdatedBy").HasColumnType("text");
            b.Property<long>("Revision").IsConcurrencyToken().HasColumnType("bigint");
            b.Property<bool>("IsActive").HasColumnType("boolean");
            NpgsqlPropertyBuilderExtensions.UseIdentityAlwaysColumn(b.Property<long>("Number"));
            b.HasKey("Id"); b.HasIndex("Identification").IsUnique(); b.HasIndex("Number").IsUnique();
            b.ToTable("miami_lockers", "courier");
        });
        modelBuilder.Entity("Galago.Courier.Domain.OutboxEvent", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<string>("EventType").IsRequired().HasColumnType("text");
            b.Property<string>("PayloadJson").IsRequired().HasColumnType("jsonb");
            b.Property<DateTimeOffset>("CreatedAtUtc").HasColumnType("timestamp with time zone");
            b.Property<DateTimeOffset>("NextAttemptAtUtc").HasColumnType("timestamp with time zone");
            b.Property<DateTimeOffset?>("PublishedAtUtc").HasColumnType("timestamp with time zone");
            b.Property<int>("Attempts").HasColumnType("integer");
            b.Property<string>("LastError").HasColumnType("text");
            b.HasKey("Id"); b.HasIndex("PublishedAtUtc", "NextAttemptAtUtc"); b.ToTable("outbox", "courier");
        });
        modelBuilder.Entity("Galago.Courier.Domain.InboxEvent", b =>
        {
            b.Property<Guid>("EventId").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<DateTimeOffset>("ProcessedAtUtc").HasColumnType("timestamp with time zone");
            b.HasKey("EventId"); b.ToTable("inbox", "courier");
        });
    }
}
