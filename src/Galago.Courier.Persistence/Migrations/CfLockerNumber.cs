using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Galago.Courier.Persistence.Migrations;
[DbContext(typeof(ServiceDbContext))]
[Migration("20261203000200_CfLockerNumber")]
public sealed class CfLockerNumber : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
LOCK TABLE courier.miami_lockers IN ACCESS EXCLUSIVE MODE;
DO $$
DECLARE
    seq regclass := pg_get_serial_sequence('courier.miami_lockers', 'Number')::regclass;
    next_number bigint;
BEGIN
    IF seq IS NULL THEN RAISE EXCEPTION 'Missing locker identity sequence'; END IF;
    SELECT GREATEST(10848::bigint,
                    COALESCE(MAX("Number") + 1, 10848),
                    COALESCE(pg_sequence_last_value(seq) + 1, 10848))
        INTO next_number FROM courier.miami_lockers;
    PERFORM setval(seq, next_number, false);
END $$;
""");
    }
    // Never rewind a sequence during rollback: issued numbers cannot be reused.
    protected override void Down(MigrationBuilder migrationBuilder) { }
    protected override void BuildTargetModel(ModelBuilder modelBuilder) => CourierMigrationModel.Build(modelBuilder);
}
