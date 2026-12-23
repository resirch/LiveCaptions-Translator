using System.IO;

namespace LiveCaptionsTranslator.utils
{
    public static class AppPaths
    {
        /// <summary>
        /// The folder of the executable, where the settings and the history are kept.
        /// `AppContext.BaseDirectory` is not enough: a single-file build extracts itself into a temporary
        /// folder and reports that one, so the settings would be lost with every new version.
        /// </summary>
        public static string Directory { get; } = FindDirectory();

        public static string Combine(string fileName) => Path.Combine(Directory, fileName);

        private static string FindDirectory()
        {
            string? processPath = Environment.ProcessPath;
            bool isDotnetHost = string.Equals(
                Path.GetFileNameWithoutExtension(processPath), "dotnet", StringComparison.OrdinalIgnoreCase);
            string? directory = isDotnetHost ? null : Path.GetDirectoryName(processPath);
            return string.IsNullOrEmpty(directory) ? AppContext.BaseDirectory : directory;
        }
    }
}
