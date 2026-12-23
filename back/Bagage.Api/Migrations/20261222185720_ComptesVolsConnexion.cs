using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bagage.Api.Migrations
{
    /// <inheritdoc />
    public partial class ComptesVolsConnexion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "VerrouilleJusqua",
                table: "users");

            // Les compteurs d'échecs passent dans une table dédiée ; ils ne deviennent pas un numéro de version.
            migrationBuilder.DropColumn(
                name: "EchecsConnexion",
                table: "users");

            migrationBuilder.AddColumn<int>(
                name: "VersionSession",
                table: "users",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "Annule",
                table: "vols",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "vols",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.CreateTable(
                name: "tentatives_connexion",
                columns: table => new
                {
                    Login = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Adresse = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Echecs = table.Column<int>(type: "integer", nullable: false),
                    DernierEchec = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    VerrouilleJusqua = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tentatives_connexion", x => new { x.Login, x.Adresse });
                });

            migrationBuilder.CreateIndex(
                name: "IX_vols_DepartPrevu",
                table: "vols",
                column: "DepartPrevu");

            migrationBuilder.CreateIndex(
                name: "IX_tentatives_connexion_DernierEchec",
                table: "tentatives_connexion",
                column: "DernierEchec");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tentatives_connexion");

            migrationBuilder.DropIndex(
                name: "IX_vols_DepartPrevu",
                table: "vols");

            migrationBuilder.DropColumn(
                name: "Annule",
                table: "vols");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "vols");

            migrationBuilder.DropColumn(
                name: "VersionSession",
                table: "users");

            migrationBuilder.AddColumn<int>(
                name: "EchecsConnexion",
                table: "users",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "VerrouilleJusqua",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);
        }
    }
}
