#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// Editor-only development bridge. Does nothing unless the file AuditBackups/_bridge/ENABLED contains "1".
/// Executes explicit command files (cmd_*.txt) placed in AuditBackups/_bridge and writes res_*.txt.
/// Verbs are static methods of SpatialRiftBridgeCommands: public static string Verb(string args).
/// Never runs anything in a Player build.
/// </summary>
[InitializeOnLoad]
public static class SpatialRiftDevBridge
{
    public static readonly string Dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "AuditBackups", "_bridge"));
    static double next;
    static bool busy;

    public static bool Enabled
    {
        get
        {
            try { var f = Path.Combine(Dir, "ENABLED"); return File.Exists(f) && File.ReadAllText(f).Trim() == "1"; }
            catch { return false; }
        }
    }

    static SpatialRiftDevBridge()
    {
        EditorApplication.update += Poll;
        CompilationPipeline.assemblyCompilationFinished += OnCompiled;
        Application.logMessageReceivedThreaded += OnLog;
    }

    static void OnCompiled(string assembly, CompilerMessage[] messages)
    {
        if (!Enabled) return;
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine(DateTime.Now.ToString("HH:mm:ss") + " " + Path.GetFileName(assembly) + " messages=" + messages.Length);
            foreach (var m in messages) sb.AppendLine("  " + m.type + " " + m.file + ":" + m.line + " " + m.message);
            File.AppendAllText(Path.Combine(Dir, "compile_log.txt"), sb.ToString());
        }
        catch { }
    }

    static readonly object logLock = new object();
    static void OnLog(string condition, string stack, LogType type)
    {
        try
        {
            if (!File.Exists(Path.Combine(Dir, "ENABLED"))) return;
            var line = DateTime.Now.ToString("HH:mm:ss.fff") + " [" + type + "] " + condition;
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert || type == LogType.Warning)
                line += "\n    " + (stack ?? "").Replace("\n", "\n    ");
            lock (logLock) File.AppendAllText(Path.Combine(Dir, "console_log.txt"), line + "\n");
        }
        catch { }
    }

    static void Poll()
    {
        if (busy || EditorApplication.timeSinceStartup < next) return;
        next = EditorApplication.timeSinceStartup + 0.4;
        if (!Enabled) return;
        string[] files;
        try { files = Directory.GetFiles(Dir, "cmd_*.txt").OrderBy(f => f, StringComparer.Ordinal).ToArray(); }
        catch { return; }
        if (files.Length == 0) return;
        var file = files[0];
        string text;
        try { text = File.ReadAllText(file).Trim(); File.Delete(file); }
        catch { return; }
        var id = Path.GetFileNameWithoutExtension(file).Substring(4);
        busy = true;
        string result;
        try
        {
            int space = text.IndexOf(' ');
            string verb = space < 0 ? text : text.Substring(0, space);
            string args = space < 0 ? "" : text.Substring(space + 1);
            var method = typeof(SpatialRiftBridgeCommands).GetMethod(verb, BindingFlags.Public | BindingFlags.Static | BindingFlags.IgnoreCase);
            if (method == null) result = "UNKNOWN VERB " + verb;
            else result = (string)method.Invoke(null, new object[] { args });
        }
        catch (Exception e) { result = "EXCEPTION " + (e.InnerException ?? e); }
        finally { busy = false; }
        try { File.WriteAllText(Path.Combine(Dir, "res_" + id + ".txt"), DateTime.Now.ToString("HH:mm:ss") + "\n" + result); } catch { }
    }

    public static string RunProcess(string exe, string args, int timeoutMs = 60000)
    {
        var psi = new ProcessStartInfo(exe, args)
        {
            WorkingDirectory = Path.GetFullPath(Path.Combine(Application.dataPath, "..")),
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        using (var p = Process.Start(psi))
        {
            var o = p.StandardOutput.ReadToEndAsync();
            var e = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return "TIMEOUT"; }
            return "exit=" + p.ExitCode + "\n--stdout--\n" + o.Result + "\n--stderr--\n" + e.Result;
        }
    }
}
#endif
