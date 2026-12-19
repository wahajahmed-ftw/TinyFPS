using System;
using System.IO;

namespace TinyFPS
{
    static class Log
    {
        static readonly object Gate = new object();
        static string filePath;

        public static string FilePath { get { return filePath; } }

        public static void Init(string dir)
        {
            filePath = Path.Combine(dir, "tinyfps.log");
            try
            {
                var fi = new FileInfo(filePath);
                if (fi.Exists && fi.Length > 512 * 1024) fi.Delete();
            }
            catch { }
        }

        public static void Write(string message)
        {
            if (filePath == null) return;
            lock (Gate)
            {
                try
                {
                    File.AppendAllText(filePath,
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + message + Environment.NewLine);
                }
                catch { }
            }
        }
    }
}
