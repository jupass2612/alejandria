using System.Text.Json;

namespace Alejandria.Services;

// Lee o crea appsettings.json junto al .exe
public class AppSettingsService
{
    private readonly string _configPath;

    // Ruta de red de la base compartida
    public string DatabasePath { get; private set; } = string.Empty;

    // URL de la API de iMES; vacío deshabilita Buscar en iMES
    public string ImesApiBaseUrl { get; private set; } = string.Empty;

    // Token opcional, normalmente va con la sesión de Windows
    public string ImesApiBearerToken { get; private set; } = string.Empty;

    // Carpeta de red de actualizaciones de Velopack (lo que genera vpk pack)
    public string UpdatesFolder { get; private set; } = string.Empty;

    // Setup vive en el SharePoint de MIS Team; cada usuario elige en Ajustes su carpeta sincronizada
    public string SharePointUrl { get; private set; } = SharePointUrlDefault;

    private const string SharePointUrlDefault =
        "https://onebcs.sharepoint.com/sites/MISTeam/Shared%20Documents/Forms/AllItems.aspx?id=%2Fsites%2FMISTeam%2FShared%20Documents%2FQuer%C3%A9taro%2FModels%2FSetup";

    // Carpeta Setup de esta PC (preferences.json); vacío si no la han elegido
    public string CarpetaSetup => _carpetaSetup ??= LeerCarpetaSetup();
    private string? _carpetaSetup;

    // Después de elegir otra carpeta
    public void RecargarCarpetaSetup() => _carpetaSetup = null;

    private static string LeerCarpetaSetup()
    {
        var preferencias = new UserPreferencesService();
        preferencias.Load();
        return preferencias.CarpetaSetup;
    }

    public AppSettingsService()
    {
        _configPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
    }

    public void Load()
    {
        _carpetaSetup = null;

        if (!File.Exists(_configPath))
        {
            CreateDefaultConfig();
        }

        var json = File.ReadAllText(_configPath);
        using var document = JsonDocument.Parse(json);
        DatabasePath = document.RootElement.TryGetProperty("DatabasePath", out var value)
            ? value.GetString() ?? string.Empty
            : string.Empty;

        var faltaAlgo = false;

        // Config vieja con la carpeta de pruebas local, se limpia
        if (document.RootElement.TryGetProperty("DatabasePathPruebaLocal", out _))
        {
            faltaAlgo = true;
        }

        if (document.RootElement.TryGetProperty("ImesApi", out var imesApi))
        {
            ImesApiBaseUrl = imesApi.TryGetProperty("BaseUrl", out var baseUrl) ? baseUrl.GetString() ?? string.Empty : string.Empty;
            ImesApiBearerToken = imesApi.TryGetProperty("BearerToken", out var token) ? token.GetString() ?? string.Empty : string.Empty;
        }
        else
        {
            // Config vieja sin ImesApi
            ImesApiBaseUrl = "https://sqromx-imesweb.ad.one-bcs.com/imes-api/";
            ImesApiBearerToken = string.Empty;
            faltaAlgo = true;
        }

        if (document.RootElement.TryGetProperty("Updates", out var updates))
        {
            UpdatesFolder = updates.TryGetProperty("Folder", out var folder) ? folder.GetString() ?? string.Empty : string.Empty;
        }
        else
        {
            // Config vieja sin Updates
            UpdatesFolder = @"\\sqromx-prfs01\Departments\IT\MES\Juan Pablo Solis\Alejandria\Actualizaciones";
            faltaAlgo = true;
        }

        if (document.RootElement.TryGetProperty("Documentos", out var documentos)
            && documentos.TryGetProperty("SharePointUrl", out _)
            && !documentos.TryGetProperty("SharePointRuta", out _))
        {
            SharePointUrl = Texto(documentos, "SharePointUrl", SharePointUrlDefault);
        }
        else
        {
            // Config sin Documentos o con la búsqueda de carpeta de antes
            faltaAlgo = true;
        }

        // Config vieja con datos de Oracle, se limpia
        if (document.RootElement.TryGetProperty("ImesOracle", out _))
        {
            faltaAlgo = true;
        }

        if (faltaAlgo)
        {
            // Se completa y se guarda sin tocar DatabasePath
            GuardarConfigActual();
        }

        if (string.IsNullOrWhiteSpace(DatabasePath))
        {
            throw new InvalidOperationException(
                $"'DatabasePath' no está configurado en {_configPath}. Edita ese archivo y apunta a la ruta de red compartida.");
        }
    }

    private static string Texto(JsonElement padre, string nombre, string porDefecto = "") =>
        padre.TryGetProperty(nombre, out var valor) && valor.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(valor.GetString())
            ? valor.GetString()!
            : porDefecto;

    private void GuardarConfigActual()
    {
        try
        {
            var actualizado = new
            {
                DatabasePath,
                ImesApi = new
                {
                    BaseUrl = ImesApiBaseUrl,
                    BearerToken = ImesApiBearerToken
                },
                Updates = new
                {
                    Folder = UpdatesFolder
                },
                Documentos = new
                {
                    SharePointUrl
                }
            };

            var json = JsonSerializer.Serialize(actualizado, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_configPath, json);
        }
        catch (Exception)
        {
            // Si no se pudo escribir, sigue con lo que hay en memoria
        }
    }

    private void CreateDefaultConfig()
    {
        var defaultConfig = new
        {
            // Base compartida, igual en todas las PCs
            DatabasePath = @"\\sqromx-prfs01\Departments\IT\MES\Juan Pablo Solis\DB\altas_modelos.db",
            ImesApi = new
            {
                BaseUrl = "https://sqromx-imesweb.ad.one-bcs.com/imes-api/",
                BearerToken = ""
            },
            Updates = new
            {
                Folder = @"\\sqromx-prfs01\Departments\IT\MES\Juan Pablo Solis\Alejandria\Actualizaciones"
            },
            Documentos = new
            {
                SharePointUrl = SharePointUrlDefault
            }
        };

        var json = JsonSerializer.Serialize(defaultConfig, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(_configPath, json);
    }
}
