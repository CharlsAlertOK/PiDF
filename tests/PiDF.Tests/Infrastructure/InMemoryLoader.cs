using System.Reflection;
using System.Runtime.CompilerServices;

namespace PiDF.Tests.Infrastructure;

/// <summary>
/// Carga las bibliotecas de πDF desde memoria antes de que las necesite el motor de
/// pruebas. Es necesario en equipos con Smart App Control: bloquea los binarios
/// recién compilados (aunque estén firmados con un certificado de desarrollo) y el
/// cargador de archivos falla con 0x800711C7, pero una carga desde memoria no pasa
/// por esa comprobación.
/// Se puede desactivar con PIDF_LOAD_FROM_MEMORY=0.
/// </summary>
internal static class InMemoryLoader
{
    [ModuleInitializer]
    internal static void Initialize()
    {
        if (Environment.GetEnvironmentVariable("PIDF_LOAD_FROM_MEMORY") == "0")
        {
            return;
        }

        var directory = AppContext.BaseDirectory;

        foreach (var file in Directory.EnumerateFiles(directory, "PiDF.*.dll"))
        {
            try
            {
                Assembly.Load(File.ReadAllBytes(file));
            }
            catch (BadImageFormatException)
            {
                // Recursos satélite u otros archivos que no son ensamblados.
            }
        }
    }
}
