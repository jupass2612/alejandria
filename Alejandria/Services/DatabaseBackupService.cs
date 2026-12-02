using Microsoft.Data.Sqlite;

namespace Alejandria.Services;

// Respaldo diario de la base en Respaldos, se queda con 30 días
public static class DatabaseBackupService
{
    private const int DiasARetener = 30;

    public static async Task RespaldarSiHaceFaltaAsync(string rutaBaseDatos)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(rutaBaseDatos) || !File.Exists(rutaBaseDatos))
            {
                return;
            }

            var carpetaBase = Path.GetDirectoryName(rutaBaseDatos);
            if (string.IsNullOrWhiteSpace(carpetaBase))
            {
                return;
            }

            var carpetaRespaldos = Path.Combine(carpetaBase, "Respaldos");
            Directory.CreateDirectory(carpetaRespaldos);

            var nombreBase = Path.GetFileNameWithoutExtension(rutaBaseDatos);
            var extension = Path.GetExtension(rutaBaseDatos);
            var rutaRespaldoHoy = Path.Combine(carpetaRespaldos, $"{nombreBase}_{DateTime.Now:yyyy-MM-dd}{extension}");

            // Ya hay respaldo de hoy
            if (!File.Exists(rutaRespaldoHoy))
            {
                var resultado = await Task.Run(() => CrearRespaldoConsistente(rutaBaseDatos, rutaRespaldoHoy));
                if (resultado == "ok")
                {
                    LogService.LogInfo($"Respaldo de base de datos creado y verificado (integrity_check ok): {rutaRespaldoHoy}");
                }
                else
                {
                    LogService.LogError("DatabaseBackupService.RespaldarSiHaceFaltaAsync", new InvalidOperationException($"El respaldo no pasó la verificación y se descartó: {resultado}"));
                }
            }

            LimpiarRespaldosViejos(carpetaRespaldos, nombreBase, extension);
        }
        catch (Exception ex)
        {
            // Si falla, solo queda en el log
            LogService.LogError("DatabaseBackupService.RespaldarSiHaceFaltaAsync", ex);
        }
    }

    // Copia con la API de respaldo de SQLite (no File.Copy del archivo vivo) y revisa la copia antes de dejarla
    private static string CrearRespaldoConsistente(string rutaOrigen, string rutaDestino)
    {
        var temporal = rutaDestino + ".tmp";
        if (File.Exists(temporal))
        {
            File.Delete(temporal);
        }

        string resultado;
        try
        {
            var origenCadena = new SqliteConnectionStringBuilder { DataSource = rutaOrigen, Pooling = false }.ToString();
            var destinoCadena = new SqliteConnectionStringBuilder { DataSource = temporal, Pooling = false }.ToString();

            using (var origen = new SqliteConnection(origenCadena))
            using (var destino = new SqliteConnection(destinoCadena))
            {
                origen.Open();
                destino.Open();

                // Espera si otra PC está escribiendo
                using (var espera = origen.CreateCommand())
                {
                    espera.CommandText = "PRAGMA busy_timeout = 5000;";
                    espera.ExecuteNonQuery();
                }

                origen.BackupDatabase(destino);

                using var revision = destino.CreateCommand();
                revision.CommandText = "PRAGMA integrity_check;";
                resultado = revision.ExecuteScalar()?.ToString() ?? "sin respuesta";
            }
        }
        catch
        {
            if (File.Exists(temporal))
            {
                File.Delete(temporal);
            }

            throw;
        }

        if (resultado == "ok")
        {
            File.Move(temporal, rutaDestino);
        }
        else if (File.Exists(temporal))
        {
            File.Delete(temporal);
        }

        return resultado;
    }

    private static void LimpiarRespaldosViejos(string carpetaRespaldos, string nombreBase, string extension)
    {
        var limite = DateTime.Now.AddDays(-DiasARetener);

        foreach (var archivo in Directory.GetFiles(carpetaRespaldos, $"{nombreBase}_*{extension}"))
        {
            if (File.GetCreationTime(archivo) < limite)
            {
                File.Delete(archivo);
            }
        }
    }
}
