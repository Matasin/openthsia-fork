#if OT_MACOS
using System.Diagnostics;
using System.Text;

namespace Openthesia.Core.FileDialogs;

/// <summary>
/// Native macOS file pickers driven through AppleScript. Running them out of process keeps
/// the AppKit modal panel off Openthesia's render thread, which SDL owns.
/// </summary>
internal static class MacFileDialog
{
    public static string[]? OpenFiles(string? title, string? filter, string? initialDirectory, bool multiselect)
    {
        var script = new StringBuilder();
        script.Append("choose file");
        AppendPrompt(script, title);

        var extensions = ParseExtensions(filter);
        if (extensions.Count > 0)
        {
            script.Append(" of type {").Append(string.Join(", ", extensions.Select(Quote))).Append('}');
        }

        AppendDefaultLocation(script, initialDirectory);

        if (multiselect)
        {
            script.Append(" with multiple selections allowed");
        }

        var result = Run($"set _sel to {script}", PathsOf(multiselect));
        if (result == null)
        {
            // A type filter the running macOS build rejects must not look like a cancelled dialog.
            if (extensions.Count == 0)
            {
                return null;
            }

            var fallback = new StringBuilder("choose file");
            AppendPrompt(fallback, title);
            AppendDefaultLocation(fallback, initialDirectory);
            if (multiselect)
            {
                fallback.Append(" with multiple selections allowed");
            }

            result = Run($"set _sel to {fallback}", PathsOf(multiselect));
            if (result == null)
            {
                return null;
            }
        }

        var files = result.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return files.Length > 0 ? files : null;
    }

    public static string? SaveFile(string? title, string? defaultName, string? initialDirectory)
    {
        var script = new StringBuilder("choose file name");
        AppendPrompt(script, title);

        if (!string.IsNullOrEmpty(defaultName))
        {
            script.Append(" default name ").Append(Quote(defaultName));
        }

        AppendDefaultLocation(script, initialDirectory);

        return Run($"set _sel to {script}", "return POSIX path of _sel")?.Trim();
    }

    public static string? PickFolder(string? title, string? initialDirectory)
    {
        var script = new StringBuilder("choose folder");
        AppendPrompt(script, title);
        AppendDefaultLocation(script, initialDirectory);

        return Run($"set _sel to {script}", "return POSIX path of _sel")?.Trim();
    }

    private static string PathsOf(bool multiselect) => multiselect
        ? """
          set _out to ""
          repeat with _f in _sel
              set _out to _out & POSIX path of _f & linefeed
          end repeat
          return _out
          """
        : "return POSIX path of _sel";

    private static void AppendPrompt(StringBuilder script, string? title)
    {
        if (!string.IsNullOrEmpty(title))
        {
            script.Append(" with prompt ").Append(Quote(title));
        }
    }

    private static void AppendDefaultLocation(StringBuilder script, string? initialDirectory)
    {
        if (!string.IsNullOrEmpty(initialDirectory) && Directory.Exists(initialDirectory))
        {
            script.Append(" default location POSIX file ").Append(Quote(initialDirectory));
        }
    }

    /// <summary>
    /// Extracts extensions from a Win32 filter such as "midi files (*.mid)|*.mid".
    /// </summary>
    private static List<string> ParseExtensions(string? filter)
    {
        var extensions = new List<string>();
        if (string.IsNullOrEmpty(filter))
        {
            return extensions;
        }

        foreach (var part in filter.Split(['|', '\0', ';'], StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = part.Trim();
            if (!trimmed.StartsWith("*.", StringComparison.Ordinal))
            {
                continue;
            }

            var extension = trimmed[2..];
            if (extension.Length > 0 && extension != "*" && !extensions.Contains(extension))
            {
                extensions.Add(extension);
            }
        }

        return extensions;
    }

    private static string Quote(string value) => $"\"{value.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"";

    /// <summary>Returns null when the user cancels or AppleScript fails.</summary>
    private static string? Run(params string[] lines)
    {
        var startInfo = new ProcessStartInfo("/usr/bin/osascript")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };

        foreach (var line in lines)
        {
            startInfo.ArgumentList.Add("-e");
            startInfo.ArgumentList.Add(line);
        }

        using var process = Process.Start(startInfo);
        if (process == null)
        {
            return null;
        }

        string output = process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        process.WaitForExit();

        return process.ExitCode == 0 ? output : null;
    }
}
#endif
