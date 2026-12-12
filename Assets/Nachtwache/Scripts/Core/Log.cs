using System;

namespace Nachtwache.Core
{
    /// <summary>
    /// Engine-independent logging. The Unity layer routes this to Debug.Log
    /// (see Game/Bootstrap.cs); outside Unity it writes to the console.
    /// </summary>
    public static class Log
    {
        public static Action<string> InfoSink = s => Console.WriteLine(s);
        public static Action<string> WarnSink = s => Console.WriteLine("WARN " + s);
        public static Action<string> ErrorSink = s => Console.Error.WriteLine("ERROR " + s);

        public static void Info(string s) => InfoSink?.Invoke(s);
        public static void Warn(string s) => WarnSink?.Invoke(s);
        public static void Error(string s) => ErrorSink?.Invoke(s);
    }
}
