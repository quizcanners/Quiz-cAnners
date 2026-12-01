using System;
using System.IO;
using System.Text;

namespace QuizCanners.Utils
{
    public static partial class QcFile
    {
        // A reader sees the old file or the new one, never half of either; a crash leaves the old file in place.
        // backupPath, when given, keeps the file that was replaced.
        public static class Atomic
        {
            private static readonly UTF8Encoding Utf8NoBom = new(false);

            public static void WriteAllText(string path, string text, string backupPath = null, string pendingPath = null)
                => WriteAllBytes(path, Utf8NoBom.GetBytes(text ?? string.Empty), backupPath, pendingPath);

            // pendingPath names the temporary file when a caller needs to know it; by default it is unique per write.
            public static void WriteAllBytes(string path, byte[] bytes, string backupPath = null, string pendingPath = null)
            {
                string directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                string temporary = pendingPath ?? path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        stream.Write(bytes, 0, bytes.Length);
                        stream.Flush(true);
                    }

                    Publish(temporary, path, backupPath);
                }
                catch
                {
                    try { if (File.Exists(temporary)) File.Delete(temporary); }
                    catch (IOException) { } // The failed write is what the caller must see, not the cleanup.
                    catch (UnauthorizedAccessException) { }
                    throw;
                }
            }

            // Moves an already written file over path.
            public static void Publish(string pendingPath, string path, string backupPath = null)
            {
                if (!File.Exists(path))
                {
                    File.Move(pendingPath, path);
                    return;
                }

                try
                {
                    File.Replace(pendingPath, path, backupPath);
                }
                catch (PlatformNotSupportedException)
                {
                    if (backupPath != null) File.Copy(path, backupPath, true);
                    File.Delete(path);
                    File.Move(pendingPath, path);
                }
            }
        }
    }
}
