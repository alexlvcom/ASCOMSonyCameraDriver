using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace ASCOM.SonyMirrorless
{
    // Independent of the optional ASCOM trace setting. Logging must never break capture.
    internal static class DiagnosticLog
    {
        private static readonly object Sync = new object();
        private static readonly string Session = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N");

        internal static void Write(string message)
        {
            try
            {
                lock (Sync)
                {
                    string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ASCOM", "SonyMirrorless", "Logs");
                    Directory.CreateDirectory(directory);
                    string path = Path.Combine(directory, "capture-" + Session + ".log");
                    // Bound each session's disk usage while retaining the preceding segment.
                    if (File.Exists(path) && new FileInfo(path).Length > 10 * 1024 * 1024)
                    {
                        string previous = path + ".previous";
                        if (File.Exists(previous)) File.Delete(previous);
                        File.Move(path, previous);
                    }
                    using (Process process = Process.GetCurrentProcess())
                    {
                        File.AppendAllText(path, String.Format("{0:o} pid={1} thread={2} privateBytes={3} managedBytes={4} {5}{6}",
                            DateTime.UtcNow, process.Id, Thread.CurrentThread.ManagedThreadId,
                            process.PrivateMemorySize64, GC.GetTotalMemory(false), message, Environment.NewLine));
                    }
                }
            }
            catch (Exception) { /* A full disk or denied access must not interrupt imaging. */ }
        }
    }
}
