using System.IO;
using IdleGrounds.Sim;

namespace IdleGrounds.Game
{
    /// <summary>
    /// Keeps the player's save file from before a schema change (ADR 0008: schema 6 moves every building). The copy lies next to
    /// the save as <c>idle-grounds-save.json.v5-backup</c> (v + the old schema). It is never overwritten: another old save with
    /// other contents gets <c>-2</c>, <c>-3</c>… Reset does not delete it.
    /// </summary>
    public static class SaveBackup
    {
        public const string FailedNotice = "The game is not saving: your old save could not be copied first. Is the disk full?";

        /// <summary>
        /// Call before the first write over <paramref name="path"/>. Returns the copy made, or null when none was needed (no file,
        /// already this schema, or the same copy is there). Throws when the copy fails: the caller must then not write.
        /// </summary>
        public static string KeepOldSchema(string path)
        {
            if (!File.Exists(path)) return null;
            byte[] old = File.ReadAllBytes(path);
            int schema = SaveCodec.PeekSchema(File.ReadAllText(path));
            if (schema >= GameState.SchemaVersion) return null;
            string stem = path + ".v" + schema + "-backup", to = stem;      // v0 = not a readable save: kept all the same
            for (int i = 2; File.Exists(to); i++)
            {
                if (Same(File.ReadAllBytes(to), old)) return null;
                to = stem + "-" + i;
            }
            string tmp = to + ".tmp";
            File.WriteAllBytes(tmp, old);
            if (!Same(File.ReadAllBytes(tmp), old)) throw new IOException("The copy of the old save is not complete: " + tmp);
            File.Move(tmp, to);
            return to;
        }

        static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}
