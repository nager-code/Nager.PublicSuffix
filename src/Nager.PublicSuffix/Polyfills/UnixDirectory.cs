#if !NET
using System.IO;
using System.Runtime.InteropServices;

namespace Nager.PublicSuffix.Polyfills
{
    /// <summary>
    /// Creates a directory with permissions on Linux and macOS,
    /// <c>Directory.CreateDirectory</c> with a <c>UnixFileMode</c> is only available as of .NET 7
    /// </summary>
    /// <remarks>
    /// The .NET Standard builds of the library are used by every application up to .NET 9, by Mono and by Unity.
    /// </remarks>
    internal static class UnixDirectory
    {
        //rwx------
        private const uint UserReadWriteExecute = 0x1C0;

        /// <summary>
        /// Creates the directory, only the user can access it (<c>rwx------</c>). A missing parent directory is created with the default permissions.
        /// The same as <c>Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute)</c> of .NET 7 and later.
        /// </summary>
        /// <param name="path">The path of the directory</param>
        /// <exception cref="IOException">The directory cannot be created</exception>
        public static void CreateUserOnlyDirectory(string path)
        {
            path = Path.GetFullPath(path);

            var parentPath = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(parentPath))
            {
                Directory.CreateDirectory(parentPath);
            }

            if (mkdir(path, UserReadWriteExecute) == 0)
            {
                return;
            }

            var errorNumber = Marshal.GetLastWin32Error();

            //Another process can create the directory at the same time
            if (!Directory.Exists(path))
            {
                throw new IOException($"The directory {path} cannot be created (errno {errorNumber})");
            }
        }

        [DllImport("libc", SetLastError = true)]
        private static extern int mkdir(string pathname, uint mode);
    }
}
#endif
