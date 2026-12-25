using System.Globalization;
using System.Text;
using System.Text.Json;
using Invoicr.ConsoleApp;
using Invoicr.ConsoleApp.other;

//entry point projektu. Trochu modulární architektura.
// class Program
// {
//     static void Main(string[] args)
//     {
//         Console.OutputEncoding = Encoding.UTF8;
//         new cviceni01().Run();
//         //new InvoicrApp().Run();
//     }
// }



using Microsoft.SqlServer.Dac;

    class Program
    {
        static void Main(string[] args)
        {
            var dacpacPath = "/Users/jakubvesely/apavnz.dacpac";
            var outputPath = "/Users/jakubvesely/apavnz_dacpac";

            if (!Directory.Exists(outputPath))
            {
                Directory.CreateDirectory(outputPath);
            }

            Console.WriteLine("Unpacking {0} to {1}", dacpacPath, outputPath);
            using(DacPackage dacpac = DacPackage.Load(dacpacPath))
            {
                dacpac.Unpack(outputPath);
            }
        }
    }
