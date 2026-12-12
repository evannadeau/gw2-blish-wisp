using System;

namespace Quarry.Interfaces
{
    // Blish's Esc handling only ever looks at the topmost window: if that window ignores Esc, nothing
    // closes and the key goes to the game. When a Quarry window with an "Esc closes ..." setting turned
    // off is on top, this passes Esc on to the next window that would close. Called from Module.Update().
    public interface IEscapeForwardingService : IDisposable
    {
        void Update();
    }
}
