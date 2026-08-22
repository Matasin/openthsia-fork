using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace Openthesia.Core.Midi;

/// <summary>
/// How long each file in the library plays for. The only way to know is to parse the file, which is
/// milliseconds each and far too slow for a list that redraws every frame — so a file is parsed once,
/// and again only if it changes on disk.
/// </summary>
public static class MidiDurations
{
    /// <summary>
    /// Files parsed in one frame. A folder of forty parsed at once is a visible stall, and the list
    /// fills in over the next few frames instead.
    /// </summary>
    private const int ParsesPerFrame = 4;

    private readonly record struct Entry(DateTime WrittenUtc, TimeSpan Duration);

    private static readonly Dictionary<string, Entry> _cache = new(StringComparer.OrdinalIgnoreCase);

    private static int _parsedThisFrame;

    /// <summary>Called once per frame by whoever is drawing a list of files.</summary>
    public static void BeginFrame() => _parsedThisFrame = 0;

    /// <summary>How long a file plays for, or null until it has been read.</summary>
    public static TimeSpan? For(string filePath)
    {
        DateTime written;
        try
        {
            written = File.GetLastWriteTimeUtc(filePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        if (_cache.TryGetValue(filePath, out var cached) && cached.WrittenUtc == written)
        {
            return cached.Duration;
        }

        if (_parsedThisFrame >= ParsesPerFrame)
        {
            return null;
        }

        _parsedThisFrame++;

        try
        {
            var midiFile = MidiFile.Read(filePath);
            var duration = midiFile.GetDuration<MetricTimeSpan>();
            _cache[filePath] = new Entry(written, TimeSpan.FromMicroseconds(duration.TotalMicroseconds));
        }
        catch (Exception)
        {
            /* A file that cannot be read has no length to show, and the reasons are many: the parser
               throws its own family of exceptions for anything malformed. The row still opens it,
               and fails loudly then. */
            _cache[filePath] = new Entry(written, TimeSpan.Zero);
        }

        return _cache[filePath].Duration;
    }
}
