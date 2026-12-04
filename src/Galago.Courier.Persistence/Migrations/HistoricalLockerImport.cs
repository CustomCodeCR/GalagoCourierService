using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Galago.Courier.Persistence.Migrations;
[DbContext(typeof(ServiceDbContext))]
[Migration("20261204000500_HistoricalLockerImport")]
public sealed class HistoricalLockerImport : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE courier.miami_lockers ADD COLUMN "HistoricalCode" varchar(32) NULL,
            ADD COLUMN "HaciendaStatus" varchar(20) NOT NULL DEFAULT 'notRequested',
            ADD COLUMN "HaciendaAttempts" integer NOT NULL DEFAULT 0,
            ADD COLUMN "HaciendaNextAttemptAtUtc" timestamptz NULL,
            ALTER COLUMN "Identification" TYPE varchar(64);
        ALTER TABLE courier.miami_lockers DROP CONSTRAINT IF EXISTS "miami_lockers_Number_key",
            DROP CONSTRAINT IF EXISTS "miami_lockers_Identification_key";
        DROP INDEX IF EXISTS courier."IX_miami_lockers_Number";
        DROP INDEX IF EXISTS courier."IX_miami_lockers_Identification";
        CREATE UNIQUE INDEX "IX_miami_lockers_Number" ON courier.miami_lockers ("Number") WHERE "HistoricalCode" IS NULL;
        CREATE UNIQUE INDEX "IX_miami_lockers_Identification" ON courier.miami_lockers ("Identification") WHERE "HistoricalCode" IS NULL AND "Identification" <> '';
        CREATE UNIQUE INDEX "IX_miami_lockers_HistoricalCode" ON courier.miami_lockers ("HistoricalCode");
        CREATE UNIQUE INDEX "IX_miami_lockers_EffectiveCode" ON courier.miami_lockers ((COALESCE("HistoricalCode",'CF'||"Number"::text)));
        CREATE INDEX "IX_miami_lockers_HaciendaNextAttemptAtUtc" ON courier.miami_lockers ("HaciendaNextAttemptAtUtc");
        WITH changed AS (
            UPDATE courier.miami_lockers SET "Name"=upper("Name"),"Revision"="Revision"+1
            WHERE "Name"<>upper("Name") RETURNING "Id","Revision"
        ), events AS (SELECT gen_random_uuid() AS event_id,"Id","Revision" FROM changed)
        INSERT INTO courier.outbox ("Id","EventType","PayloadJson","CreatedAtUtc","NextAttemptAtUtc","Attempts")
        SELECT event_id,'courier.miami-locker.changed.v1',
            jsonb_build_object('eventId',event_id,'eventType','courier.miami-locker.changed.v1','schemaVersion',1,
            'aggregateType','miami-locker','aggregateId',"Id",'aggregateVersion',"Revision",'occurredAtUtc',now(),
            'producer','GalagoCourierService','correlationId',event_id,'audienceRef','courier:miami-locker:'||"Id"::text,
            'payload',jsonb_build_object('changedFields',jsonb_build_array('locker'))),now(),now(),0
        FROM events;
        """);
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Forward-only: preserve historical locker codes.");
    protected override void BuildTargetModel(ModelBuilder modelBuilder) => BuildModel(modelBuilder);
    internal static void BuildModel(ModelBuilder modelBuilder)
    {
        SjoAccountNumber.BuildModel(modelBuilder);
        var b=modelBuilder.Entity("Galago.Courier.Domain.MiamiLocker");
        b.Property<string>("HistoricalCode").HasMaxLength(32).HasColumnType("character varying(32)");
        b.Property<string>("HaciendaStatus").IsRequired().HasMaxLength(20).HasColumnType("character varying(20)");
        b.Property<int>("HaciendaAttempts").HasColumnType("integer");
        b.Property<DateTimeOffset?>("HaciendaNextAttemptAtUtc").HasColumnType("timestamp with time zone");
        b.Property<string>("Identification").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
        b.HasIndex("Number").IsUnique().HasFilter("\"HistoricalCode\" IS NULL");
        b.HasIndex("Identification").IsUnique().HasFilter("\"HistoricalCode\" IS NULL AND \"Identification\" <> ''");
        b.HasIndex("HistoricalCode").IsUnique();
        b.HasIndex("HaciendaNextAttemptAtUtc");
    }
}
