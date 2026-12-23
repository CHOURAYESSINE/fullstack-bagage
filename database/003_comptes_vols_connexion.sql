START TRANSACTION;

ALTER TABLE users DROP COLUMN "VerrouilleJusqua";

ALTER TABLE users DROP COLUMN "EchecsConnexion";

ALTER TABLE users ADD "VersionSession" integer NOT NULL DEFAULT 0;

ALTER TABLE vols ADD "Annule" boolean NOT NULL DEFAULT FALSE;

CREATE TABLE tentatives_connexion (
    "Login" character varying(120) NOT NULL,
    "Adresse" character varying(64) NOT NULL,
    "Echecs" integer NOT NULL,
    "DernierEchec" timestamp with time zone NOT NULL,
    "VerrouilleJusqua" timestamp with time zone,
    CONSTRAINT "PK_tentatives_connexion" PRIMARY KEY ("Login", "Adresse")
);

CREATE INDEX "IX_vols_DepartPrevu" ON vols ("DepartPrevu");

CREATE INDEX "IX_tentatives_connexion_DernierEchec" ON tentatives_connexion ("DernierEchec");

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261222185720_ComptesVolsConnexion', '8.0.31');

COMMIT;

