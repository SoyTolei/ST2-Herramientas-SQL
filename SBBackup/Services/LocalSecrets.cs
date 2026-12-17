using System.Reflection;
using System.Text.Json;

namespace SBBackup.Services;

/// <summary>
/// Datos sensibles (clave del login SQL estándar de Bejerman y API key de la IA) que NO viven en el código fuente.
/// <para>
/// Se incrustan en el .exe al compilar, desde un archivo por usuario que está FUERA del repositorio
/// (<c>%USERPROFILE%\.st2\secrets.json</c>; ver <c>secrets.example.json</c> y el README). Así el exe sigue siendo un
/// único archivo que funciona en cualquier PC, y el repositorio puede publicarse sin claves.
/// </para>
/// <para>
/// Si el archivo no existía al compilar, los valores quedan vacíos y la app degrada con elegancia: no intenta el
/// login SQL estándar (sigue probando con la autenticación de Windows) y la IA aparece como «no configurada».
/// </para>
/// </summary>
internal static class LocalSecrets
{
    /// <summary>Nombre lógico del recurso incrustado (ver SBBackup.csproj).</summary>
    internal const string ResourceName = "ST2.secrets.json";

    internal readonly record struct Values(string SqlPassword, string AiApiKey)
    {
        internal static readonly Values Empty = new("", "");
    }

    private static readonly Lazy<Values> Cached = new(LoadEmbedded);

    /// <summary>Clave del login SQL estándar «bejerman» (vacía si el exe se compiló sin secrets.json).</summary>
    internal static string SqlPassword => Cached.Value.SqlPassword;

    /// <summary>API key del proveedor de IA (vacía si el exe se compiló sin secrets.json).</summary>
    internal static string AiApiKey => Cached.Value.AiApiKey;

    /// <summary>
    /// Interpreta el JSON de secretos. Tolerante a propósito: null, vacío, mal formado o con campos de más
    /// devuelven valores vacíos en vez de tirar la aplicación abajo al arrancar.
    /// </summary>
    internal static Values Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return Values.Empty;

        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip
            });
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return Values.Empty;

            string Read(string name)
            {
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    if (prop.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                        return prop.Value.ValueKind == JsonValueKind.String ? prop.Value.GetString()?.Trim() ?? "" : "";
                }

                return "";
            }

            return new Values(Read("sqlPassword"), Read("aiApiKey"));
        }
        catch (JsonException)
        {
            return Values.Empty;
        }
    }

    private static Values LoadEmbedded()
    {
        try
        {
            using var stream = typeof(LocalSecrets).Assembly.GetManifestResourceStream(ResourceName);
            if (stream is null)
                return Values.Empty;

            using var reader = new StreamReader(stream, detectEncodingFromByteOrderMarks: true);
            return Parse(reader.ReadToEnd());
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or BadImageFormatException)
        {
            return Values.Empty;
        }
    }
}
