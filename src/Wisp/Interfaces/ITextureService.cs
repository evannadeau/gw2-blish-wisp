using Blish_HUD.Content;
using System;

namespace Wisp.Interfaces
{
    public interface ITextureService : IDisposable
    {
        AsyncTexture2D GetTexture(string url);

        AsyncTexture2D GetRefTexture(string fileName);
    }
}
