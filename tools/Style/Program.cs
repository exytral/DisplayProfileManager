using System.IO;

namespace DisplayProfileManager.SourceStyle
{
    internal static class Program
    {
        private static int Main(string[] args) => StyleCommands.Run(args, Directory.GetCurrentDirectory());
    }
}
