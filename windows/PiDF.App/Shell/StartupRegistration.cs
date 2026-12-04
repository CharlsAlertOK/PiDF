using Microsoft.Win32;

namespace PiDF.App.Shell;

/// <summary>
/// Alta y baja de πDF en el arranque de Windows, solo para el usuario actual.
/// Se arranca con <c>--tray</c> para que la ventana no aparezca encima.
/// </summary>
public static class StartupRegistration
{
    private const string RutaClave = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string NombreValor = "PiDF";

    public static bool IsEnabled()
    {
        try
        {
            using var clave = Registry.CurrentUser.OpenSubKey(RutaClave);
            return clave?.GetValue(NombreValor) is string valor && valor.Length > 0;
        }
        catch (System.Security.SecurityException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static void Set(bool enabled)
    {
        try
        {
            using var clave = Registry.CurrentUser.CreateSubKey(RutaClave);
            if (clave is null)
            {
                return;
            }

            if (!enabled)
            {
                clave.DeleteValue(NombreValor, throwOnMissingValue: false);
                return;
            }

            var ejecutable = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(ejecutable))
            {
                clave.SetValue(NombreValor, $"\"{ejecutable}\" --tray");
            }
        }
        catch (System.Security.SecurityException)
        {
            // Sin permiso para el registro: la opción queda simplemente sin efecto.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
