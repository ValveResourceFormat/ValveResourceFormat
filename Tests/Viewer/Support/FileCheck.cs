using System.IO;

namespace Tests.Viewer
{
    internal static class FileCheck
    {
        /// <summary>Whether anything reads the file, so that other programs can't replace it.</summary>
        public static bool IsOpen(string path)
        {
            try
            {
                File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None).Dispose();
                return false;
            }
            catch (IOException)
            {
                return true;
            }
        }
    }
}
