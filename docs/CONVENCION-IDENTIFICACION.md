# Convención de identificación de work items

Responde a la tarea #88 (T02), criterio CA05.

## Problema

El tablero tiene dos series de PBIs con la misma numeración visible:

| Serie | IDs de Azure | Títulos | Ejemplo |
| --- | --- | --- | --- |
| A — backlog inicial | #18–#39 | `PBI-01` … `PBI-17` | `PBI-05` = #22, gestión de citas |
| B — Sprint 1 | #73–#77, #85 | `PBI 01` … `PBI 05`, `PBI08` | `PBI 05` = #77, prueba básica |

Por eso un commit `PBI-05: ...` no indica, por sí solo, a qué historia corresponde.

## Regla

1. **El identificador oficial es el ID de Azure (`#N`)**, no el número del título.
2. Todo commit y PR referencia el work item con `AB#N`. Con la integración Azure Boards–GitHub, esto enlaza el commit al work item:
   ```
   AB#22 agrega gestión de citas por clínica
   ```
   Si se quiere conservar el prefijo del PBI, se escribe junto al ID: `PBI-05 (AB#22): ...`.
3. Las ramas que trabajan un solo ítem usan el ID: `feature/22-gestion-citas`.
4. Los documentos de `docs/` mencionan el ID en el título o en la primera línea (`PBI-05 — #22`).
5. Los nuevos PBIs no reutilizan números `PBI-NN` existentes. Basta con el título descriptivo, ya que el ID de Azure es único.

## Commits ya publicados con numeración ambigua

El historial publicado no se reescribe. Esta tabla relaciona cada commit con el work item real:

| Commit(s) | Prefijo usado | Trabajo real | Work item |
| --- | --- | --- | --- |
| `194bf3b`, `eb8e98c` | PBI-05 | Pruebas del flujo web y evidencia QA | **#77** (PBI 05, serie B) |
| `82541f1`, `b52eee5` | PBI-05 | Gestión de citas veterinarias por clínica | **#22** (PBI-05, serie A) |
| `69cfc36`, `d062751`, `a4ff81b`, `90f7c45`, `c4800aa`, `e845127` | PBI01 / PBI-01 | Registro de propietarios | **#73** |
| `581f7ee`, `68fe15c`, `e8f7691`, `a98e70a`, `ba2cffe`, `e56daac`, `23b82e7`, `eb9e056`, `d1a2208` | PBI-02 | Registro de mascota | **#74** (no #19, inicio de sesión) |
| `2ca8fbd` | PBI-03 | Asociación propietario–mascota | **#75** (no #20) |
| `59876c8`, `0cf82c3`, `ffeafef`, `a66ee97` | PBI-04 / PBI04 | Consulta de mascota y edad | **#76** (no #21, búsqueda de servicios) |
| `b00f87b` y `docs/PBI08-verificacion.md` | PBI08 | Historial de consultas | **#85** (no #25, perfil de veterinarias) |
| `995a577`, `docs/PBI-16.md` | PBI-16 | Agendamiento de citas | #38 |
| `3a65fb2`, `docs/PBI-17.md` | PBI-17 | Recordatorios | #39 |
| `docs/PBI-05-GestionCitas.md` | PBI-05 | Gestión de citas | #22 |
