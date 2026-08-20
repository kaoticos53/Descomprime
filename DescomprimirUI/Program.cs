using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DescomprimirUI
{
    static class Program
    {
        /// <summary>
        /// Punto de entrada principal para la aplicación.
        /// </summary>
        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--test")
            {
                RunTestMode().GetAwaiter().GetResult();
                return;
            }

            // Manejo global de excepciones para evitar cierres abruptos
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) =>
            {
                MessageBox.Show(
                    $"Ocurrió un error inesperado en la interfaz gráfica:\n\n{e.Exception.Message}",
                    "Error de Ejecución",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            };

            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                if (e.ExceptionObject is Exception ex)
                {
                    MessageBox.Show(
                        $"Error crítico en el motor de ejecución:\n\n{ex.Message}",
                        "Error Crítico",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Stop);
                }
            };

            ApplicationConfiguration.Initialize();
            Application.Run(new MainForm());
        }

        static async Task RunTestMode()
        {
            Console.WriteLine("Iniciando prueba del motor en modo consola...");
            var engine = new DecompressorEngine();
            engine.OnLog += (msg, level) => Console.WriteLine($"[{level}] {msg}");
            engine.OnProgress += (proc, tot) => Console.WriteLine($"Progreso: {proc}/{tot}");

            string source = Path.GetFullPath("test_workspace/source");
            string dest = Path.GetFullPath("test_workspace/destination");

            await engine.RunDecompressionAsync(source, dest, 50, CancellationToken.None);
        }
    }
}