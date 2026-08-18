namespace DescomprimirUI;

static class Program
{
    /// <summary>
    ///  The main entry point for the application.
    /// </summary>
    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--test")
        {
            RunTestMode().GetAwaiter().GetResult();
            return;
        }

        // To customize application configuration such as set high DPI settings or default font,
        // see https://aka.ms/applicationconfiguration.
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }    

    static async System.Threading.Tasks.Task RunTestMode()
    {
        System.Console.WriteLine("Iniciando prueba del motor en modo consola...");
        var engine = new DecompressorEngine();
        engine.OnLog += (msg, level) => System.Console.WriteLine($"[{level}] {msg}");
        engine.OnProgress += (proc, tot) => System.Console.WriteLine($"Progreso: {proc}/{tot}");

        string source = System.IO.Path.GetFullPath("test_workspace/source");
        string dest = System.IO.Path.GetFullPath("test_workspace/destination");

        await engine.RunDecompressionAsync(source, dest, 50, System.Threading.CancellationToken.None);
    }
}