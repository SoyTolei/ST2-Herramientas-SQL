namespace SBBackup.Services;

/// <summary>
/// Credenciales SQL por defecto acordadas con sistemas; si fallan se intenta Windows.
/// El usuario es público (es el estándar de Bejerman); la CLAVE no está en el código: sale de
/// <see cref="LocalSecrets"/> (archivo por usuario incrustado al compilar, fuera del repositorio).
/// </summary>
internal static class BejermanSqlDefaults
{
    internal const string User = "bejerman";

    /// <summary>Clave estándar del login <see cref="User"/>; vacía si el exe se compiló sin secrets.json.</summary>
    internal static string Password => LocalSecrets.SqlPassword;

    /// <summary>false si no hay clave disponible: entonces no se intenta el login SQL estándar.</summary>
    internal static bool IsConfigured => Password.Length > 0;
}
