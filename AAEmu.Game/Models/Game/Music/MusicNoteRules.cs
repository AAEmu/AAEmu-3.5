using System.Text;

namespace AAEmu.Game.Models.Game.Music;

/// <summary>Upload rules of a player-composed song.</summary>
public static class MusicNoteRules
{
    /// <summary>Actability group 33 (Artistry).</summary>
    public const uint ArtistryActabilityId = 33;

    /// <summary>Maximum title length in characters.</summary>
    public const int MaxTitleLength = 128;

    /// <summary>MySQL TEXT limit for the note string (UTF-8 bytes).</summary>
    public const int MaxSongUtf8Bytes = 65535;

    /// <summary>
    /// The composition limit (<c>music_note_limits.note_length</c>) for an Artistry step: the
    /// greatest authored step not above the current one.
    /// </summary>
    public static int LimitForStep(IReadOnlyList<(byte Step, int NoteLength)> limits, int step)
    {
        if (limits == null)
            return 0;

        var limit = 0;
        foreach (var (authorStep, noteLength) in limits)
        {
            if (authorStep > step)
                break;
            limit = noteLength;
        }

        return limit;
    }

    /// <summary>Whether the title and notes may be stored (UTF-16, no control/surrogate chars).</summary>
    public static bool IsValidText(string title, string song)
    {
        if (string.IsNullOrEmpty(title) || title.Length > MaxTitleLength || song == null)
            return false;

        return IsValidBody(title) && IsValidBody(song);
    }

    /// <summary>Whether the song is longer than the composition limit (0 = no known limit).</summary>
    public static bool ExceedsLimit(string song, int limit) =>
        limit > 0 && (song?.Length ?? 0) > limit;

    /// <summary>Whether the note string fits in a MySQL TEXT column (UTF-8 bytes).</summary>
    public static bool FitsTextColumn(string song) =>
        song != null && Encoding.UTF8.GetByteCount(song) <= MaxSongUtf8Bytes;

    private static bool IsValidBody(string text)
    {
        foreach (var ch in text)
        {
            // The client's music editor and the DB layer reject 4-byte UTF-8 characters and
            // control characters other than the whitespace line breaks.
            if (char.IsSurrogate(ch))
                return false;
            if (char.IsControl(ch) && ch is not ('\r' or '\n' or '\t'))
                return false;
        }

        return true;
    }
}
