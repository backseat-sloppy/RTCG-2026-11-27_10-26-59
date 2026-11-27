using System.IO;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

// Editor-only helper in its own assembly: mirrors compiler messages and console
// errors/warnings into <project>/Logs/RTCG_*.txt so they can be inspected outside Unity.
[InitializeOnLoad]
static class RTCGLogDump
{
    static readonly string Dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs"));
    static readonly string CompilePath = Path.Combine(Dir, "RTCG_compile.txt");
    static readonly string ConsolePath = Path.Combine(Dir, "RTCG_console.txt");

    static RTCGLogDump()
    {
        Directory.CreateDirectory(Dir);
        CompilationPipeline.compilationStarted += _ => File.WriteAllText(CompilePath, "compilation started " + System.DateTime.Now + "\n");
        CompilationPipeline.assemblyCompilationFinished += (asm, msgs) =>
        {
            using (var w = File.AppendText(CompilePath))
            {
                w.WriteLine($"== {Path.GetFileName(asm)}: {msgs.Length} messages");
                foreach (var m in msgs)
                    w.WriteLine($"{m.type} {m.file}({m.line},{m.column}): {m.message}");
            }
        };
        Application.logMessageReceived -= OnLog;
        Application.logMessageReceived += OnLog;
        File.AppendAllText(ConsolePath, $"--- domain reload {System.DateTime.Now:HH:mm:ss} ---\n");
    }

    static void OnLog(string msg, string stack, LogType type)
    {
        bool keep = type != LogType.Log || msg.StartsWith("[RTCG]") || msg.StartsWith("[Pictorial]") || msg.StartsWith("[MonkeySetup]");
        if (!keep) return;
        string s = $"{System.DateTime.Now:HH:mm:ss} {type}: {msg}\n";
        if (type == LogType.Exception || type == LogType.Error) s += stack + "\n";
        try { File.AppendAllText(ConsolePath, s); } catch { }
    }
}
