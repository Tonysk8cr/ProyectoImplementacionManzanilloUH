-- =====================================================================
-- Repara texto danado por cargar scripts UTF-8 sin "-f 65001"
-- (ej. "Jose" con tilde guardado como "Jos" + "A tilde" + "copyright",
-- o apostrofes tipograficos guardados como "a" + "euro" + "TM").
-- El archivo es ASCII puro a proposito: los caracteres se arman con
-- NCHAR() para que este script no sufra el mismo problema.
--
-- Uso: 1) correr solo la seccion DIAGNOSTICO y revisar.
--      2) correr todo. Revisar el SELECT final antes del COMMIT;
--         si algo se ve mal, cambiar COMMIT por ROLLBACK.
-- Nota: toca Consultations/Prescriptions/Addenda, que la app trata como
-- inmutables. Es una correccion de codificacion, no de contenido clinico.
-- =====================================================================
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
SET NOCOUNT ON;

DECLARE @bad nvarchar(10) = N'%[' + NCHAR(195) + NCHAR(194) + NCHAR(226) + N']%';

-- ---------- DIAGNOSTICO ----------
SELECT 'Users' AS Tabla, COUNT(*) AS Filas FROM Users WHERE FullName COLLATE Latin1_General_BIN2 LIKE @bad
UNION ALL SELECT 'Clinics', COUNT(*) FROM Clinics WHERE (Name + ISNULL(Address, N'')) COLLATE Latin1_General_BIN2 LIKE @bad
UNION ALL SELECT 'Pets', COUNT(*) FROM Pets WHERE (Name + Species + ISNULL(Breed, N'')) COLLATE Latin1_General_BIN2 LIKE @bad
UNION ALL SELECT 'OwnerProfiles', COUNT(*) FROM OwnerProfiles WHERE ISNULL(Address, N'') COLLATE Latin1_General_BIN2 LIKE @bad
UNION ALL SELECT 'Consultations', COUNT(*) FROM Consultations WHERE (Notes + ISNULL(Instructions, N'')) COLLATE Latin1_General_BIN2 LIKE @bad
UNION ALL SELECT 'Prescriptions', COUNT(*) FROM Prescriptions WHERE (Medication + Dosage + Route + Frequency) COLLATE Latin1_General_BIN2 LIKE @bad
UNION ALL SELECT 'Addenda', COUNT(*) FROM Addenda WHERE (Reason + Content) COLLATE Latin1_General_BIN2 LIKE @bad
UNION ALL SELECT 'Notifications', COUNT(*) FROM Notifications WHERE (Subject + Body) COLLATE Latin1_General_BIN2 LIKE @bad;
SELECT TOP 20 FullName AS UsuarioDanado FROM Users WHERE FullName COLLATE Latin1_General_BIN2 LIKE @bad;
GO

-- ---------- REPARACION ----------
CREATE OR ALTER FUNCTION dbo.tmp_FixMojibake(@s nvarchar(max)) RETURNS nvarchar(max) AS
BEGIN
    IF @s IS NULL RETURN NULL;
    DECLARE @A nchar(1) = NCHAR(195), @B nchar(1) = NCHAR(194), @E nvarchar(2) = NCHAR(226) + NCHAR(8364);
    SET @s = @s COLLATE Latin1_General_BIN2;
    -- 3 bytes primero: comillas y guiones tipograficos
    SET @s = REPLACE(@s, @E + NCHAR(8482), NCHAR(8217)); -- '
    SET @s = REPLACE(@s, @E + NCHAR(732),  NCHAR(8216)); -- '
    SET @s = REPLACE(@s, @E + NCHAR(339),  NCHAR(8220)); -- "
    SET @s = REPLACE(@s, @E + NCHAR(157),  NCHAR(8221)); -- "
    SET @s = REPLACE(@s, @E + NCHAR(8220), NCHAR(8211)); -- en dash
    SET @s = REPLACE(@s, @E + NCHAR(8221), NCHAR(8212)); -- em dash
    -- vocales, enie y dieresis
    SET @s = REPLACE(@s, @A + NCHAR(161),  NCHAR(225));  -- a
    SET @s = REPLACE(@s, @A + NCHAR(169),  NCHAR(233));  -- e
    SET @s = REPLACE(@s, @A + NCHAR(173),  NCHAR(237));  -- i
    SET @s = REPLACE(@s, @A + NCHAR(179),  NCHAR(243));  -- o
    SET @s = REPLACE(@s, @A + NCHAR(186),  NCHAR(250));  -- u
    SET @s = REPLACE(@s, @A + NCHAR(177),  NCHAR(241));  -- n
    SET @s = REPLACE(@s, @A + NCHAR(188),  NCHAR(252));  -- u dieresis
    SET @s = REPLACE(@s, @A + NCHAR(129),  NCHAR(193));  -- A
    SET @s = REPLACE(@s, @A + NCHAR(8240), NCHAR(201));  -- E
    SET @s = REPLACE(@s, @A + NCHAR(141),  NCHAR(205));  -- I
    SET @s = REPLACE(@s, @A + NCHAR(8220), NCHAR(211));  -- O
    SET @s = REPLACE(@s, @A + NCHAR(353),  NCHAR(218));  -- U
    SET @s = REPLACE(@s, @A + NCHAR(8216), NCHAR(209));  -- N
    SET @s = REPLACE(@s, @A + NCHAR(339),  NCHAR(220));  -- U dieresis
    -- signos
    SET @s = REPLACE(@s, @B + NCHAR(191),  NCHAR(191));  -- abre pregunta
    SET @s = REPLACE(@s, @B + NCHAR(161),  NCHAR(161));  -- abre exclamacion
    SET @s = REPLACE(@s, @B + NCHAR(176),  NCHAR(176));  -- grados
    SET @s = REPLACE(@s, @B + NCHAR(183),  NCHAR(183));  -- punto medio
    RETURN @s;
END
GO

BEGIN TRANSACTION;
DECLARE @bad nvarchar(10) = N'%[' + NCHAR(195) + NCHAR(194) + NCHAR(226) + N']%';

UPDATE Users SET FullName = dbo.tmp_FixMojibake(FullName) WHERE FullName COLLATE Latin1_General_BIN2 LIKE @bad;
UPDATE Clinics SET Name = dbo.tmp_FixMojibake(Name), Address = dbo.tmp_FixMojibake(Address)
    WHERE (Name + ISNULL(Address, N'')) COLLATE Latin1_General_BIN2 LIKE @bad;
UPDATE Pets SET Name = dbo.tmp_FixMojibake(Name), Species = dbo.tmp_FixMojibake(Species), Breed = dbo.tmp_FixMojibake(Breed)
    WHERE (Name + Species + ISNULL(Breed, N'')) COLLATE Latin1_General_BIN2 LIKE @bad;
UPDATE OwnerProfiles SET Address = dbo.tmp_FixMojibake(Address) WHERE ISNULL(Address, N'') COLLATE Latin1_General_BIN2 LIKE @bad;
UPDATE Consultations SET Notes = dbo.tmp_FixMojibake(Notes), Instructions = dbo.tmp_FixMojibake(Instructions)
    WHERE (Notes + ISNULL(Instructions, N'')) COLLATE Latin1_General_BIN2 LIKE @bad;
UPDATE Prescriptions SET Medication = dbo.tmp_FixMojibake(Medication), Dosage = dbo.tmp_FixMojibake(Dosage),
    Route = dbo.tmp_FixMojibake(Route), Frequency = dbo.tmp_FixMojibake(Frequency)
    WHERE (Medication + Dosage + Route + Frequency) COLLATE Latin1_General_BIN2 LIKE @bad;
UPDATE Addenda SET Reason = dbo.tmp_FixMojibake(Reason), Content = dbo.tmp_FixMojibake(Content)
    WHERE (Reason + Content) COLLATE Latin1_General_BIN2 LIKE @bad;
UPDATE Notifications SET Subject = dbo.tmp_FixMojibake(Subject), Body = dbo.tmp_FixMojibake(Body)
    WHERE (Subject + Body) COLLATE Latin1_General_BIN2 LIKE @bad;

-- Revisar: deberian verse los nombres correctos y 0 filas pendientes.
SELECT TOP 20 FullName AS UsuarioReparado FROM Users WHERE FullName COLLATE Latin1_General_BIN2 LIKE N'%[' + NCHAR(225) + NCHAR(233) + NCHAR(237) + NCHAR(243) + NCHAR(250) + NCHAR(241) + N']%';
SELECT COUNT(*) AS UsuariosAunDanados FROM Users WHERE FullName COLLATE Latin1_General_BIN2 LIKE @bad;

COMMIT TRANSACTION; -- cambiar por ROLLBACK TRANSACTION si el resultado no es el esperado
GO
DROP FUNCTION dbo.tmp_FixMojibake;
GO
