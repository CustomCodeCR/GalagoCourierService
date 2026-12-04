using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

namespace Galago.Courier.Persistence.Migrations;
[DbContext(typeof(ServiceDbContext))]
[Migration("20261203000300_ConfigurableLockerSequence")]
public sealed class ConfigurableLockerSequence : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
LOCK TABLE courier.miami_lockers IN ACCESS EXCLUSIVE MODE;
CREATE TABLE courier.locker_sequence (
    id integer PRIMARY KEY CHECK (id = 1),
    last_number bigint NOT NULL CHECK (last_number >= 0),
    automatic_enabled boolean NOT NULL DEFAULT false
);
-- Preserve any numbers actually allocated by the old identity; its uncalled
-- provisional starting value is not a business reservation.
DO $$
DECLARE seq regclass := pg_get_serial_sequence('courier.miami_lockers','Number')::regclass;
used bigint; issued bigint := 0;
BEGIN
    SELECT COALESCE(MAX("Number"),0) INTO used FROM courier.miami_lockers;
    IF seq IS NOT NULL THEN
        EXECUTE format('SELECT CASE WHEN is_called THEN last_value ELSE 0 END FROM %s',seq) INTO STRICT issued;
    END IF;
    INSERT INTO courier.locker_sequence(id,last_number,automatic_enabled) VALUES (1,GREATEST(used,issued),false);
END $$;
""");
        migrationBuilder.Sql("""
ALTER TABLE courier.miami_lockers ALTER COLUMN "Number" DROP IDENTITY IF EXISTS;
CREATE TABLE courier.locker_sequence_audit (
    id uuid PRIMARY KEY, action text NOT NULL, previous_next bigint NOT NULL,
    new_next bigint NOT NULL, actor text NOT NULL, reason text NOT NULL,
    occurred_at_utc timestamptz NOT NULL
);
""");
    }
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Sequence migration is forward-only: historical locker numbers must not be reused.");
    protected override void BuildTargetModel(ModelBuilder modelBuilder) => BuildModel(modelBuilder);
    internal static void BuildModel(ModelBuilder modelBuilder)
    {
        CourierMigrationModel.Build(modelBuilder);
        modelBuilder.Entity("Galago.Courier.Domain.MiamiLocker").Property<long>("Number")
            .ValueGeneratedNever().HasAnnotation("Npgsql:ValueGenerationStrategy",NpgsqlValueGenerationStrategy.None);
    }
}
