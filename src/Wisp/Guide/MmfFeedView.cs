// 0.12.27: the thin Windows half of the Nexus addon feed (see NexusFeed.cs): a read-only view of the addon's named
// mapping. Not unit tested (named mappings don't exist on Linux); everything it feeds into is.
using System;
using System.IO.MemoryMappedFiles;

namespace Wisp.Guide
{
    internal sealed class MmfFeedView : INexusFeedView
    {
        private readonly MemoryMappedFile file;
        private readonly MemoryMappedViewAccessor accessor;

        private MmfFeedView(MemoryMappedFile file, MemoryMappedViewAccessor accessor)
        {
            this.file = file;
            this.accessor = accessor;
        }

        // Null when the addon's mapping isn't there (the usual case without the addon). Never throws.
        public static INexusFeedView TryOpen()
        {
            MemoryMappedFile file = null;
            try
            {
                file = MemoryMappedFile.OpenExisting(NexusFeedLayout.MappingName, MemoryMappedFileRights.Read);
                var accessor = file.CreateViewAccessor(0, NexusFeedLayout.Size, MemoryMappedFileAccess.Read);
                return new MmfFeedView(file, accessor);
            }
            catch (Exception)
            {
                // Not there (the usual case) or not readable: either way there is no feed.
                file?.Dispose();
                return null;
            }
        }

        public uint ReadSequence() => this.accessor.ReadUInt32(NexusFeedLayout.SequenceOffset);

        public void Copy(byte[] destination) => this.accessor.ReadArray(0, destination, 0, NexusFeedLayout.Size);

        public void Dispose()
        {
            this.accessor.Dispose();
            this.file.Dispose();
        }
    }
}
