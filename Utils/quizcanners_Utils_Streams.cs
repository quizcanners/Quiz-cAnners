using System.IO;
using System.Threading;

namespace QuizCanners.Utils
{
    // Whole-buffer reads that Unity's .NET profile lacks (Stream.ReadExactly arrived in .NET 7).
    // One copy here instead of a private loop in every stream consumer (quiz, 2026-10-25).
    public static class QcStreams
    {
        // Bytes read; fewer than count only when the stream ends first.
        public static int ReadUpTo(Stream stream, byte[] buffer, int offset, int count)
        {
            int total = 0;
            while (total < count)
            {
                int read = stream.Read(buffer, offset + total, count - total);
                if (read <= 0) break;
                total += read;
            }
            return total;
        }

        // Fills count bytes or throws EndOfStreamException (with endMessage when given). The token is checked before each read.
        public static void ReadExactly(Stream stream, byte[] buffer, int offset, int count, string endMessage = null,
            CancellationToken token = default)
        {
            while (count > 0)
            {
                token.ThrowIfCancellationRequested();
                int read = stream.Read(buffer, offset, count);
                if (read <= 0) throw endMessage == null ? new EndOfStreamException() : new EndOfStreamException(endMessage);
                offset += read;
                count -= read;
            }
        }

        // False when the stream ends before count bytes; the buffer then holds a partial read.
        public static bool TryReadExactly(Stream stream, byte[] buffer, int offset, int count)
            => ReadUpTo(stream, buffer, offset, count) == count;
    }
}
