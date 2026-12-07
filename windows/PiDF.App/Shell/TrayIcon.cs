using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PiDF.App.Shell;

/// <summary>Estado que muestra el icono de la bandeja.</summary>
public enum TrayState
{
    /// <summary>Sin sesión o servidor detenido.</summary>
    Stopped,

    /// <summary>Servidor activo e imprimiendo.</summary>
    Running,

    /// <summary>Hay un problema (sesión caducada, sin red…).</summary>
    Problem,
}

/// <summary>
/// Icono de la bandeja del sistema: deja πDF imprimiendo con la ventana cerrada y da
/// acceso rápido a abrir la app, encender o apagar el servidor y salir.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private const int LongitudMaximaTexto = 63;
    private static readonly Color ColorActivo = Color.FromArgb(76, 209, 55);
    private static readonly Color ColorProblema = Color.FromArgb(232, 65, 24);

    private readonly NotifyIcon _icon;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _servidor;
    private readonly ToolStripMenuItem _estado;
    private readonly ToolStripMenuItem _cuenta;
    private readonly Icon? _normal;
    private readonly Icon? _activo;
    private readonly Icon? _problema;

    public TrayIcon(string nombre)
    {
        _normal = CargarIcono();
        _activo = Pintar(_normal, ColorActivo);
        _problema = Pintar(_normal, ColorProblema);

        var abrir = new ToolStripMenuItem("Abrir πDF", null, (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty))
        {
            Font = new Font(SystemFonts.MenuFont ?? SystemFonts.DefaultFont, FontStyle.Bold),
        };

        _cuenta = new ToolStripMenuItem("Cuenta: sin sesión.")
        {
            Enabled = false,
        };

        var cuenta = new ToolStripMenuItem("Mi cuenta y equipos", null, (_, _) => AccountRequested?.Invoke(this, EventArgs.Empty));
        var impresoras = new ToolStripMenuItem("Compartir impresoras", null, (_, _) => SharePrintersRequested?.Invoke(this, EventArgs.Empty));

        _servidor = new ToolStripMenuItem("Servidor: activar");
        _servidor.Click += (_, _) => ToggleServerRequested?.Invoke(this, EventArgs.Empty);

        _estado = new ToolStripMenuItem("Sin sesión.") { Enabled = false };

        var salir = new ToolStripMenuItem("Salir", null, (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty));

        _menu = new ContextMenuStrip();
        _menu.Items.AddRange(
        [
            abrir,
            new ToolStripSeparator(),
            _cuenta,
            cuenta,
            impresoras,
            new ToolStripSeparator(),
            _servidor,
            _estado,
            new ToolStripSeparator(),
            salir,
        ]);

        _icon = new NotifyIcon
        {
            Icon = _normal,
            Text = Recortar(nombre, LongitudMaximaTexto),
            Visible = true,
            ContextMenuStrip = _menu,
        };

        _icon.DoubleClick += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Se pide abrir la ventana principal.</summary>
    public event EventHandler? OpenRequested;

    /// <summary>Se pide abrir la ventana de la cuenta.</summary>
    public event EventHandler? AccountRequested;

    /// <summary>Se pide abrir la ventana de la cuenta en las impresoras compartidas.</summary>
    public event EventHandler? SharePrintersRequested;

    /// <summary>Se pide encender o apagar el servidor de impresión.</summary>
    public event EventHandler? ToggleServerRequested;

    /// <summary>Se pide cerrar πDF de verdad.</summary>
    public event EventHandler? ExitRequested;

    /// <summary>Texto de la cuenta en el menú: el correo si hay sesión, o «sin sesión».</summary>
    public void SetSession(bool signedIn, string email)
    {
        _cuenta.Text = signedIn && !string.IsNullOrWhiteSpace(email)
            ? Recortar($"Cuenta: {email}", 70)
            : "Cuenta: sin sesión.";
    }

    public void SetState(TrayState state, string detalle)
    {
        _icon.Icon = state switch
        {
            TrayState.Running => _activo ?? _normal,
            TrayState.Problem => _problema ?? _normal,
            _ => _normal,
        };

        _servidor.Text = state == TrayState.Running ? "Servidor: detener" : "Servidor: activar";
        _estado.Text = Recortar(detalle, 80);
        _icon.Text = Recortar(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"πDF — {detalle}"), LongitudMaximaTexto);
    }

    public void Notify(string titulo, string texto)
        => _icon.ShowBalloonTip(5000, titulo, texto, ToolTipIcon.Info);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _menu.Dispose();
        _activo?.Dispose();
        _problema?.Dispose();
        _normal?.Dispose();
    }

    private static string Recortar(string texto, int maximo)
        => texto.Length <= maximo ? texto : texto[..(maximo - 1)] + "…";

    private static Icon? CargarIcono()
    {
        try
        {
            var ruta = Environment.ProcessPath;
            return string.IsNullOrEmpty(ruta) ? null : Icon.ExtractAssociatedIcon(ruta);
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>Copia el icono con un punto de color para indicar el estado de un vistazo.</summary>
    private static Icon? Pintar(Icon? original, Color color)
    {
        if (original is null)
        {
            return null;
        }

        try
        {
            using var bitmap = original.ToBitmap();
            using var graphics = Graphics.FromImage(bitmap);
            using var brush = new SolidBrush(color);

            var diametro = Math.Max(7, bitmap.Width / 3);
            graphics.FillEllipse(brush, bitmap.Width - diametro, bitmap.Height - diametro, diametro - 1, diametro - 1);

            var handle = bitmap.GetHicon();
            try
            {
                using var temporal = Icon.FromHandle(handle);
                return (Icon)temporal.Clone();
            }
            finally
            {
                _ = DestroyIcon(handle);
            }
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (ExternalException)
        {
            return null;
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr handle);
}
