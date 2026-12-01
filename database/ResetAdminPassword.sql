-- Cambia la contraseña de la cuenta de prueba admin@vetdemo.test a "test123".
-- El hash es BCrypt (work factor 11), el mismo formato que usa PasswordHasher.
-- Solo para la cuenta de pruebas; no usar con cuentas reales.
SET QUOTED_IDENTIFIER ON;

UPDATE [Users]
SET [PasswordHash] = N'$2a$11$vp7oyOuINZ5A2yxny.LimO3TpMsXvilAHJt0WmDn9elc881s/aoTm',
    [IsSuspended] = 0,
    [UpdatedAt] = SYSDATETIMEOFFSET()
WHERE [Email] = N'admin@vetdemo.test';

SELECT @@ROWCOUNT AS FilasActualizadas; -- debe ser 1
