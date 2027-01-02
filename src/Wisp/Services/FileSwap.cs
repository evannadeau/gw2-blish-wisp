using System;
using System.IO;
using System.Threading;

namespace Wisp.Services
{
    // Puts a finished file in another's place, so there's never half a file under that name.
    public static class FileSwap
    {
        public const int Attempts = 5;

        // backup: where the old one goes, or null to drop it.
        public static void Into(string temp, string path, string backup = null, TimeSpan? wait = null)
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    if (!File.Exists(path))
                    {
                        File.Move(temp, path);
                    }
                    else if (attempt < Attempts)
                    {
                        File.Replace(temp, path, backup, ignoreMetadataErrors: true);
                    }
                    else
                    {
                        // Some network folders can't swap files. The old one is safe in the backup first.
                        if (backup != null)
                        {
                            File.Copy(path, backup, overwrite: true);
                        }

                        File.Copy(temp, path, overwrite: true);
                        File.Delete(temp);
                    }

                    return;
                }
                catch (Exception ex) when (IsInUse(ex) && attempt < Attempts)
                {
                    Thread.Sleep(wait ?? TimeSpan.FromMilliseconds(100));
                }
            }
        }

        public static bool IsInUse(Exception ex) => ex is IOException || ex is UnauthorizedAccessException;

        // Another program may have it open, as OneDrive, a virus scanner or a second Blish does.
        public static FileStream OpenToRead(string path) => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
    }
}
