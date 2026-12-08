using AAEmu.Commons.Utils;
using AAEmu.Commons.Utils.DB;
using AAEmu.Game.Core.Managers.Id;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Models.Game.Music;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Utils.DB;
using NLog;

namespace AAEmu.Game.Core.Managers;

public class MusicManager(IMusicIdManager musicIdManager, IItemManager itemManager) : Singleton<MusicManager>, IMusicManager
{
    private static Logger Logger { get; } = LogManager.GetCurrentClassLogger();

    private Dictionary<uint, SongData> _uploadQueue; // playerId, song
    private Dictionary<uint, SongData> _allSongs; // songId, song
    private Dictionary<uint, byte[]> _midiCache; // playerId, midi data
    private List<(byte Step, int NoteLength)> _noteLimits = []; // music_note_limits, by step

    public void Load()
    {
        _uploadQueue = [];
        _allSongs = [];
        _midiCache = [];
        LoadNoteLimits();

        using (var connection = MySQL.CreateConnection())
        {
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT * FROM music";
                command.Prepare();
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        var songData = new SongData
                        {
                            Id = reader.GetUInt32("id"),
                            AuthorId = reader.GetUInt32("author"),
                            Title = reader.GetString("title"),
                            Song = reader.GetString("song")
                        };
                        _allSongs.Add(songData.Id, songData);
                    }
                }
            }
        }
    }

    private void LoadNoteLimits()
    {
        _noteLimits = [];
        try
        {
            using var connection = SQLite.CreateConnection();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT step, note_length FROM music_note_limits ORDER BY step ASC";
            command.Prepare();
            using var sqliteReader = command.ExecuteReader();
            using var reader = new SQLiteWrapperReader(sqliteReader);
            while (reader.Read())
                _noteLimits.Add(((byte)reader.GetInt32("step"), reader.GetInt32("note_length")));
        }
        catch (Exception exception)
        {
            Logger.Error(exception, "Failed to load music_note_limits; composition limits are disabled");
        }
    }

    public bool Save(SongData songData)
    {
        songData.Id = musicIdManager.GetNextId();

        using (var connection = MySQL.CreateConnection())
        {
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "REPLACE INTO music (" +
                                      "`id`,`author`,`title`,`song` ) VALUES ( " +
                                      "@id, @author, @title, @song" +
                                      " )";
                command.Parameters.AddWithValue("@id", songData.Id);
                command.Parameters.AddWithValue("@author", songData.AuthorId);
                command.Parameters.AddWithValue("@title", songData.Title);
                command.Parameters.AddWithValue("@song", songData.Song);
                command.Prepare();
                if (command.ExecuteNonQuery() != 1)
                {
                    Logger.Warn("Error saving song to DB for {0} ({1})", songData.Title, songData.Id);
                    return false;
                }
            }
        }
        _allSongs.Add(songData.Id, songData);

        return true;
    }

    public void UploadSong(Character player, string title, string song, ulong itemId)
    {
        if (player == null)
            return;

        // The client's own save refusal is UserNoteCannotSave; it is the only error SaveNotes
        // shows. Reject invalid text, an oversized song and a paper the player does not own
        // before anything reaches the upload queue.
        if (!MusicNoteRules.IsValidText(title, song) || !MusicNoteRules.FitsTextColumn(song))
        {
            Logger.Warn("Player {0} ({1}) uploaded an invalid song ({2} chars, title '{3}')",
                player.Name, player.Id, song?.Length ?? 0, title);
            player.SendErrorMessage(ErrorMessageType.UserNoteCannotSave);
            return;
        }

        var artistryStep = player.Actability.Actabilities
            .TryGetValue(MusicNoteRules.ArtistryActabilityId, out var artistry)
            ? artistry.Step
            : (byte)0;
        var limit = MusicNoteRules.LimitForStep(_noteLimits, artistryStep);
        if (MusicNoteRules.ExceedsLimit(song, limit))
        {
            Logger.Warn("Player {0} ({1}) uploaded a {2} character song, Artistry step {3} limit is {4}",
                player.Name, player.Id, song.Length, artistryStep, limit);
            player.SendErrorMessage(ErrorMessageType.UserNoteCannotSave);
            return;
        }

        var sourceItem = itemManager.GetItemByItemId(itemId);
        if (sourceItem == null || sourceItem.OwnerId != player.Id)
        {
            Logger.Warn("Player {0} ({1}) uploaded notes for an item it does not own ({2})",
                player.Name, player.Id, itemId);
            player.SendErrorMessage(ErrorMessageType.UserNoteCannotSave);
            return;
        }

        if (!_uploadQueue.TryGetValue(player.Id, out var q))
        {
            q = new SongData();
            _uploadQueue.Add(player.Id, q);
        }
        q.AuthorId = player.Id;
        q.Title = title;
        q.Song = song;
        q.SourceItemId = itemId;
    }

    public bool CreateSheetMusic(Character player, Item sourceItem)
    {
        // Check if a valid owned item
        if (sourceItem == null || sourceItem.HoldingContainer == null || sourceItem.HoldingContainer.OwnerId != player.Id)
        {
            Logger.Warn("Player {0} ({1}) does not own the used source item", player.Name, player.Id);
            return false;
        }

        // Grab the related queued song (if any)
        if (!_uploadQueue.TryGetValue(player.Id, out var sud))
        {
            Logger.Warn("Player {0} ({1}) did not upload any music yet.", player.Name, player.Id);
            return false;
        }

        // Re-verify the composition limit: Artistry may have been downgraded between the
        // upload and the end of the item cast.
        var artistryStep = player.Actability.Actabilities
            .TryGetValue(MusicNoteRules.ArtistryActabilityId, out var artistry)
            ? artistry.Step
            : (byte)0;
        var compositionLimit = MusicNoteRules.LimitForStep(_noteLimits, artistryStep);
        if (MusicNoteRules.ExceedsLimit(sud.Song, compositionLimit))
        {
            _uploadQueue.Remove(player.Id);
            player.SendErrorMessage(ErrorMessageType.UserNoteCannotSave);
            Logger.Warn("Player {0} ({1}) can no longer save a {2} character song (Artistry step {3} limit {4})",
                player.Name, player.Id, sud.Song?.Length ?? 0, artistryStep, compositionLimit);
            return false;
        }

        if (player.Inventory.Bag.FreeSlotCount < 1)
        {
            player.SendErrorMessage(ErrorMessageType.BagFull);
            Logger.Warn("Player {0} ({1}) did not have enough space to aquire new music sheet {2} ({3})",
                player.Name, player.Id, sud.Title, sud.Id);
            return false;
        }

        // Save to DB
        if (Save(sud))
        {
            var sheet = (MusicSheetItem)itemManager.Create((uint)ItemConstants.SheetMusic, 1, 0, true);
            sheet.OwnerId = player.Id;
            sheet.MadeUnitId = player.Id;
            sheet.SongId = sud.Id;

            // Add Sheet Music to inventory
            if (!player.Inventory.Bag.AddOrMoveExistingItem(ItemTaskType.SaveMusicNotes, sheet))
            {
                Logger.Warn("Player {0} ({1}) had a unknown error when adding Sheet Music to inventory {2} ({3})",
                    player.Name, player.Id, sud.Title, sud.Id);
                return false;
            }

            // Consume Music Paper
            if (player.Inventory.Bag.ConsumeItem(ItemTaskType.SaveMusicNotes, sourceItem.TemplateId, 1, sourceItem) <= 0)
            {
                Logger.Warn("Failed to consume source item while creating music for Player {0} ({1}) item {2} ({3})",
                    player.Name, player.Id, sourceItem.Id, sourceItem.Template.Name);
            }
        }

        return true;
    }

    public SongData GetSongById(uint songId)
    {
        if (_allSongs.TryGetValue(songId, out var song))
            return song;
        return null;
    }

    public void CacheMidi(uint playerId, byte[] midiData)
    {
        _midiCache.Remove(playerId);
        _midiCache.Add(playerId, midiData);
    }

    public byte[] GetMidiCache(uint playerId)
    {
        if (_midiCache.TryGetValue(playerId, out var data))
            return data;
        return [];
    }
}
