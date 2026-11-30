using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace QuizCanners.Utils
{
    // Exceptions a caller decided are safe to ignore. They are still counted, so diagnostics can show a site that fails a lot.
    public static class QcIgnored
    {
        private static readonly Dictionary<string, int> PerSite = new();
        private static int _total;

        public static int Total => Volatile.Read(ref _total);

        // site: where it was ignored, e.g. nameof(MyClass) + "." + nameof(Method). Safe from any thread.
        public static void Record(Exception exception, string site)
        {
            Interlocked.Increment(ref _total);
            lock (PerSite)
            {
                PerSite.TryGetValue(site ?? "?", out int count);
                PerSite[site ?? "?"] = count + 1;
            }
        }

        public static List<KeyValuePair<string, int>> BySite()
        {
            lock (PerSite)
            {
                var list = new List<KeyValuePair<string, int>>(PerSite);
                list.Sort((a, b) => b.Value.CompareTo(a.Value));
                return list;
            }
        }
    }

    public static class QcTask
    {
        private static int _failed;

        public static int Failed => Volatile.Read(ref _failed);

        // Task.Run for work nobody awaits. A throw is logged once per call site and counted instead of vanishing.
        public static Task RunObserved(Action work, [CallerFilePath] string file = null, [CallerLineNumber] int line = 0)
            => Task.Run(() => Observe(work, file, line));

        public static Task RunObserved(Func<Task> work, [CallerFilePath] string file = null, [CallerLineNumber] int line = 0)
            => Task.Run(() => ObserveAsync(work, file, line));

        private static void Observe(Action work, string file, int line)
        {
            try { work(); }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Failure(ex, file, line); }
        }

        private static async Task ObserveAsync(Func<Task> work, string file, int line)
        {
            try { await work().ConfigureAwait(false); }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Failure(ex, file, line); }
        }

        private static void Failure(Exception ex, string file, int line)
        {
            Interlocked.Increment(ref _failed);
            string site = System.IO.Path.GetFileName(file?.Replace('\\', '/')) + ":" + line;
            QcIgnored.Record(ex, site);
            QcLog.ChillLogger.LogErrorOnce("Background task failed at " + site + ": " + ex, "QcTask." + site);
        }
    }
}
