using System.Text.RegularExpressions;
using SBBackup.Services;
using Xunit;

namespace SBBackup.Tests;

/// <summary>
/// Red de seguridad antes de publicar el repositorio: ningún archivo de texto de la carpeta del proyecto
/// puede contener claves reales (API keys conocidas, ni los secretos con los que se compiló este exe).
/// </summary>
public sealed class RepositoryHygieneTests
{
    private static readonly string[] IgnoredFolders =
        ["bin", "obj", "publish", "publish_nuevo", ".git", ".vs", "_hashcheck", "node_modules"];

    private static readonly string[] TextExtensions =
        [".cs", ".csproj", ".sln", ".json", ".md", ".ps1", ".yml", ".yaml", ".config", ".txt", ".props", ".targets", ".editorconfig", ".gitignore", ".gitattributes"];

    private static readonly (string Name, Regex Pattern)[] KnownSecretPatterns =
    [
        ("API key de Groq", new Regex(@"gsk_[A-Za-z0-9]{20,}", RegexOptions.Compiled)),
        ("API key tipo OpenAI", new Regex(@"\bsk-[A-Za-z0-9_\-]{32,}", RegexOptions.Compiled)),
        ("Access key de AWS", new Regex(@"\bAKIA[0-9A-Z]{16}\b", RegexOptions.Compiled)),
        ("Token de GitHub", new Regex(@"\bgh[pousr]_[A-Za-z0-9]{30,}", RegexOptions.Compiled)),
        ("Clave privada", new Regex(@"-----BEGIN (RSA |EC |OPENSSH |DSA )?PRIVATE KEY-----", RegexOptions.Compiled))
    ];

    [Fact]
    public void Ningun_archivo_del_proyecto_contiene_claves_conocidas_ni_los_secretos_de_este_build()
    {
        var root = FindRepositoryRoot();
        if (root is null)
            return; // las pruebas corren fuera de la carpeta del proyecto: nada que revisar

        // Los secretos reales con los que se compiló ESTE exe (vacíos si se compiló sin secrets.json).
        var literals = new[] { LocalSecrets.SqlPassword, LocalSecrets.AiApiKey }
            .Where(s => s.Length >= 8)
            .ToArray();

        var problems = new List<string>();
        foreach (var file in EnumerateTextFiles(root))
        {
            string text;
            try
            {
                text = File.ReadAllText(file);
            }
            catch (IOException)
            {
                continue;
            }

            var relative = Path.GetRelativePath(root, file);
            foreach (var (name, pattern) in KnownSecretPatterns)
            {
                if (pattern.IsMatch(text))
                    problems.Add($"{relative}: parece contener una {name}");
            }

            foreach (var literal in literals)
            {
                if (text.Contains(literal, StringComparison.Ordinal))
                    problems.Add($"{relative}: contiene un secreto real (de secrets.json) escrito en el archivo");
            }
        }

        Assert.True(problems.Count == 0,
            "Hay datos sensibles dentro de la carpeta del proyecto (no se pueden publicar):\n  " +
            string.Join("\n  ", problems));
    }

    [Fact]
    public void El_archivo_de_secretos_de_ejemplo_no_trae_valores()
    {
        var root = FindRepositoryRoot();
        if (root is null)
            return;

        var example = Path.Combine(root, "secrets.example.json");
        Assert.True(File.Exists(example), "Falta secrets.example.json (plantilla de secretos).");

        var values = LocalSecrets.Parse(File.ReadAllText(example));
        Assert.Equal("", values.SqlPassword);
        Assert.Equal("", values.AiApiKey);
    }

    private static IEnumerable<string> EnumerateTextFiles(string root)
    {
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var dir = pending.Pop();
            foreach (var sub in Directory.EnumerateDirectories(dir))
            {
                var name = Path.GetFileName(sub);
                if (IgnoredFolders.Contains(name, StringComparer.OrdinalIgnoreCase))
                    continue;
                pending.Push(sub);
            }

            foreach (var file in Directory.EnumerateFiles(dir))
            {
                var ext = Path.GetExtension(file);
                var name = Path.GetFileName(file);
                if (TextExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase)
                    || TextExtensions.Contains(name, StringComparer.OrdinalIgnoreCase))
                    yield return file;
            }
        }
    }

    private static string? FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "SBBackup.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }

        return null;
    }
}
