using Core.EntityFramework.Outbox;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Core.EntityFramework.Tests.Migrations;

[DbContext(typeof(TestDbContext))]
[Migration("20261209000000_Outbox")]
public class Outbox: Migration
{
    public const string PublishAndDeleteSchema = "publish_and_delete_outbox";
    public const string OffsetBasedSchema = "offset_based_outbox";

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateOutbox(PublishAndDeleteSchema, withProcessors: false);
        migrationBuilder.CreateOutbox(OffsetBasedSchema, withProcessors: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql($"drop schema if exists {PublishAndDeleteSchema} cascade");
        migrationBuilder.Sql($"drop schema if exists {OffsetBasedSchema} cascade");
    }
}
