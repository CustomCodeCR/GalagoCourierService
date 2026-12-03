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
    protected override void BuildTargetModel(ModelBuilder modelBuilder) => ServiceDbContext.Configure(modelBuilder);
}
[DbContext(typeof(ServiceDbContext))]
public sealed class ServiceDbContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder) => ServiceDbContext.Configure(modelBuilder);
}
