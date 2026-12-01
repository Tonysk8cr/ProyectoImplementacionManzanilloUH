-- Actualización aditiva para Somee administrado mediante scripts SQL.
-- No agrega usuarios, citas, horarios ni registros clínicos de prueba.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.Pets',N'U') IS NULL OR OBJECT_ID(N'dbo.Users',N'U') IS NULL
    THROW 50001,'Falta el esquema base del expediente.',1;
IF OBJECT_ID(N'dbo.Vaccinations',N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Vaccinations (
        Id uniqueidentifier NOT NULL CONSTRAINT PK_Vaccinations PRIMARY KEY,
        PetId uniqueidentifier NOT NULL,
        VetUserId uniqueidentifier NOT NULL,
        Vaccine nvarchar(200) NOT NULL,
        Batch nvarchar(100) NULL,
        Dose nvarchar(100) NULL,
        AppliedAt datetimeoffset NOT NULL,
        NextDoseAt datetimeoffset NULL,
        Notes nvarchar(2000) NULL,
        CreatedAt datetimeoffset NOT NULL,
        IsDeleted bit NOT NULL,
        CONSTRAINT FK_Vaccinations_Pets_PetId FOREIGN KEY(PetId) REFERENCES dbo.Pets(Id),
        CONSTRAINT FK_Vaccinations_Users_VetUserId FOREIGN KEY(VetUserId) REFERENCES dbo.Users(Id)
    );
    CREATE INDEX IX_Vaccinations_PetId_AppliedAt ON dbo.Vaccinations(PetId,AppliedAt);
    CREATE INDEX IX_Vaccinations_VetUserId ON dbo.Vaccinations(VetUserId);
END;
COMMIT TRANSACTION;
