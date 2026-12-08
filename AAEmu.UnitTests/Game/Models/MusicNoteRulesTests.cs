using AAEmu.Game.Models.Game.Music;

namespace AAEmu.UnitTests.Game.Models;

public class MusicNoteRulesTests
{
    private static readonly (byte Step, int NoteLength)[] Limits =
    [
        (0, 200), (1, 400), (2, 600), (3, 800), (4, 1000), (5, 1200),
        (6, 1400), (7, 1600), (8, 1800), (9, 5000), (10, 7000), (11, 10000)
    ];

    [Test]
    public async Task LimitForStep_UsesTheGreatestAuthoredStep()
    {
        await Assert.That(MusicNoteRules.LimitForStep(Limits, 0)).IsEqualTo(200);
        await Assert.That(MusicNoteRules.LimitForStep(Limits, 3)).IsEqualTo(800);
        await Assert.That(MusicNoteRules.LimitForStep(Limits, 9)).IsEqualTo(5000);
        await Assert.That(MusicNoteRules.LimitForStep(Limits, 11)).IsEqualTo(10000);
        await Assert.That(MusicNoteRules.LimitForStep(Limits, 42)).IsEqualTo(10000);
        await Assert.That(MusicNoteRules.LimitForStep([], 3)).IsEqualTo(0);
    }

    [Test]
    public async Task ExceedsLimit_NoLimitOrAtLimit_IsFalse()
    {
        await Assert.That(MusicNoteRules.ExceedsLimit("abcd", 0)).IsFalse();
        await Assert.That(MusicNoteRules.ExceedsLimit("abcd", 4)).IsFalse();
        await Assert.That(MusicNoteRules.ExceedsLimit("abcde", 4)).IsTrue();
    }

    [Test]
    public async Task IsValidText_RejectsBadInput()
    {
        await Assert.That(MusicNoteRules.IsValidText("Song", "do-re-mi")).IsTrue();
        await Assert.That(MusicNoteRules.IsValidText("", "notes")).IsFalse();
        await Assert.That(MusicNoteRules.IsValidText(new string('a', 129), "notes")).IsFalse();
        await Assert.That(MusicNoteRules.IsValidText("Song", "a\0b")).IsFalse();
        await Assert.That(MusicNoteRules.IsValidText("Song", "a\nb")).IsTrue();
        await Assert.That(MusicNoteRules.IsValidText("Song", "a\uD83D\uDE00b")).IsFalse();
    }

    [Test]
    public async Task FitsTextColumn_UsesUtf8Bytes()
    {
        await Assert.That(MusicNoteRules.FitsTextColumn(new string('a', MusicNoteRules.MaxSongUtf8Bytes))).IsTrue();
        await Assert.That(MusicNoteRules.FitsTextColumn(new string('a', MusicNoteRules.MaxSongUtf8Bytes + 1))).IsFalse();
        await Assert.That(MusicNoteRules.FitsTextColumn(null)).IsFalse();
    }
}
