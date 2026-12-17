using System.Globalization;
using System.Text.RegularExpressions;

namespace SBBackup.Services;

/// <summary>
/// Parseo único de nombres físicos de base Bejerman con número de ejercicio
/// (<c>FACI0031</c> → prefijo <c>FACI</c> + ejercicio <c>0031</c>).
/// Antes esta lógica estaba repetida en varios archivos (<c>\d{4}$</c>).
/// </summary>
internal static class BejermanDatabaseNaming
{
    // Sufijo opcional de "copia" (FACI0031_OLD, FACI0031-bak, "FACI0031 copia"):
    // separador + al menos una letra. Así NO matchea SBDAMODE01___ (solo guiones bajos),
    // que es DEF. DERECHOS y se trata aparte.
    private const string CopySuffix = @"(?<suffix>[_\-\s]+[A-Za-z][A-Za-z0-9_\-\s]*)?";

    // Prefijo lazy: toma la PRIMERA corrida válida de dígitos (ABC0031_V2024 → ABC + 0031).
    private static readonly Regex PrefixAndFourDigits = new(
        @"^(?<prefix>.+?[A-Za-z_])(?<digits>\d{4})" + CopySuffix + "$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex PrefixAndAnyDigits = new(
        @"^(?<prefix>.+?[A-Za-z_])(?<digits>\d+)" + CopySuffix + "$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Separa prefijo (código de empresa) y dígitos del ejercicio. Prioriza 4 dígitos
    /// (Bejerman casi siempre usa 4); si no hay, acepta cualquier cantidad.
    /// </summary>
    public static bool TryParse(string? physicalName, out string prefix, out string digits)
    {
        prefix = "";
        digits = "";
        var name = physicalName?.Trim() ?? "";
        if (name.Length == 0)
            return false;

        var m4 = PrefixAndFourDigits.Match(name);
        if (m4.Success)
        {
            prefix = m4.Groups["prefix"].Value.Trim();
            digits = m4.Groups["digits"].Value;
            return prefix.Length > 0;
        }

        var m = PrefixAndAnyDigits.Match(name);
        if (!m.Success)
            return false;

        prefix = m.Groups["prefix"].Value.Trim();
        digits = m.Groups["digits"].Value;
        return prefix.Length > 0 && digits.Length > 0;
    }

    /// <summary>
    /// ¿Parece base de ejercicio? Termina en 4 dígitos (comportamiento histórico <c>\d{4}$</c>)
    /// o es PREFIJO + 4 dígitos + sufijo de copia (<c>FACI0031_OLD</c>).
    /// </summary>
    public static bool LooksLikeExerciseName(string? physicalName)
    {
        var name = physicalName?.Trim() ?? "";
        return name.Length > 0
               && (Regex.IsMatch(name, @"\d{4}$") || PrefixAndFourDigits.IsMatch(name));
    }

    /// <summary>Prefijos que identifican Gestión (SBDA/SBDP) y Sueldos y Jornales (SJ).</summary>
    public static bool HasGestionOrSueldosPrefix(string? physicalName)
    {
        var name = physicalName?.Trim() ?? "";
        return name.StartsWith("SBDA", StringComparison.OrdinalIgnoreCase)
               || name.StartsWith("SBDP", StringComparison.OrdinalIgnoreCase)
               || name.StartsWith("SJ", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Número de ejercicio de 4 dígitos del nombre (<c>FACI0031</c> → 31).</summary>
    public static bool TryGetFourDigitNumber(string? physicalName, out int number)
    {
        number = 0;
        var name = physicalName?.Trim() ?? "";
        var m = PrefixAndFourDigits.Match(name);
        if (m.Success)
            return int.TryParse(m.Groups["digits"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out number);

        // Nombres sin prefijo alfabético (solo dígitos, ej. "0031"): comportamiento previo \d{4}$.
        var tail = Regex.Match(name, @"(\d{4})$");
        return tail.Success
               && int.TryParse(tail.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out number);
    }
}
