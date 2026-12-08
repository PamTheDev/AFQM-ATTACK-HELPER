using System;

namespace AFQM_Attack_Tool
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length != 2)
            {
                Console.Error.WriteLine("Usage:");
                Console.Error.WriteLine("AttackParser.exe <input.gml> <output.json>");
                return 1;
            }

            string inputGmlPath = args[0];
            string outputJsonPath = args[1];

            bool success = GmlToJsonConverter.Convert(inputGmlPath, outputJsonPath);

            if (!success)
            {
                Console.Error.WriteLine("Conversion failed.");
                return 2;
            }

            Console.WriteLine("Conversion complete.");
            return 0;
        }
    }
}