using System;

namespace NeonVoid.Progression.Save
{
    /// <summary>What a save slot looks like from the title screen, without opening it.</summary>
    public enum SaveSlotPeekState
    {
        /// <summary>No snapshot and no backup: choosing it starts a new vaccine.</summary>
        Empty = 0,

        /// <summary>A verified snapshot whose vaccine is alive.</summary>
        Ready = 1,

        /// <summary>A verified snapshot whose vaccine reached 최종 파기.</summary>
        Destroyed = 2,

        /// <summary>
        /// The snapshot is missing or damaged but the backup verifies. Opening the slot recovers
        /// from the backup (SaveStore's own rule); the peek shows the backup's contents.
        /// </summary>
        NeedsRecovery = 3,

        /// <summary>
        /// Neither file verifies, or the file belongs to another schema or product. Opening it
        /// halts rather than overwrite anything, so the title refuses to start it.
        /// </summary>
        Unreadable = 4,
    }

    /// <summary>A read-only summary of one slot.</summary>
    public readonly struct SaveSlotPeek
    {
        public readonly string SlotId;
        public readonly SaveSlotPeekState State;

        /// <summary>The verified document shown, or null for Empty and Unreadable.</summary>
        public readonly SaveDocument Document;

        public readonly string Detail;
        public readonly bool HasAbandonedTemp;

        public bool CanDelete => State != SaveSlotPeekState.Empty || HasAbandonedTemp;

        public SaveSlotPeek(string slotId, SaveSlotPeekState state, SaveDocument document, string detail,
            bool hasAbandonedTemp = false)
        {
            SlotId = slotId;
            State = state;
            Document = document;
            Detail = detail ?? string.Empty;
            HasAbandonedTemp = hasAbandonedTemp;
        }

        /// <summary>
        /// Whether choosing this slot may start the game. Only an unreadable slot is refused:
        /// a destroyed one is handed to the slot bootstrap, whose existing policy decides
        /// whether a successor is created - this screen does not get to change that.
        /// </summary>
        public bool CanStart => State != SaveSlotPeekState.Unreadable;
    }

    /// <summary>
    /// The slots the title offers, and a peek that reads them without writing anything.
    /// <para>
    /// <see cref="SaveStore.Open"/> is not used here on purpose: it creates the directory and
    /// discards an abandoned temp file, and a menu that the player only looked at must leave
    /// the disk exactly as it found it.
    /// </para>
    /// </summary>
    public static class SaveSlotCatalog
    {
        /// <summary>[초안] three slots, as in most roguelites with save files.</summary>
        public static readonly string[] SlotIds = { "slot-1", "slot-2", "slot-3" };

        public static bool IsOffered(string slotId) => Array.IndexOf(SlotIds, slotId) >= 0;

        /// <summary>The 1-based number shown for a slot id, or 0 for one this catalog does not offer.</summary>
        public static int NumberOf(string slotId) => Array.IndexOf(SlotIds, slotId) + 1;

        /// <summary>Deletes the selected Unity slot's live and recovery files.</summary>
        public static void Delete(ISaveFileSystem files, string root, string slotId)
        {
            if (files == null)
                throw new ArgumentNullException(nameof(files));
            if (!IsOffered(slotId))
                throw new ArgumentException("Unknown save slot.", nameof(slotId));

            SaveSlotLayout layout = SaveSlotLayout.Under(root, slotId);
            // Keep the sole recoverable copy until the final operation. Check every
            // deletion before advancing, so an incomplete cleanup cannot be reported
            // as success or remove the good copy while an unwanted backup remains.
            bool usesBackup = Peek(files, root, slotId).State == SaveSlotPeekState.NeedsRecovery;
            DeleteVerified(files, layout.TempPath);
            DeleteVerified(files, usesBackup ? layout.SnapshotPath : layout.BackupPath);
            DeleteVerified(files, usesBackup ? layout.BackupPath : layout.SnapshotPath);
        }

        private static void DeleteVerified(ISaveFileSystem files, string path)
        {
            files.Delete(path);
            if (files.Exists(path))
                throw new SaveIoException($"Delete did not remove '{path}'.");
        }

        public static SaveSlotPeek Peek(ISaveFileSystem files, string root, string slotId)
        {
            if (files == null)
                throw new ArgumentNullException(nameof(files));

            SaveSlotLayout layout = SaveSlotLayout.Under(root, slotId);
            try
            {
                bool hasSnapshot = files.Exists(layout.SnapshotPath);
                bool hasBackup = files.Exists(layout.BackupPath);
                if (!hasSnapshot && !hasBackup)
                    return new SaveSlotPeek(slotId, SaveSlotPeekState.Empty, null, "빈 슬롯",
                        hasAbandonedTemp: files.Exists(layout.TempPath));

                SaveParseResult snapshot = hasSnapshot
                    ? SaveSerialization.Verify(files.ReadAllText(layout.SnapshotPath))
                    : SaveParseResult.Failure(SaveParseVerdict.Unreadable, "no snapshot");

                if (snapshot.Ok)
                    return Verified(slotId, snapshot.Document, recovered: false);

                // Same rule as SaveStore.Open: a future/older schema or a foreign file is never
                // answered with the backup, because that would be a silent rollback.
                if (IsSafeRefusal(snapshot.Verdict))
                    return new SaveSlotPeek(slotId, SaveSlotPeekState.Unreadable, null, snapshot.Detail);

                if (hasBackup)
                {
                    SaveParseResult backup = SaveSerialization.Verify(files.ReadAllText(layout.BackupPath));
                    if (backup.Ok)
                        return Verified(slotId, backup.Document, recovered: true);
                }

                return new SaveSlotPeek(slotId, SaveSlotPeekState.Unreadable, null, snapshot.Detail);
            }
            catch (SaveIoException e)
            {
                return new SaveSlotPeek(slotId, SaveSlotPeekState.Unreadable, null, e.Message);
            }
        }

        private static SaveSlotPeek Verified(string slotId, SaveDocument document, bool recovered)
        {
            if (!string.IsNullOrEmpty(document.saveSlotId) && document.saveSlotId != slotId)
            {
                return new SaveSlotPeek(slotId, SaveSlotPeekState.Unreadable, null,
                    $"이 파일은 '{document.saveSlotId}' 슬롯의 것입니다");
            }

            if (recovered)
                return new SaveSlotPeek(slotId, SaveSlotPeekState.NeedsRecovery, document, "백업에서 복구됩니다");

            bool alive = document.vaccine != null && document.vaccine.alive;
            return new SaveSlotPeek(slotId,
                alive ? SaveSlotPeekState.Ready : SaveSlotPeekState.Destroyed, document, string.Empty);
        }

        private static bool IsSafeRefusal(SaveParseVerdict verdict) =>
            verdict == SaveParseVerdict.FutureSchema || verdict == SaveParseVerdict.OlderSchema ||
            verdict == SaveParseVerdict.ForeignProduct || verdict == SaveParseVerdict.ForeignSlot;
    }

    /// <summary>
    /// The slot the title screen chose, carried into the loop scene.
    /// <para>
    /// A static rather than a scene object because the title and the loop are different scenes,
    /// and <see cref="VaccineSaveDirector"/> prepares its slot in Awake - before anything in the
    /// loop scene could hand it one. With no choice (the loop scene started directly from the
    /// editor) the director keeps its serialized slot, which is how it has always behaved.
    /// </para>
    /// </summary>
    public static class SaveSlotSelection
    {
        public static string ChosenSlotId { get; private set; }

        public static bool HasChoice => !string.IsNullOrEmpty(ChosenSlotId);

        public static void Choose(string slotId)
        {
            if (!SaveSlotCatalog.IsOffered(slotId))
                throw new ArgumentException($"'{slotId}' is not a slot the title offers.", nameof(slotId));
            ChosenSlotId = slotId;
        }

        public static void Clear() => ChosenSlotId = null;

        /// <summary>Enter Play Mode with domain reload off must not inherit the last session's choice.</summary>
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForNewPlaySession() => Clear();
    }
}
