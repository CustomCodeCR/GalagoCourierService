using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Galago.Courier.Persistence.Migrations;
[DbContext(typeof(ServiceDbContext))]
[Migration("20261204000400_SjoAccountNumber")]
public sealed class SjoAccountNumber : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>(name: "SjoAccountNumber", schema: "courier", table: "miami_lockers", type: "character varying(32)", maxLength: 32, nullable: true);
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Forward-only: preserve assigned SJO accounts.");
    protected override void BuildTargetModel(ModelBuilder modelBuilder) => BuildModel(modelBuilder);
    internal static void BuildModel(ModelBuilder modelBuilder)
    {
        ConfigurableLockerSequence.BuildModel(modelBuilder);
        modelBuilder.Entity("Galago.Courier.Domain.MiamiLocker").Property<string>("SjoAccountNumber").HasMaxLength(32).HasColumnType("character varying(32)");
    }
}
