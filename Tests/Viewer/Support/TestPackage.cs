using System.IO;
using ValvePak;

namespace Tests.Viewer
{
    internal static class TestPackage
    {
        /// <summary>Creates the bytes of a package with one file.</summary>
        /// <param name="filePath">Path of the file in the package.</param>
        /// <param name="fileData">Content of the file.</param>
        public static byte[] Create(string filePath, byte[] fileData)
        {
            using var package = new Package();
            package.AddFile(filePath, fileData);

            using var stream = new MemoryStream();
            package.Write(stream);

            return stream.ToArray();
        }
    }
}
