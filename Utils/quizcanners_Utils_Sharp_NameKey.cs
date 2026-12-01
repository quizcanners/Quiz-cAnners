using System;
using System.Runtime.CompilerServices;

namespace QuizCanners.Utils
{
    public static partial class QcSharp
    {
        public static string TRIM_TO_UPPER_KEY(this string name)
        {
            if (string.IsNullOrEmpty(name))
                return string.Empty;

            int start = 0;
            int end = name.Length - 1;

            while (start <= end && !IsNameChar(name[start]))
                start++;

            while (end >= start && !IsNameChar(name[end]))
                end--;

            if (start > end)
                return string.Empty;

            int length = end - start + 1;

            return string.Create(length, (name, start), static (span, state) =>
            {
                string source = state.name;
                int src = state.start;

                for (int i = 0; i < span.Length; i++)
                {
                    char c = source[src + i];

                    // Fast ASCII uppercase
                    if ((uint)(c - 'a') <= ('z' - 'a'))
                        c = (char)(c - 32);
                    else
                        c = char.ToUpperInvariant(c);

                    span[i] = c;
                }
            });
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsNameChar(char c)
        {
            // Fast ASCII path first
            if ((uint)(c - 'A') <= ('Z' - 'A')) return true;
            if ((uint)(c - 'a') <= ('z' - 'a')) return true;
            if ((uint)(c - '0') <= ('9' - '0')) return true;
            if (c == '_') return true; // keep underscore if you want

            // Fallback for Unicode letters/digits
            return char.IsLetterOrDigit(c);
        }
    }
}
