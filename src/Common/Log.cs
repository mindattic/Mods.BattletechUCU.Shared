using System;
using System.IO;

namespace Mods.BattletechUCU.MechCommander.Shared
{
    /// <summary>Plain append-only log beside the mod (&lt;mod name&gt;.log, opened by each mod's Main.Init). Never throws.</summary>
    internal static class Log
    {
        static readonly object Gate = new object();
        static string _path;

        internal static void Open(string path)
        {
            _path = path;
            try { File.WriteAllText(path, ""); } catch { }
        }

        internal static void Info(string message) => Write("INFO ", message);

        internal static void Error(string message, Exception e = null) =>
            Write("ERROR", e == null ? message : message + Environment.NewLine + e);

        static void Write(string level, string message)
        {
            if (_path == null) return;
            lock (Gate)
            {
                try { File.AppendAllText(_path, DateTime.Now.ToString("HH:mm:ss.fff") + " " + level + " " + message + Environment.NewLine); }
                catch { }
            }
        }
    }
}
